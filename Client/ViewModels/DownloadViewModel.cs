using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Core.Models;
using Core.Services;

namespace Client.ViewModels;

public partial class DownloadViewModel(FetchService fetchService) : ViewModelBase
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchCommand))]
    public partial string Url { get; set; } = "";

    // The last successful fetch. Download (Task 5) uses Info.WebpageUrl, never the text box.
    [ObservableProperty]
    public partial VideoInfo? Info { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    // Async command: it disables itself while running, so Fetch can't start twice
    [RelayCommand(CanExecute = nameof(CanFetch))]
    private async Task FetchAsync()
    {
        // Cleared first, so a failed fetch never leaves the old preview behind
        Info = null;
        Error = null;
        try
        {
            var info = await fetchService.FetchAsync(Url);
            if (info.UnsupportedReason is { } reason)
                Error = reason;
            else
                Info = info;
        }
        catch (Exception e)
        {
            Error = e.Message;
        }
    }

    private bool CanFetch() => !string.IsNullOrWhiteSpace(Url);
}
