namespace Core.Helpers;

// Rules for yt-dlp's output that fetch and download share
public static class YtDlpOutput
{
    // yt-dlp's own last ERROR line says what went wrong best ("ERROR: [generic] 'nope' is not a valid URL")
    public static string LastError(int exitCode, IReadOnlyList<string> lines) =>
        lines.LastOrDefault(line => line.StartsWith("ERROR:")) ?? $"yt-dlp failed with exit code {exitCode}";
}
