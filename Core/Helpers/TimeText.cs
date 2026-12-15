namespace Core.Helpers;

// m:ss below an hour, h:mm:ss above. Used for video length and time left.
public static class TimeText
{
    public static string Format(TimeSpan t) =>
        // TotalHours, not Hours: a 25-hour stream must not show as 1:00:00
        t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{t:m\\:ss}";
}
