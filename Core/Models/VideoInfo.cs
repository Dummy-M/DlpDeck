using Core.Helpers;
using System.Text.Json.Serialization;

namespace Core.Models;

// The fields DlpDeck uses from yt-dlp's -J output
public record VideoInfo
{
    [JsonPropertyName("_type")]
    public string? Type { get; init; }           // "video" or "playlist"

    [JsonPropertyName("id")]
    public string Id { get; init; } = "";

    [JsonPropertyName("title")]
    public string Title { get; init; } = "";

    // Some sites have no channel, only an uploader
    [JsonPropertyName("channel")]
    public string? Channel { get => field ?? Uploader; init; }

    [JsonPropertyName("uploader")]
    public string? Uploader { get; init; }

    [JsonPropertyName("duration")]
    public double? Duration { get; init; }       // seconds

    [JsonPropertyName("thumbnail")]
    public string? Thumbnail { get; init; }

    [JsonPropertyName("webpage_url")]
    public string? WebpageUrl { get; init; }

    [JsonPropertyName("live_status")]
    public string? LiveStatus { get; init; }     // not_live, is_live, is_upcoming, was_live, post_live

    // Every format yt-dlp found, for the formats table. A playlist has none, so missing means empty.
    [JsonPropertyName("formats")]
    public IReadOnlyList<FormatInfo> Formats { get; init => field = value ?? []; } = [];

    // null = v1 can download it. multi_video (e.g. a post holding several videos) has no formats of its own, like a playlist.
    public string? UnsupportedReason =>
        Type is "playlist" or "multi_video" ? "Playlists come in v2"
        : LiveStatus is "is_live" or "is_upcoming" ? "Live streams aren't supported yet"
        : null;

    // yt-dlp's own duration_string is "19" for 19 seconds, so build m:ss / h:mm:ss here
    public string DurationText => Duration is double seconds ? TimeText.Format(TimeSpan.FromSeconds(seconds)) : "";
}
