using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Core.Helpers;

namespace Core.Services;

// Owns the app's own yt-dlp copy: picks the right file, downloads and verifies it once, reports its version.
public class YtDlpManager
{
    // Nightly: yt-dlp's README recommends it for regular users; stable is "often stale" when sites change
    private const string ReleaseUrl = "https://github.com/yt-dlp/yt-dlp-nightly-builds/releases/latest/download/";

    private readonly HttpClient _http;
    private readonly YtDlpService _ytDlp;
    private readonly string _folder;
    private readonly TimeSpan _stallTimeout;
    private readonly Lock _ensureLock = new();
    private Task<string>? _ensure;

    // DI uses this one: the binary lives in the app's data folder
    public YtDlpManager(HttpClient http, YtDlpService ytDlp)
        : this(http, ytDlp, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DlpDeck"))
    {
    }

    // stallTimeout: how long the download may go without any data. Tests pass a short one.
    public YtDlpManager(HttpClient http, YtDlpService ytDlp, string folder, TimeSpan? stallTimeout = null)
    {
        _http = http;
        _ytDlp = ytDlp;
        _folder = folder;
        _stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(30);
    }

    public string ExePath => Path.Combine(_folder, AssetName(CurrentOs(), RuntimeInformation.OSArchitecture));

    public static string AssetName(OSPlatform os, Architecture arch) => arch switch
    {
        Architecture.X64 when os == OSPlatform.Windows => "yt-dlp.exe",
        Architecture.Arm64 when os == OSPlatform.Windows => "yt-dlp_arm64.exe",
        Architecture.X64 when os == OSPlatform.Linux => "yt-dlp_linux",
        Architecture.Arm64 when os == OSPlatform.Linux => "yt-dlp_linux_aarch64",
        Architecture.X64 or Architecture.Arm64 when os == OSPlatform.OSX => "yt-dlp_macos", // universal build
        _ => throw new PlatformNotSupportedException($"No yt-dlp build for {os} {arch}"),
    };

    // SHA2-256SUMS lines look like "<hex>  <file name>"; the name must match exactly (yt-dlp is not yt-dlp.exe)
    public static string? FindHash(string sums, string asset) =>
        sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(parts => parts.Length == 2 && parts[1] == asset)?[0];

    // Every caller shares one download. A failed one, or a copy deleted since (antivirus), is started again on the next call.
    public Task<string> EnsureAsync()
    {
        lock (_ensureLock)
        {
            if (_ensure is null || _ensure.IsFaulted || _ensure.IsCanceled
                || (_ensure.IsCompletedSuccessfully && !File.Exists(_ensure.Result)))
                _ensure = DownloadIfMissingAsync();
            return _ensure;
        }
    }

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        var exe = await EnsureAsync();
        var lines = new ConcurrentQueue<string>();

        var exitCode = await _ytDlp.RunAsync(exe, ["--version"], new SyncProgress<string>(lines.Enqueue), ct);

        // Versions look like 2026.12.12; skip any warning line printed before it
        var version = lines.FirstOrDefault(line => line.Length > 0 && char.IsDigit(line[0]));
        if (exitCode != 0 || version is null)
            throw new InvalidOperationException($"yt-dlp --version failed: {string.Join(" ", lines)}");
        return version;
    }

    private async Task<string> DownloadIfMissingAsync()
    {
        var exe = ExePath;
        if (File.Exists(exe))
            return exe;

        Directory.CreateDirectory(_folder);
        var asset = Path.GetFileName(exe);
        // Unique name: two app windows started at once must not write the same file
        var tmp = Path.Combine(_folder, Path.GetRandomFileName());
        // HttpClient.Timeout only covers the headers. This stops a download that stalls halfway, and is reset whenever
        // data arrives: a fixed total limit would fail every time on a slow line (24 MB in 5 min needs 80 KB/s).
        using var timeout = new CancellationTokenSource(_stallTimeout);

        try
        {
            // Checksums first: if a release lands between the two requests, the hash differs and the next try fixes it
            var sums = await _http.GetStringAsync(ReleaseUrl + "SHA2-256SUMS", timeout.Token);
            var expected = FindHash(sums, asset)
                           ?? throw new InvalidDataException($"{asset} is missing from SHA2-256SUMS");
            timeout.CancelAfter(_stallTimeout);

            await using (var download = await _http.GetStreamAsync(ReleaseUrl + asset, timeout.Token))
            await using (var file = File.Create(tmp))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await download.ReadAsync(buffer, timeout.Token)) > 0)
                {
                    timeout.CancelAfter(_stallTimeout);
                    await file.WriteAsync(buffer.AsMemory(0, read), timeout.Token);
                }
            }

            string actual;
            await using (var file = File.OpenRead(tmp))
                actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file, timeout.Token));
            if (actual != expected)
                throw new InvalidDataException($"Checksum mismatch for {asset}. Start the app again.");

            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                                          | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                                          | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

            try
            {
                File.Move(tmp, exe);
            }
            catch (IOException) when (File.Exists(exe))
            {
                // Another app window finished first; its copy passed the same check
            }

            return exe;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"No data from GitHub for {_stallTimeout.TotalSeconds} seconds while downloading {asset}");
        }
        finally
        {
            File.Delete(tmp); // never leave a half-written file; no-op after the move
        }
    }

    private static OSPlatform CurrentOs() =>
        new[] { OSPlatform.Windows, OSPlatform.Linux, OSPlatform.OSX }.FirstOrDefault(RuntimeInformation.IsOSPlatform);
}
