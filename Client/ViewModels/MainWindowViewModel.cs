using System;
using System.IO;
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

    [ObservableProperty]
    public partial ViewModelBase CurrentView { get; set; }

    [ObservableProperty]
    public partial string Footer { get; set; }

    public MainWindowViewModel(IPageViewFactory pageViewFactory, YtDlpManager ytDlp)
    {
        _pageViewFactory = pageViewFactory;
        CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);

        Footer = File.Exists(ytDlp.ExePath) ? "Checking yt-dlp…" : "Downloading yt-dlp…";
        // Runs in the background so the window opens right away
        _ = LoadVersionAsync(ytDlp);
    }

    [RelayCommand]
    private void GoToDownload() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Download);

    [RelayCommand]
    private void GoToSettings() => CurrentView = _pageViewFactory.LoadPageViewModel(PageViewsEnum.Settings);

    private async Task LoadVersionAsync(YtDlpManager ytDlp)
    {
        try
        {
            Footer = $"yt-dlp {await ytDlp.GetVersionAsync()}";
        }
        catch (Exception e)
        {
            // Never crash on startup: no network, bad checksum or a broken binary all end up here
            Footer = $"yt-dlp: {e.Message}";
        }
    }
}
