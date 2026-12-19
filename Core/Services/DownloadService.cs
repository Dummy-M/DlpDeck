using System.Collections.Concurrent;
using Core.Helpers;
using Core.Models;

namespace Core.Services;

// Runs one download. Stateless, so one instance serves every window; the running state lives in the ViewModel.
public class DownloadService
{
    private readonly YtDlpManager _manager;
    private readonly YtDlpService _ytDlp;
    private readonly string _tempRoot;

    // DI uses this one: half-finished files go to the app's own data folder, never next to the user's files
    public DownloadService(YtDlpManager manager, YtDlpService ytDlp)
        : this(manager, ytDlp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DlpDeck", "tmp"))
    {
    }

    public DownloadService(YtDlpManager manager, YtDlpService ytDlp, string tempRoot)
    {
        _manager = manager;
        _ytDlp = ytDlp;
        _tempRoot = tempRoot;
    }

    // onLine gets every output line for the live UI. The result is read from our own copy of the lines.
    public async Task<DownloadResult> DownloadAsync(DownloadChoices choices, IProgress<string>? onLine = null, CancellationToken ct = default)
    {
        var tempRoot = TempRoot(_tempRoot, choices.OutputFolder);
        // Its own folder per download (P1): cleaning up can never delete another window's .part files
        var temp = Path.Combine(tempRoot, Path.GetRandomFileName());
        // Built first, so bad choices throw before waiting for the yt-dlp download
        var args = ArgsBuilder.Build(choices with { TempFolder = temp });
        var exe = await _manager.EnsureAsync(ct);
        StaleFolders.Delete(tempRoot); // what a download cut off by closing the app left behind (Q1)
        Directory.CreateDirectory(temp); // yt-dlp doesn't create the temp folder itself (G6)

        try
        {
            var lines = new ConcurrentQueue<string>();
            // SyncProgress, not Progress<T>: that one posts later, so the [dlp-file] line could still be on its way (P4)
            var exitCode = await _ytDlp.RunAsync(exe, args, new SyncProgress<string>(line =>
            {
                lines.Enqueue(line);
                onLine?.Report(line);
            }), ct);
            return ParseResult(exitCode, lines.ToArray());
        }
        finally
        {
            DeleteQuietly(temp);
            // No empty .dlpdeck-tmp left in the user's folder; one holding another window's download stays
            if (tempRoot != _tempRoot)
                DeleteQuietly(tempRoot, recursive: false);
        }
    }

    // yt-dlp moves the finished file out of the temp folder. Across drives that is a copy of the whole file, and the
    // app's drive must hold all of it (R9), so a folder on another drive gets its temp folder next to it.
    // shortcut: compares drive letters / share names only; on Linux and macOS another disk is mounted under /, so it
    // still copies there. Upgrade with a device check if users save to other disks on those systems.
    public static string TempRoot(string appTempRoot, string outputFolder) =>
        string.Equals(Path.GetPathRoot(outputFolder), Path.GetPathRoot(appTempRoot), StringComparison.OrdinalIgnoreCase)
            ? appTempRoot
            : Path.Combine(outputFolder, ".dlpdeck-tmp");

    public static DownloadResult ParseResult(int exitCode, IReadOnlyList<string> lines)
    {
        if (exitCode != 0)
            throw new InvalidOperationException(YtDlpOutput.LastError(exitCode, lines));

        var file = lines.LastOrDefault(line => line.StartsWith(ProgressParser.FileMarker))
                   ?? throw new InvalidOperationException("yt-dlp reported no file");
        // A file that is already there still gets [dlp-file], but nothing is downloaded, so no [dlp] line
        var alreadyDownloaded = !lines.Any(line => line.StartsWith(ProgressParser.ProgressMarker));
        return new DownloadResult(file[ProgressParser.FileMarker.Length..], alreadyDownloaded);
    }

    // A locked file (antivirus scanning it) must not turn a finished download into an error; StaleFolders gets the leftover later
    private static void DeleteQuietly(string folder, bool recursive = true)
    {
        try
        {
            Directory.Delete(folder, recursive);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
