namespace Core.Enums;

// What one yt-dlp format row holds
public enum FormatKind
{
    Video,      // video only, needs an audio row merged in
    Audio,      // audio only
    Combined,   // video and audio in one file, works without ffmpeg
}
