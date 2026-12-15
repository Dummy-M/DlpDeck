using System.Globalization;
using Core.Models;

namespace Core.Services;

// Reads the lines our own templates make yt-dlp print (ArgsBuilder adds them), never yt-dlp's English text.
public static class ProgressParser
{
    public const string ProgressMarker = "[dlp] ";      // status|downloaded|total|estimate|speed|eta|fragment|fragments
    public const string StageMarker = "[dlp-pp] ";      // status|postprocessor
    public const string FormatsMarker = "[dlp-formats] "; // format ids, "395+140" = two streams
    public const string FileMarker = "[dlp-file] ";     // final path, after conversion and move

    public static DownloadProgress? ParseProgress(string line)
    {
        if (!line.StartsWith(ProgressMarker))
            return null;
        var parts = line[ProgressMarker.Length..].Split('|');
        if (parts.Length != 8)
            return null;

        var finished = parts[0] == "finished";
        var downloaded = Number(parts[1]);
        var total = Number(parts[2]) ?? Number(parts[3]);
        var (fragment, fragments) = (Number(parts[6]), Number(parts[7]));
        // A fragmented stream (YouTube's HLS) has no total, and its estimate jumps around (13% → 7%).
        // Fragments done only go up, so they are the better percent there.
        var percent = finished ? 100
            : fragment is double f && fragments is > 0 ? Math.Min(100, f / fragments.Value * 100)
            : downloaded is double d && total is > 0 ? Math.Min(100, d / total.Value * 100) // the estimate can be too low
            : (double?)null;
        return new DownloadProgress(percent, Number(parts[4]), (int?)Number(parts[5]), finished);
    }

    // Only the steps that take a while get a text; the rest keep the last status
    public static string? ParseStage(string line) => line switch
    {
        StageMarker + "started|Merger" => "Merging video and audio…",
        StageMarker + "started|ExtractAudio" => "Converting audio…",
        StageMarker + "started|VideoRemuxer" => "Remuxing…",
        _ => null,
    };

    public static int? ParseParts(string line) =>
        line.StartsWith(FormatsMarker) ? line[FormatsMarker.Length..].Split('+').Length : null;

    // yt-dlp always prints "1715946.78". The user's culture would read it as 1715946,78 (de-DE) or fail (sv-SE).
    // NA, or anything else that isn't a number, means unknown.
    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;
}
