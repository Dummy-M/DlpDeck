using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Core.Helpers;

namespace Core.Services;

// The one place that starts yt-dlp. Singleton: Dispose (app close) kills every process it started.
public sealed class YtDlpService : IDisposable
{
    private readonly CancellationTokenSource _shutdown = new();

    // Returns the exit code. Lines from stdout and stderr go to onLine; Progress<T> delivers them on the UI thread.
    public async Task<int> RunAsync(string exe, IEnumerable<string> args, IProgress<string>? onLine = null, CancellationToken ct = default)
    {
        var startInfo = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Without these .NET decodes with the console code page and Japanese titles turn into garbage.
            // yt-dlp's side is ArgsBuilder's --encoding utf-8 (PYTHONIOENCODING alone still dropped them, Q5).
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var arg in args)
            startInfo.ArgumentList.Add(arg);

        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => { if (e.Data is not null) onLine?.Report(e.Data); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is not null) onLine?.Report(e.Data); };

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdown.Token);
        linked.Token.ThrowIfCancellationRequested();

        // The command first, for the log. No reader mistakes it for output: they look for "{", "ERROR:", a digit or our [dlp…] markers.
        onLine?.Report("> " + CommandLine.Format(exe, startInfo.ArgumentList));
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using (linked.Token.Register(() => Kill(process)))
        {
            // No token here: after a kill, wait until the process is really gone and its output is read
            await process.WaitForExitAsync();
        }

        linked.Token.ThrowIfCancellationRequested();
        return process.ExitCode;
    }

    public void Dispose() => _shutdown.Cancel();

    private static void Kill(Process process)
    {
        try
        {
            // Whole tree: yt-dlp starts ffmpeg, which must die too
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception)
        {
            // Already exited or exiting
        }
    }
}
