namespace Core.Services;

// Finds ffmpeg on PATH. Returns the folder, which --ffmpeg-location accepts (Y4).
public static class FfmpegFinder
{
    // Callers pass Environment.GetEnvironmentVariable("PATH"); a parameter keeps it testable
    public static string? FindFolder(string? pathVariable)
    {
        var ext = OperatingSystem.IsWindows() ? ".exe" : "";
        // ffprobe must sit next to ffmpeg: audio -x needs both, and yt-dlp only looks in one folder
        return (pathVariable ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Trim('"')) // Windows allows "C:\Program Files\x" with quotes in PATH
            .FirstOrDefault(folder => folder.Length > 0
                                      && File.Exists(Path.Combine(folder, "ffmpeg" + ext))
                                      && File.Exists(Path.Combine(folder, "ffprobe" + ext)));
    }
}
