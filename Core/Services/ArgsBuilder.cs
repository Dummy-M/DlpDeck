using Core.Models;

namespace Core.Services;

public static class ArgsBuilder
{
    public static List<string> Build(DownloadChoices choices)
    {
        var url = choices.Url.Trim();
        ArgumentException.ThrowIfNullOrWhiteSpace(url, nameof(choices.Url));

        var args = new List<string>
        {
            "--no-playlist",
            "-P", choices.OutputFolder,
            "-P", $"temp:{choices.TempFolder}",
            "-o", "%(title)s.%(ext)s",
        };

        if (!string.IsNullOrWhiteSpace(choices.FfmpegPath))
            args.AddRange(["--ffmpeg-location", choices.FfmpegPath]);

        // "--" ends option parsing, so a pasted "URL" starting with "-" can't become a yt-dlp option
        args.AddRange(["--", url]);
        return args;
    }
}
