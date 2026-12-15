using System.Collections.Concurrent;
using System.Text.Json;
using Core.Helpers;
using Core.Models;

namespace Core.Services;

// Runs yt-dlp -J for a URL and turns its output into a VideoInfo
public class FetchService(YtDlpManager manager, YtDlpService ytDlp)
{
    public async Task<VideoInfo> FetchAsync(string url, CancellationToken ct = default)
    {
        // Built first, so a blank URL throws before waiting for the yt-dlp download
        var args = ArgsBuilder.BuildFetch(url);
        var exe = await manager.EnsureAsync();
        var lines = new ConcurrentQueue<string>();

        var exitCode = await ytDlp.RunAsync(exe, args, new SyncProgress<string>(lines.Enqueue), ct);
        return ParseOutput(exitCode, lines.ToArray());
    }

    // stdout and stderr arrive mixed. The JSON is the one line starting with "{"; a bad URL prints "null" instead.
    public static VideoInfo ParseOutput(int exitCode, IReadOnlyList<string> lines)
    {
        var json = lines.FirstOrDefault(line => line.StartsWith('{'));
        if (exitCode != 0 || json is null)
            throw new InvalidOperationException(
                lines.LastOrDefault(line => line.StartsWith("ERROR:")) ?? $"yt-dlp failed with exit code {exitCode}");

        return JsonSerializer.Deserialize<VideoInfo>(json)!;
    }
}
