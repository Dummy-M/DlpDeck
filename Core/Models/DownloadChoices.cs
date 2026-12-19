using Core.Enums;

namespace Core.Models;

// Container, AudioFormat and AudioQuality hold the exact strings yt-dlp expects (e.g. "mp4", "mp3", "192K")
public record DownloadChoices
{
    public required string Url { get; init; }
    public required string OutputFolder { get; init; }
    public string TempFolder { get; init; } = "";  // DownloadService sets a fresh one per download
    public DownloadMode Mode { get; init; } = DownloadMode.Video;
    public int? Height { get; init; }            // null = Best
    public string Container { get; init; } = "mp4";
    public string AudioFormat { get; init; } = "mp3";
    public string? AudioQuality { get; init; }   // null = Best
    public string? FfmpegPath { get; init; }     // the folder from ToolFinder; null = ffmpeg not found
    public string? JsRuntime { get; init; }      // from ToolFinder.JsRuntime; null = yt-dlp's default (deno)
    public string? FormatId { get; init; }       // a formats-table pick ("137+140", "18"); null = simple mode. Video mode only (T7)
}
