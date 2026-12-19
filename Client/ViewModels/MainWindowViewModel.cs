using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Client.Enums;
using Client.Interfaces;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Services;

namespace Client.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    private readonly IPageViewFactory _pageViewFactory;
    private readonly DownloadViewModel _download;
    private bool _versionFailed;

    [ObservableProperty]
    public partial ViewModelBase CurrentView { get; set; }

    [ObservableProperty]
    public partial string Footer { get; set; }

    // DownloadViewModel is a singleton, so this is the same page the user downloads on
    public MainWindowViewModel(IPageViewFactory pageViewFactory, YtDlpManager ytDlp, DownloadViewModel download)
    {
        _pageViewFactory = pageViewFactory;
        _download = download;
        CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);

        // Once, at startup: the app's PATH doesn't change while it runs, which is why the text says to restart (S3).
        // ffmpeg comes from the Download page, so the banner and the greyed boxes can't disagree (T9).
        var path = Environment.GetEnvironmentVariable("PATH");
        Banner = BannerText(download.HasFfmpeg,
                            (ToolFinder.FindFolder(path, "deno") ?? ToolFinder.FindFolder(path, "node")) is not null);

        Footer = "Checking yt-dlp…";
        // Runs in the background so the window opens right away
        _ = LoadVersionAsync(ytDlp);

        // A start without network leaves the error in the footer. A fetch that works means yt-dlp is there now (R6).
        download.PropertyChanged += (_, e) =>
        {
            if (_versionFailed && e.PropertyName == nameof(DownloadViewModel.Info) && download.Info is not null)
                _ = LoadVersionAsync(ytDlp);
        };
    }

    // What's missing and how to get it; null = nothing missing, no banner
    public string? Banner { get; }

    public static string? BannerText(bool hasFfmpeg, bool hasJsRuntime)
    {
        string[] lines =
        [
            hasFfmpeg ? "" : "ffmpeg isn't installed. Without it, audio, quality and mkv/webm don't work, and YouTube gives 360p. " +
                             "Install it from ffmpeg.org (on Windows: winget install Gyan.FFmpeg), then restart DlpDeck.",
            // Soft: YouTube still works without one, only some formats are missing (S6)
            hasJsRuntime ? "" : "No JavaScript runtime (deno) found. YouTube still works, but some formats may be missing. " +
                                "Install deno from deno.com (on Windows: winget install DenoLand.Deno), then restart DlpDeck.",
        ];
        var text = string.Join("\n", lines.Where(line => line.Length > 0));
        return text.Length > 0 ? text : null;
    }

    // MainWindow asks before closing while this is true (Q6)
    public bool IsDownloading => _download.DownloadCommand.IsRunning;

    // Returns once DownloadService has stopped yt-dlp and deleted the download's temp folder
    public async Task CancelDownloadAsync()
    {
        _download.DownloadCancelCommand.Execute(null);
        if (_download.DownloadCommand.ExecutionTask is { } running)
            await running;
    }

    [RelayCommand]
    private void GoToDownload() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);

    [RelayCommand]
    private void GoToSettings() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Settings);

    private async Task LoadVersionAsync(YtDlpManager ytDlp)
    {
        _versionFailed = false; // set again below if this try fails, so two fetches can't start two tries
        try
        {
            // Inside the try: ExePath throws on a CPU/OS with no yt-dlp build, and that must not crash startup
            if (!File.Exists(ytDlp.ExePath))
                Footer = "Downloading yt-dlp…";
            Footer = $"yt-dlp {await ytDlp.GetVersionAsync()}";
        }
        catch (Exception e)
        {
            // Never crash on startup: no network, bad checksum or a broken binary all end up here
            Footer = $"yt-dlp: {e.Message}";
            _versionFailed = true;
        }
    }
}
