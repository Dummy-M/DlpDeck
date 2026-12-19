using System.Collections.Concurrent;
using System.IO.Compression;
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

    // The unpacked build: the exe plus its _internal folder. The one-file build unpacked itself on every run (1.6 s vs 0.57 s, P8).
    public string ExePath => Path.Combine(InstallFolder, AssetName(CurrentOs(), RuntimeInformation.OSArchitecture));

    private string InstallFolder => Path.Combine(_folder, "yt-dlp");

    // The exe's name, which is also its name inside the zip
    public static string AssetName(OSPlatform os, Architecture arch) => arch switch
    {
        Architecture.X64 when os == OSPlatform.Windows => "yt-dlp.exe",
        Architecture.Arm64 when os == OSPlatform.Windows => "yt-dlp_arm64.exe",
        Architecture.X64 when os == OSPlatform.Linux => "yt-dlp_linux",
        Architecture.Arm64 when os == OSPlatform.Linux => "yt-dlp_linux_aarch64",
        Architecture.X64 or Architecture.Arm64 when os == OSPlatform.OSX => "yt-dlp_macos", // universal build
        _ => throw new PlatformNotSupportedException($"No yt-dlp build for {os} {arch}"),
    };

    // Only the Windows zips are named differently from their exe (checked in the nightly release, 2026-12-15)
    public static string ZipName(string assetName) => assetName switch
    {
        "yt-dlp.exe" => "yt-dlp_win.zip",
        "yt-dlp_arm64.exe" => "yt-dlp_win_arm64.zip",
        _ => assetName + ".zip",
    };

    // SHA2-256SUMS lines look like "<hex>  <file name>"; the name must match exactly (yt-dlp is not yt-dlp.exe)
    public static string? FindHash(string sums, string asset) =>
        sums.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(parts => parts.Length == 2 && parts[1] == asset)?[0];

    // Every caller shares one download. A failed one, or a copy deleted since (antivirus), is started again on the next call.
    // ct only stops this caller's wait (Stop on a first start, R2); the download goes on for the others.
    public Task<string> EnsureAsync(CancellationToken ct = default)
    {
        lock (_ensureLock)
        {
            if (_ensure is null || _ensure.IsFaulted || _ensure.IsCanceled
                || (_ensure.IsCompletedSuccessfully && !File.Exists(_ensure.Result)))
                _ensure = DownloadIfMissingAsync();
            return _ensure.WaitAsync(ct);
        }
    }

    public async Task<string> GetVersionAsync(CancellationToken ct = default)
    {
        var exe = await EnsureAsync(ct);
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

        var asset = ZipName(Path.GetFileName(exe));
        // Its own folder in tmp (two app windows started at once must not share one), so an install cut off
        // by closing the app is swept like a download's leftovers (Q1). Same drive as the install, so Move works.
        var tempRoot = Path.Combine(_folder, "tmp");
        StaleFolders.Delete(tempRoot);
        var work = Path.Combine(tempRoot, Path.GetRandomFileName());
        Directory.CreateDirectory(work);
        var tmp = Path.Combine(work, asset);
        var unpacked = Path.Combine(work, "yt-dlp");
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

            ZipFile.ExtractToDirectory(tmp, unpacked);
            var unpackedExe = Path.Combine(unpacked, Path.GetFileName(exe));
            if (!File.Exists(unpackedExe))
                throw new InvalidDataException($"{asset} has no {Path.GetFileName(exe)} inside");
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(unpackedExe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                                                  | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                                                  | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);

            // A folder without its exe is what antivirus leaves behind (P9): replace it
            if (Directory.Exists(InstallFolder) && !File.Exists(exe))
                Directory.Delete(InstallFolder, recursive: true);
            try
            {
                Directory.Move(unpacked, InstallFolder);
            }
            catch (IOException) when (File.Exists(exe))
            {
                // Another app window finished first; its copy passed the same check
            }

            // The one-file build from before 5.9; nothing uses it any more
            TryDelete(() => File.Delete(Path.Combine(_folder, Path.GetFileName(exe))));
            return exe;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"No data from GitHub for {_stallTimeout.TotalSeconds} seconds while downloading {asset}");
        }
        finally
        {
            // Never leave a half-written zip or half-unpacked folder; after a successful move only the zip is left
            TryDelete(() => Directory.Delete(work, recursive: true));
        }
    }

    // Clean-up only: a locked file must not turn a working install into an error
    private static void TryDelete(Action delete)
    {
        try
        {
            delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static OSPlatform CurrentOs() =>
        new[] { OSPlatform.Windows, OSPlatform.Linux, OSPlatform.OSX }.FirstOrDefault(RuntimeInformation.IsOSPlatform);
}
