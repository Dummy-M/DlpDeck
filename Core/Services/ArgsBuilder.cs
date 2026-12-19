using Core.Enums;
using Core.Models;

namespace Core.Services;

public static class ArgsBuilder
{
    // -J prints the video info as one JSON line. --flat-playlist keeps a playlist URL from resolving every entry.
    // -I 1: a playlist is only recognised (not downloaded) in v1; a 5,565-video channel took 87 s without it, 2.8 s with it.
    // jsRuntime: the same one the download gets, so the fetch sees the same formats (S2)
    public static List<string> BuildFetch(string url, string? jsRuntime = null) =>
        ["--ignore-config", "--encoding", "utf-8", "-J", "--no-playlist", "--flat-playlist", "-I", "1", .. JsRuntimeArgs(jsRuntime), "--", CleanUrl(url)];

    public static List<string> Build(DownloadChoices choices)
    {
        var url = CleanUrl(choices.Url);
        // An empty -P makes yt-dlp save into the current folder (usually the app's own folder)
        ArgumentException.ThrowIfNullOrWhiteSpace(choices.OutputFolder, nameof(choices.OutputFolder));
        ArgumentException.ThrowIfNullOrWhiteSpace(choices.TempFolder, nameof(choices.TempFolder));

        var args = new List<string>
        {
            // A user's own yt-dlp config could move files, hide progress or run --exec
            "--ignore-config",
            // Without it yt-dlp writes in Windows' old code page and drops what doesn't fit:
            // [dlp-file] said "livetune feat.  Tell…" for "livetune feat. 初音ミク 『Tell…", a path that doesn't exist
            "--encoding", "utf-8",
            "--no-playlist",
            "-P", choices.OutputFolder,
            "-P", $"temp:{choices.TempFolder}",
            // [id] keeps same-title videos apart; .150B keeps long titles under the 255-char file name limit.
            // Video names add the height (" 720p", left out when unknown), so 720p and Best don't pass for one another, and
            // an mp3 download can't take "x [id].webm" (a webm video) for its own audio stream: yt-dlp then converted it and deleted the video.
            "-o", choices.Mode == DownloadMode.Audio ? "%(title).150B [%(id)s].%(ext)s" : "%(title).150B [%(id)s]%(height& {}p|)s.%(ext)s",
        };

        if (!string.IsNullOrWhiteSpace(choices.FfmpegPath))
            args.AddRange(["--ffmpeg-location", choices.FfmpegPath]);
        args.AddRange(JsRuntimeArgs(choices.JsRuntime));

        if (choices.Mode == DownloadMode.Audio)
            AddAudioArgs(args, choices);
        else
            AddVideoArgs(args, choices);

        AddProgressArgs(args);

        // "--" ends option parsing, so a pasted "URL" starting with "-" can't become a yt-dlp option
        args.AddRange(["--", url]);
        return args;
    }

    // Without a runtime YouTube still works, with fewer formats (53 instead of 61, measured)
    private static string[] JsRuntimeArgs(string? runtime) => runtime is null ? [] : ["--js-runtimes", runtime];

    private static string CleanUrl(string url)
    {
        var trimmed = url.Trim();
        ArgumentException.ThrowIfNullOrWhiteSpace(trimmed, nameof(url));
        return trimmed;
    }

    // Lines in our own format for ProgressParser. --newline: one line per update instead of \r redraws.
    // --print turns on quiet mode, so --no-quiet keeps yt-dlp's own lines for the log (Task 7).
    // after_move:filepath is the final name; plain filename would still say .webm for an mp3 (Y6).
    private static void AddProgressArgs(List<string> args) => args.AddRange([
        "--newline", "--progress", "--no-quiet",
        "--progress-template", $"download:{ProgressParser.ProgressMarker}%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(progress.fragment_index)s|%(progress.fragment_count)s",
        "--progress-template", $"postprocess:{ProgressParser.StageMarker}%(progress.status)s|%(progress.postprocessor)s",
        "--print", $"before_dl:{ProgressParser.FormatsMarker}%(format_id)s",
        "--print", $"after_move:{ProgressParser.FileMarker}%(filepath)s",
    ]);

    private static void AddVideoArgs(List<string> args, DownloadChoices choices)
    {
        // ext: steers yt-dlp to codecs the container can hold. mkv holds anything, so it needs none.
        // mp4 is picked to play everywhere, so it prefers h264: Best gave VP9 and 720p gave AV1, which many players and editors can't open (Q2).
        // Remux: --merge-output-format only applies when streams get merged, so single-file sources need --remux-video.
        // webm can't hold h264 or AAC, so a non-webm source or merge goes to mkv instead of failing
        // (merging 160+140 into webm: "Conversion failed!"; into webm/mkv: an mkv, measured, T2).
        var (codecs, merge, remux) = choices.Container switch
        {
            "mp4" => ("vcodec:h264,ext:mp4:m4a", "mp4", "mp4"),
            "webm" => ("ext:webm:webm", "webm/mkv", "webm>webm/mkv"),
            "mkv" => ((string?)null, "mkv", "mkv"),
            _ => throw new ArgumentException($"Unsupported container '{choices.Container}'", nameof(choices.Container)),
        };

        var hasFfmpeg = !string.IsNullOrWhiteSpace(choices.FfmpegPath);
        if (!string.IsNullOrWhiteSpace(choices.FormatId))
        {
            // A row picked in the formats table: it decides the quality, so no -S. Without ffmpeg yt-dlp doesn't fail
            // on "v+a": it leaves two loose files and names one that doesn't exist (T1, measured).
            if (choices.FormatId.Contains('+') && !hasFfmpeg)
                throw new ArgumentException("Merging video and audio needs ffmpeg", nameof(choices.FormatId));
            args.AddRange(["-f", choices.FormatId]);
        }
        else
        {
            // res:H prefers the best format at or below H, so a missing 2160p falls back instead of failing.
            // mp4 always sorts by res first, so h264 only wins between equal heights (YouTube has no h264 above 1080p).
            var res = choices.Height is int h ? $"res:{h}" : choices.Container == "mp4" ? "res" : null;
            var sort = string.Join(",", new[] { res, codecs }.OfType<string>());
            if (sort.Length > 0)
                args.AddRange(["-S", sort]);
            // Without ffmpeg take the best ready-made single file
            if (!hasFfmpeg)
                args.AddRange(["-f", "b"]);
        }

        // Merging and remuxing need ffmpeg. The Container box decides the file type, picked or not.
        if (hasFfmpeg)
            args.AddRange(["--merge-output-format", merge, "--remux-video", remux]);
    }

    private static void AddAudioArgs(List<string> args, DownloadChoices choices)
    {
        // -x converts with ffmpeg, so audio can't work without it (the UI disables it, Task 8)
        if (string.IsNullOrWhiteSpace(choices.FfmpegPath))
            throw new ArgumentException("Audio download needs ffmpeg", nameof(choices.FfmpegPath));

        // -f ba/b: take the audio stream only, instead of downloading the whole video first
        args.AddRange(["-f", "ba/b", "-x", "--audio-format", choices.AudioFormat]);

        // yt-dlp's default quality is 5, not best; lossless formats ignore quality
        if (choices.AudioFormat is not ("flac" or "wav"))
            args.AddRange(["--audio-quality", choices.AudioQuality ?? "0"]);
    }
}
