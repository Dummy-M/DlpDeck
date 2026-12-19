using System.Text.RegularExpressions;

namespace Core.Helpers;

// The command as one line for the log (R4), quoted the way ProcessStartInfo.ArgumentList passes it on Windows.
// shortcut: Windows (CommandLineToArgvW) quoting only; in bash a `$` or backtick inside quotes would still expand.
// yt-dlp's templates use %(...)s, so this is fine until an argument holds a `$`.
public static class CommandLine
{
    // Whitespace or a shell character (& would start a second command, | a pipe), or an empty argument
    private static readonly Regex NeedsQuotes = new(@"^$|[\s""&|<>^%()]");

    public static string Format(string exe, IEnumerable<string> args) =>
        string.Join(" ", new[] { exe }.Concat(args).Select(Quote));

    private static string Quote(string arg)
    {
        if (!NeedsQuotes.IsMatch(arg))
            return arg;
        // Backslashes count only before a quote: there they are doubled, as are the ones before the closing quote
        var escaped = Regex.Replace(arg, @"(\\*)""", @"$1$1\""");
        escaped = Regex.Replace(escaped, @"(\\+)$", "$1$1");
        return $"\"{escaped}\"";
    }
}
