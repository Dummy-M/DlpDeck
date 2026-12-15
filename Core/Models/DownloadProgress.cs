using Core.Helpers;

namespace Core.Models;

// One [dlp] progress line. Null = yt-dlp didn't know (it prints NA). Finished = this stream is done.
public record DownloadProgress(double? Percent, double? BytesPerSecond, int? EtaSeconds, bool Finished)
{
    // Shown in the user's own culture ("3,4 MB/s" in Sweden)
    public string SpeedText => BytesPerSecond switch
    {
        null => "",
        >= 1024 * 1024 => $"{BytesPerSecond / (1024 * 1024):0.0} MB/s",
        _ => $"{BytesPerSecond / 1024:0} KB/s",
    };

    public string EtaText => EtaSeconds is int s ? TimeText.Format(TimeSpan.FromSeconds(s)) : "";
}
