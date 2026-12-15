using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace Client.Helpers;

// Folders through Avalonia's StorageProvider, which works on Windows, Linux and macOS alike
public static class StorageHelper
{
    // The provider lives on a window; ViewModels don't have one, so take the main window
    private static IStorageProvider Provider =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider
        ?? throw new InvalidOperationException("The main window isn't open yet");

    // The user's real Downloads folder (F11), also when it was moved to another drive. Null = the OS has none.
    public static async Task<string?> DownloadsFolderAsync()
    {
        using var folder = await Provider.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads);
        return folder?.TryGetLocalPath();
    }

    // The OS folder picker, opened at the current folder. Null = cancelled, or a folder with no local path.
    public static async Task<string?> PickFolderAsync(string? current)
    {
        var provider = Provider;
        using var start = current is null ? null : await provider.TryGetFolderFromPathAsync(current);
        var picked = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Save downloads to",
            SuggestedStartLocation = start,
        });
        using var folder = picked.Count > 0 ? picked[0] : null;
        return folder?.TryGetLocalPath();
    }
}
