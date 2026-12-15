namespace Core.Helpers;

// Closing the app skips a download's own clean-up (Q1), so leftovers in DlpDeck/tmp are swept before the next one
public static class StaleFolders
{
    // A running download writes its .part (or ffmpeg its output) all the time, so another window's live folder is never this quiet
    private static readonly TimeSpan QuietFor = TimeSpan.FromHours(1);

    public static void Delete(string root)
    {
        if (!Directory.Exists(root))
            return;

        var cutoff = DateTime.UtcNow - QuietFor;
        foreach (var folder in Directory.EnumerateDirectories(root))
        {
            try
            {
                if (LastWrite(folder) < cutoff)
                    Directory.Delete(folder, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still locked or already gone: try again next time
            }
        }
    }

    // The folder's own time counts too: a folder created a moment ago may have no files yet
    private static DateTime LastWrite(string folder) =>
        Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(File.GetLastWriteTimeUtc)
            .Append(Directory.GetLastWriteTimeUtc(folder))
            .Max();
}
