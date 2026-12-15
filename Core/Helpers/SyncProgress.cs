namespace Core.Helpers;

// Reports right away on the calling thread. Progress<T> posts later, which is too late when a caller reads the lines after RunAsync returns.
public class SyncProgress<T>(Action<T> report) : IProgress<T>
{
    public void Report(T value) => report(value);
}
