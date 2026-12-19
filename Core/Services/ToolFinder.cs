namespace Core.Services;

// Finds tools on PATH: ffmpeg + ffprobe, deno, node. Returns the folder, which --ffmpeg-location accepts (Y4).
public static class ToolFinder
{
    // Callers pass Environment.GetEnvironmentVariable("PATH"); a parameter keeps it testable.
    // The first folder holding all the names wins: ffprobe must sit next to ffmpeg, because audio -x needs both
    // and yt-dlp only looks in one folder.
    public static string? FindFolder(string? pathVariable, params string[] names)
    {
        var ext = OperatingSystem.IsWindows() ? ".exe" : "";
        return (pathVariable ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Trim('"')) // Windows allows "C:\Program Files\x" with quotes in PATH
            .FirstOrDefault(folder => folder.Length > 0
                                      && names.All(name => File.Exists(Path.Combine(folder, name + ext))));
    }

    // yt-dlp enables only deno by default, so with node alone it must be named (Y7). null = deno is there, or neither is.
    public static string? JsRuntime(string? pathVariable) =>
        FindFolder(pathVariable, "deno") is null && FindFolder(pathVariable, "node") is not null ? "node" : null;
}
