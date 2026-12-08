using System.Diagnostics;
using System.IO.Compression;

namespace WHDM.Core;

/// <summary>Finds, installs and updates the external helpers: yt-dlp (site extraction) and ffmpeg (merging/conversion).</summary>
public static class Tools
{
    const string YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
    const string FfmpegUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip";

    public static string? FindYtDlp(AppSettings s) => Find(s.YtDlpPath, "yt-dlp.exe");
    public static string? FindFfmpeg(AppSettings s) => Find(s.FfmpegPath, "ffmpeg.exe");

    static string? Find(string configured, string exe)
    {
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured)) return configured;
        foreach (var dir in new[] { Path.Combine(AppContext.BaseDirectory, "tools"), AppContext.BaseDirectory, Store.ToolsDir })
        {
            var p = Path.Combine(dir, exe);
            if (File.Exists(p)) return p;
        }
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var p = Path.Combine(dir.Trim('"'), exe);
                if (File.Exists(p)) return p;
            }
            catch { /* bad PATH entry */ }
        }
        return null;
    }

    public static async Task<string> InstallYtDlpAsync(IProgress<string>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Store.ToolsDir);
        var target = Path.Combine(Store.ToolsDir, "yt-dlp.exe");
        await DownloadFileAsync(YtDlpUrl, target, "yt-dlp", progress, ct);
        return target;
    }

    public static async Task<string> InstallFfmpegAsync(IProgress<string>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Store.ToolsDir);
        var zip = Path.Combine(Store.ToolsDir, "ffmpeg.zip");
        await DownloadFileAsync(FfmpegUrl, zip, "ffmpeg", progress, ct);
        progress?.Report("Extracting ffmpeg…");
        await Task.Run(() =>
        {
            using var archive = ZipFile.OpenRead(zip);
            foreach (var entry in archive.Entries)
            {
                var name = entry.Name.ToLowerInvariant();
                if (name is "ffmpeg.exe" or "ffprobe.exe" && entry.FullName.Contains("/bin/"))
                    entry.ExtractToFile(Path.Combine(Store.ToolsDir, entry.Name), true);
            }
        }, ct);
        File.Delete(zip);
        var exe = Path.Combine(Store.ToolsDir, "ffmpeg.exe");
        if (!File.Exists(exe)) throw new FileNotFoundException("ffmpeg.exe was not found in the downloaded archive.");
        return exe;
    }

    /// <summary>True when the yt-dlp in use is WHDM's own copy (safe to self-update).</summary>
    public static bool OwnsYtDlp(AppSettings s) =>
        FindYtDlp(s) is { } p && Path.GetFullPath(p).StartsWith(Path.GetFullPath(Store.ToolsDir), StringComparison.OrdinalIgnoreCase);

    /// <summary>Runs "yt-dlp -U" and returns its output.</summary>
    public static async Task<string> UpdateYtDlpAsync(AppSettings s, CancellationToken ct)
    {
        var exe = FindYtDlp(s) ?? throw new FileNotFoundException("yt-dlp is not installed.");
        var psi = new ProcessStartInfo(exe, "-U")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync(ct);
        var errTask = p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return ((await outTask) + (await errTask)).Trim();
    }

    static async Task DownloadFileAsync(string url, string target, string label, IProgress<string>? progress, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("User-Agent", "WHDM");
        using var resp = await HttpDownloader.Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var total = resp.Content.Headers.ContentLength ?? -1;
        var tmp = target + ".tmp";
        await using (var src = await resp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(tmp))
        {
            var buf = new byte[81920];
            long done = 0;
            var sw = Stopwatch.StartNew();
            int n;
            while ((n = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n), ct);
                done += n;
                if (sw.ElapsedMilliseconds > 250)
                {
                    sw.Restart();
                    progress?.Report(total > 0
                        ? $"Downloading {label}: {Util.FormatSize(done)} / {Util.FormatSize(total)} ({done * 100 / total}%)"
                        : $"Downloading {label}: {Util.FormatSize(done)}");
                }
            }
        }
        File.Move(tmp, target, true);
        progress?.Report($"{label} installed.");
    }
}
