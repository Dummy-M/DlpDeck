using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Client.Helpers;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
    public partial VideoInfo? Info { get; set; }

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    // Fetch or Download is running. They block each other, so a fetch can't swap the Info of a running download (P6).
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand), nameof(DownloadCommand))]
    public partial bool IsBusy { get; set; }

    // Found on the first download; Browse comes in 5.8
    [ObservableProperty]
    public partial string? OutputFolder { get; set; }

    [ObservableProperty]
    public partial double Progress { get; set; }

    // No total known yet, or a post-processing step that has no percent
    [ObservableProperty]
    public partial bool IsIndeterminate { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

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
            var info = await fetchService.FetchAsync(Url, ct);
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

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task DownloadAsync()
    {
        var info = Info!;
        IsBusy = true;
        Error = null;
        Status = "Starting…";
        Progress = 0;
        IsIndeterminate = true;
        (_parts, _partsDone) = (1, 0);
        try
        {
            OutputFolder ??= await StorageHelper.DownloadsFolderAsync()
                             ?? throw new InvalidOperationException("Couldn't find your Downloads folder");
            // Fixed choices until 5.8 adds the dropdowns
            var choices = new DownloadChoices
            {
                Url = info.WebpageUrl ?? Url,
                OutputFolder = OutputFolder,
                FfmpegPath = FfmpegFinder.FindFolder(Environment.GetEnvironmentVariable("PATH")),
            };

            // Progress<T>: lines come from yt-dlp's reader thread, and this hands each one to the UI thread
            var result = await downloadService.DownloadAsync(choices, new Progress<string>(OnLine));

            IsIndeterminate = false;
            Progress = 100;
            Status = (result.AlreadyDownloaded ? "Already downloaded: " : "Saved: ") + Path.GetFileName(result.FilePath);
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

    private void OnLine(string line)
    {
        if (ProgressParser.ParseParts(line) is int parts)
            _parts = parts;
        else if (ProgressParser.ParseStage(line) is { } stage)
        {
            IsIndeterminate = true;
            Status = stage;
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
        Status = string.Join(" · ", new[]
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
