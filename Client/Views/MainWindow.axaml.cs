using Avalonia.Controls;
using Client.ViewModels;

namespace Client.Views;

public partial class MainWindow : Window
{
    private bool _asking;
    private bool _quitConfirmed;

    public MainWindow()
    {
        InitializeComponent();
    }

    // Closing would drop a running download without a word (Q6), so ask first. Never on OS shutdown: that must not wait for us.
    protected override async void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (_quitConfirmed || e.CloseReason == WindowCloseReason.OSShutdown
            || DataContext is not MainWindowViewModel { IsDownloading: true } vm)
            return;

        e.Cancel = true;
        if (_asking)
            return; // closed again while the question is open, or while the download is being cancelled
        _asking = true;

        if (!await new ConfirmQuitWindow().ShowDialog<bool>(this))
        {
            _asking = false;
            return;
        }

        // Cancel first, so DownloadService deletes the download's temp folder instead of leaving it for StaleFolders
        await vm.CancelDownloadAsync();
        _quitConfirmed = true;
        Close();
    }
}
