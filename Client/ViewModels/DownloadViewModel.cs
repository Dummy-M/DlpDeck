using System;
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

public partial class DownloadViewModel(FetchService fetchService, HttpClient http) : ViewModelBase
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial string Url { get; set; } = "";

    // The last successful fetch. Download (Task 5) uses Info.WebpageUrl, never the text box.
    [ObservableProperty]
    public partial VideoInfo? Info { get; set; }

    [ObservableProperty]
    public partial Bitmap? Thumbnail { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    // A Bitmap holds native memory, so the old picture is freed as soon as it is replaced
    partial void OnThumbnailChanged(Bitmap? oldValue, Bitmap? newValue) => oldValue?.Dispose();

    // Async command: it disables itself while running, so Fetch can't start twice.
    // IncludeCancelCommand adds FetchCancelCommand (the Stop button), which cancels ct and kills yt-dlp.
    [RelayCommand(CanExecute = nameof(CanFetch), IncludeCancelCommand = true)]
    private async Task FetchAsync(CancellationToken ct)
    {
        // Cleared first, so a failed fetch never leaves the old preview behind
        Info = null;
        Thumbnail = null;
        Error = null;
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

    private bool CanFetch() => !string.IsNullOrWhiteSpace(Url);
}
