using System.Text.Json.Serialization;
using Core.Enums;

namespace Core.Models;

// One row of the "formats" list in yt-dlp's -J output, for the formats table
public record FormatInfo
{
    [JsonPropertyName("format_id")]
    public string FormatId { get; init; } = "";

    [JsonPropertyName("ext")]
    public string? Ext { get; init; }

    [JsonPropertyName("vcodec")]
    public string? VCodec { get; init; }         // "none" = no video, null = unknown

    [JsonPropertyName("acodec")]
    public string? ACodec { get; init; }         // "none" = no audio, null = unknown

    [JsonPropertyName("height")]
    public int? Height { get; init; }

    [JsonPropertyName("fps")]
    public double? Fps { get; init; }

    [JsonPropertyName("filesize")]
    public long? FileSize { get; init; }

    [JsonPropertyName("filesize_approx")]
    public long? FileSizeApprox { get; init; }

    [JsonPropertyName("format_note")]
    public string? FormatNote { get; init; }     // "1080p60", "medium, DRC", "storyboard"

    // null = can't be picked: storyboards (pictures) and rows whose codecs yt-dlp doesn't know (T5)
    public FormatKind? Kind => (HasCodec(VCodec), HasCodec(ACodec)) switch
    {
        (true, true) => FormatKind.Combined,
        (true, false) => FormatKind.Video,
        (false, true) => FormatKind.Audio,
        _ => null,
    };

    // "1080p · mp4 · avc1 · 60 fps · 269.1 MB". A missing size (m3u8 rows, T8) or note is left out.
    public string Text => string.Join(" · ", new[]
    {
        Kind == FormatKind.Audio ? null : Height is int h ? $"{h}p" : null,
        Ext,
        Kind switch
        {
            FormatKind.Combined => $"{ShortCodec(VCodec)} + {ShortCodec(ACodec)}",
            FormatKind.Video => ShortCodec(VCodec),
            _ => ShortCodec(ACodec),
        },
        Kind == FormatKind.Audio ? FormatNote : Fps is > 0 ? $"{Fps:0} fps" : null,
        SizeText(FileSize ?? FileSizeApprox),
    }.Where(part => !string.IsNullOrEmpty(part)));

    private static bool HasCodec(string? codec) => codec is not (null or "none");

    // "avc1.64002A" → "avc1": the profile part means nothing to most people
    private static string? ShortCodec(string? codec) => codec?.Split('.')[0];

    // In the user's own culture, like the download speed
    private static string? SizeText(long? bytes) => bytes switch
    {
        null => null,
        >= 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024 * 1024):0.0} GB",
        >= 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.0} MB",
        _ => $"{bytes / 1024.0:0} KB",
    };
}
