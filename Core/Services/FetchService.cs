using System.Collections.Concurrent;
using System.Text.Json;
using Core.Helpers;
using Core.Models;

namespace Core.Services;

// Runs yt-dlp -J for a URL and turns its output into a VideoInfo
public class FetchService(YtDlpManager manager, YtDlpService ytDlp)
{
    // onLine gets every output line for the log. The result is read from our own copy of the lines.
    public async Task<VideoInfo> FetchAsync(string url, IProgress<string>? onLine = null, CancellationToken ct = default)
    {
        // Built first, so a blank URL throws before waiting for the yt-dlp download
        var args = ArgsBuilder.BuildFetch(url, ToolFinder.JsRuntime(Environment.GetEnvironmentVariable("PATH")));
        var exe = await manager.EnsureAsync(ct);
        var lines = new ConcurrentQueue<string>();

        var exitCode = await ytDlp.RunAsync(exe, args, new SyncProgress<string>(line =>
        {
            lines.Enqueue(line);
            onLine?.Report(line);
        }), ct);
        return ParseOutput(exitCode, lines.ToArray());
    }

    // stdout and stderr arrive mixed. The JSON is the one line starting with "{"; a bad URL prints "null" instead.
    public static VideoInfo ParseOutput(int exitCode, IReadOnlyList<string> lines)
    {
        var json = lines.FirstOrDefault(line => line.StartsWith('{'));
        if (exitCode != 0 || json is null)
            throw new InvalidOperationException(YtDlpOutput.LastError(exitCode, lines));

        return JsonSerializer.Deserialize<VideoInfo>(json)!;
    }
}
