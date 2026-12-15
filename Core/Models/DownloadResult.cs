namespace Core.Models;

// FilePath is the final file, after conversion and move. AlreadyDownloaded = yt-dlp found it and downloaded nothing.
public record DownloadResult(string FilePath, bool AlreadyDownloaded);
