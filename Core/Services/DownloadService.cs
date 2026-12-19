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
        // Its own folder per download (P1): cleaning up can never delete another window's .part files
        var temp = Path.Combine(_tempRoot, Path.GetRandomFileName());
        // Built first, so bad choices throw before waiting for the yt-dlp download
        var args = ArgsBuilder.Build(choices with { TempFolder = temp });
        var exe = await _manager.EnsureAsync(ct);
        StaleFolders.Delete(_tempRoot); // what a download cut off by closing the app left behind (Q1)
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
        }
    }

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
    private static void DeleteQuietly(string folder)
    {
        try
        {
            Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
