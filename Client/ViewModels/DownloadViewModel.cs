using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Client.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Enums;
using Core.Models;
using Core.Services;

namespace Client.ViewModels;

public partial class DownloadViewModel(FetchService fetchService, DownloadService downloadService, HttpClient http) : ViewModelBase
{
    // Parts of the running download: "395+140" = 2, one "finished" line per part
    private int _parts = 1;
    private int _partsDone;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial string Url { get; set; } = "";

    // The last successful fetch. Download uses Info.WebpageUrl, never the text box (J2).
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand))]
    [NotifyPropertyChangedFor(nameof(VideoFormatRows), nameof(AudioFormatRows))]
    public partial VideoInfo? Info { get; set; }

    // A pick belongs to one video: cleared whenever Info changes, which a fetch does first (T6)
    partial void OnInfoChanged(VideoInfo? value) => PickedVideo = null;

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    // Fetch or Download is running. They block each other, so a fetch can't swap the Info of a running download (P6).
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand), nameof(DownloadCommand))]
    public partial bool IsBusy { get; set; }

    // Null = the Downloads folder, found on the first download (F11). Browse… sets it.
    [ObservableProperty]
    public partial string? OutputFolder { get; set; }

    // The dropdowns. The texts are what yt-dlp expects, except "Best" (= null) and "720p" (= 720).
    public static DownloadMode[] Modes { get; } = Enum.GetValues<DownloadMode>();
    public static string[] Heights { get; } = ["Best", "2160p", "1440p", "1080p", "720p", "480p"];
    public static string[] Containers { get; } = ["mp4", "mkv", "webm"];
    public static string[] AudioFormats { get; } = ["mp3", "m4a", "opus", "flac", "wav"];
    public static string[] AudioQualities { get; } = ["Best", "320K", "192K", "128K"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAudio))]
    public partial DownloadMode Mode { get; set; } = DownloadMode.Video;

    [ObservableProperty]
    public partial string Height { get; set; } = "Best";

    [ObservableProperty]
    public partial string Container { get; set; } = "mp4";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAudioQuality))]
    public partial string AudioFormat { get; set; } = "mp3";

    [ObservableProperty]
    public partial string AudioQuality { get; set; } = "Best";

    public bool IsAudio => Mode == DownloadMode.Audio;

    // Looked up once (a singleton, built at startup) and used by the download too, so the greyed choices and the
    // command always agree. The app's PATH doesn't change while it runs; the banner says to restart (S3).
    private readonly string? _ffmpeg = ToolFinder.FindFolder(Environment.GetEnvironmentVariable("PATH"), "ffmpeg", "ffprobe");

    // Once too, for the same reason (T9); FetchService looks it up the same way, so fetch and download see the same formats
    private readonly string? _jsRuntime = ToolFinder.JsRuntime(Environment.GetEnvironmentVariable("PATH"));

    // Without ffmpeg yt-dlp gets -f b: one ready-made file, 360p on YouTube, no audio, no mkv/webm (S1)
    public bool HasFfmpeg => _ffmpeg is not null;

    // Tooltip and screen reader text on the disabled boxes (S5); null = enabled, nothing to explain
    public string? NeedsFfmpeg => HasFfmpeg ? null : "Needs ffmpeg";

    // The formats table (Task 9). yt-dlp lists the worst first, so the best comes first here.
    // Without ffmpeg only combined rows: a video+audio pick wouldn't be merged (T1).
    public FormatInfo[] VideoFormatRows =>
        (Info?.Formats ?? []).Where(f => f.Kind == FormatKind.Combined || (HasFfmpeg && f.Kind == FormatKind.Video)).Reverse().ToArray();

    public FormatInfo[] AudioFormatRows =>
        HasFfmpeg ? (Info?.Formats ?? []).Where(f => f.Kind == FormatKind.Audio).Reverse().ToArray() : [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormatId), nameof(PickText), nameof(HasPick), nameof(CanPickAudio),
        nameof(CanPickQuality), nameof(QualityHint))]
    public partial FormatInfo? PickedVideo { get; set; }

    // A combined row already has its sound
    partial void OnPickedVideoChanged(FormatInfo? value)
    {
        if (value?.Kind != FormatKind.Video)
            PickedAudio = null;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FormatId), nameof(PickText))]
    public partial FormatInfo? PickedAudio { get; set; }

    public bool CanPickAudio => PickedVideo?.Kind == FormatKind.Video;

    public bool HasPick => PickedVideo is not null;

    // What yt-dlp gets as -f. A video row with no audio row takes the best audio ("ba"). null = simple mode.
    public string? FormatId => PickedVideo switch
    {
        null => null,
        { Kind: FormatKind.Combined } combined => combined.FormatId,
        var video => $"{video.FormatId}+{PickedAudio?.FormatId ?? "ba"}",
    };

    public string? PickText => FormatId is { } id ? $"Using format {id}" : null;

    // The pick decides the quality, so the Quality box steps aside; the Container box still sets the file type
    public bool CanPickQuality => HasFfmpeg && !HasPick;

    // Tooltip and screen reader text on the disabled Quality box (S5)
    public string? QualityHint => !HasFfmpeg ? NeedsFfmpeg : HasPick ? "The picked format sets the quality" : null;

    [RelayCommand]
    private void ResetToSimple() => PickedVideo = null;

    // flac and wav are lossless, so yt-dlp ignores a quality for them (F7)
    public bool HasAudioQuality => AudioFormat is not ("flac" or "wav");

    [ObservableProperty]
    public partial double Progress { get; set; }

    // No total known yet, or a post-processing step that has no percent
    [ObservableProperty]
    public partial bool IsIndeterminate { get; set; }

    // Read out by screen readers (LiveSetting), so it only changes at milestones: starting, downloading, a stage, done
    [ObservableProperty]
    public partial string? Status { get; set; }

    // "Part 1 of 2 · 45% · 3.4 MB/s · 0:25 left": changes several times a second, so it is shown but not read out (Q4)
    [ObservableProperty]
    public partial string? ProgressText { get; set; }

    // The exact command and yt-dlp's raw output. Never cleared: each run starts with its own "> command" line.
    public ObservableCollection<string> Log { get; } = [];

    private const int MaxLogLines = 5000;
    private const int MaxLogLineLength = 500;

    // UI thread only (Progress<T> brings the lines here)
    public void AddLog(string line)
    {
        // A YouTube -J is one line of 675,072 characters, which would freeze the text layout (R1)
        if (line.Length > MaxLogLineLength)
            line = $"{line[..MaxLogLineLength]}… ({line.Length:N0} characters)";
        if (Log.Count == MaxLogLines)
            Log.RemoveAt(0);
        Log.Add(line);
    }

    // A Bitmap holds native memory, so the old picture is freed as soon as it is replaced
    partial void OnThumbnailChanged(Bitmap? oldValue, Bitmap? newValue) => oldValue?.Dispose();

    // Async command: it disables itself while running, so Fetch can't start twice.
    // IncludeCancelCommand adds FetchCancelCommand (the Stop button), which cancels ct and kills yt-dlp.
    [RelayCommand(CanExecute = nameof(CanFetch), IncludeCancelCommand = true)]
    private async Task FetchAsync(CancellationToken ct)
    {
        IsBusy = true;
        try
        {
            await FetchAndPreviewAsync(ct);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task FetchAndPreviewAsync(CancellationToken ct)
    {
        // Cleared first, so a failed fetch never leaves the old preview behind
        Info = null;
        Thumbnail = null;
        Error = null;
        Status = null;
        try
        {
            var info = await fetchService.FetchAsync(Url, new Progress<string>(AddLog), ct);
            if (info.UnsupportedReason is { } reason)
                Error = reason;
            else
                Info = info;
        }
        catch (OperationCanceledException)
        {
            return; // Stopped by the user: nothing to report
        }
        catch (Exception e)
        {
            Error = e.Message;
            return;
        }

        // Last and inside the command, so a slow picture can't land on the next fetch's preview
        if (Info is { Thumbnail: { Length: > 0 } url })
            await LoadThumbnailAsync(url, ct);
    }

    private async Task LoadThumbnailAsync(string url, CancellationToken ct)
    {
        try
        {
            Thumbnail = await ImageHelper.FromUrlAsync(http, url, ct);
        }
        catch (Exception)
        {
            // A 404, no network, a Stop or an unreadable picture only means no picture; the fetch still succeeded (J6)
        }
    }

    // IncludeCancelCommand adds DownloadCancelCommand (the Cancel button): it kills yt-dlp and ffmpeg,
    // and DownloadService deletes this download's own temp folder (P1)
    [RelayCommand(CanExecute = nameof(CanDownload), IncludeCancelCommand = true)]
    private async Task DownloadAsync(CancellationToken ct)
    {
        var info = Info!;
        IsBusy = true;
        Error = null;
        Status = "Starting…";
        ProgressText = null;
        Progress = 0;
        IsIndeterminate = true;
        (_parts, _partsDone) = (1, 0);
        try
        {
            // The last guard: the mode box is disabled without ffmpeg, and ArgsBuilder refuses with a rougher text
            if (IsAudio && !HasFfmpeg)
                throw new InvalidOperationException("Audio download needs ffmpeg");
            OutputFolder ??= await StorageHelper.DownloadsFolderAsync()
                             ?? throw new InvalidOperationException("Couldn't find your Downloads folder");
            var choices = new DownloadChoices
            {
                Url = info.WebpageUrl ?? Url,
                OutputFolder = OutputFolder,
                FfmpegPath = _ffmpeg,
                JsRuntime = _jsRuntime,
                Mode = Mode,
                Height = Height == "Best" ? null : int.Parse(Height.TrimEnd('p')),
                Container = Container,
                AudioFormat = AudioFormat,
                AudioQuality = AudioQuality == "Best" ? null : AudioQuality,
                FormatId = FormatId, // ArgsBuilder ignores it in Audio mode (T7)
            };

            // Progress<T>: lines come from yt-dlp's reader thread, and this hands each one to the UI thread
            var result = await downloadService.DownloadAsync(choices, new Progress<string>(OnLine), ct);

            IsIndeterminate = false;
            Progress = 100;
            Status = (result.AlreadyDownloaded ? "Already downloaded: " : "Saved: ") + Path.GetFileName(result.FilePath);
        }
        catch (OperationCanceledException)
        {
            Status = "Cancelled"; // the user's own choice, so not an error
        }
        catch (Exception e)
        {
            Status = null;
            Error = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // Allowed during a download: the running one already has its folder, the change counts from the next one
    [RelayCommand]
    private async Task BrowseAsync()
    {
        if (await StorageHelper.PickFolderAsync(OutputFolder) is { } folder)
            OutputFolder = folder;
    }

    private void OnLine(string line)
    {
        AddLog(line);
        if (ProgressParser.ParseParts(line) is int parts)
            _parts = parts;
        else if (ProgressParser.ParseStage(line) is { } stage)
        {
            IsIndeterminate = true;
            Status = stage;
            ProgressText = null;
        }
        else if (ProgressParser.ParseProgress(line) is { } p)
            ShowProgress(p);
    }

    // "Part 1 of 2 · 45% · 3.4 MB/s · 0:25 left". A video is two streams, so the bar runs twice.
    private void ShowProgress(DownloadProgress p)
    {
        if (p.Finished)
            _partsDone++;
        var part = Math.Min(p.Finished ? _partsDone : _partsDone + 1, _parts);

        IsIndeterminate = p.Percent is null;
        Progress = p.Percent ?? 0;
        Status = "Downloading…"; // the same text again raises no change, so this is read out once
        ProgressText = string.Join(" · ", new[]
        {
            _parts > 1 ? $"Part {part} of {_parts}" : "",
            p.Percent is double percent ? $"{percent:0}%" : "",
            p.SpeedText,
            p.EtaText.Length > 0 ? $"{p.EtaText} left" : "",
        }.Where(text => text.Length > 0));
    }

    private bool CanFetch() => !IsBusy && !string.IsNullOrWhiteSpace(Url);

    private bool CanDownload() => !IsBusy && Info is not null;
}
