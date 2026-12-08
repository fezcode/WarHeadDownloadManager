using System.Buffers;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.Win32.SafeHandles;
using WHDM.Models;

namespace WHDM.Core;

public sealed record ProbeResult(long Length, bool Resumable, string? FileName, string? ContentType, string FinalUrl);

/// <summary>
/// Multi-connection HTTP downloader. The file starts as one segment; each idle connection takes the
/// unfinished segment with the most bytes left and splits it in half (dynamic segmentation), so all
/// connections stay busy until the end. Progress is kept per segment, which makes downloads resumable.
/// </summary>
public sealed class HttpDownloader
{
    const int BufferSize = 64 * 1024;
    const long MinSplit = 512 * 1024; // never split a segment into halves smaller than this
    static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);

    public static readonly HttpClient Client = CreateClient();

    readonly SpeedLimiter _limiter;
    readonly Func<AppSettings> _settings;

    public HttpDownloader(SpeedLimiter limiter, Func<AppSettings> settings)
    {
        _limiter = limiter;
        _settings = settings;
    }

    static HttpClient CreateClient()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 20,
            AutomaticDecompression = DecompressionMethods.None,
            MaxConnectionsPerServer = 128,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(20),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        };
        return new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
    }

    public static HttpRequestMessage CreateRequest(DownloadItem item, string userAgent, HttpMethod? method = null)
    {
        var req = new HttpRequestMessage(method ?? HttpMethod.Get, item.Url);
        req.Headers.TryAddWithoutValidation("User-Agent", string.IsNullOrEmpty(item.UserAgent) ? userAgent : item.UserAgent);
        req.Headers.TryAddWithoutValidation("Accept", "*/*");
        if (!string.IsNullOrEmpty(item.Referer)) req.Headers.TryAddWithoutValidation("Referer", item.Referer);
        if (!string.IsNullOrEmpty(item.Cookies)) req.Headers.TryAddWithoutValidation("Cookie", item.Cookies);
        foreach (var (k, v) in item.Headers) req.Headers.TryAddWithoutValidation(k, v);
        return req;
    }

    public static async Task<ProbeResult> ProbeAsync(DownloadItem item, string userAgent, CancellationToken ct)
    {
        using var req = CreateRequest(item, userAgent);
        req.Headers.Range = new RangeHeaderValue(0, 0);
        using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Server responded {(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode);

        long length = -1;
        bool resumable = false;
        if (resp.StatusCode == HttpStatusCode.PartialContent && resp.Content.Headers.ContentRange?.Length is long l)
        {
            length = l;
            resumable = true;
        }
        else if (resp.Content.Headers.ContentLength is long cl)
        {
            length = cl;
        }

        var finalUrl = resp.RequestMessage?.RequestUri?.ToString() ?? item.Url;
        var cd = resp.Content.Headers.ContentDisposition;
        string? name = cd?.FileNameStar ?? cd?.FileName;
        if (!string.IsNullOrWhiteSpace(name)) name = Util.SanitizeFileName(name.Trim('"', ' '));
        else name = Util.FileNameFromUrl(finalUrl);

        var ctype = resp.Content.Headers.ContentType?.MediaType;
        if (!Path.HasExtension(name) && ctype != null)
        {
            var ext = ExtensionForMime(ctype);
            if (ext != null) name += ext;
        }
        return new ProbeResult(length, resumable, name, ctype, finalUrl);
    }

    static string? ExtensionForMime(string mime) => mime.ToLowerInvariant() switch
    {
        "video/mp4" => ".mp4",
        "video/webm" => ".webm",
        "video/x-matroska" => ".mkv",
        "audio/mpeg" => ".mp3",
        "audio/mp4" => ".m4a",
        "audio/ogg" => ".ogg",
        "audio/wav" or "audio/x-wav" => ".wav",
        "application/pdf" => ".pdf",
        "application/zip" => ".zip",
        "application/x-7z-compressed" => ".7z",
        "application/x-rar-compressed" or "application/vnd.rar" => ".rar",
        "application/x-msdownload" => ".exe",
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        "text/html" => ".html",
        _ => null,
    };

    public async Task RunAsync(DownloadItem item, CancellationToken ct)
    {
        var settings = _settings();
        Directory.CreateDirectory(item.Folder);

        bool haveState = item.Resumable && item.TotalBytes > 0 && item.Segments.Count > 0 && File.Exists(item.PartPath);
        if (!haveState)
        {
            var probe = await ProbeAsync(item, settings.UserAgent, ct);
            lock (item.Sync)
            {
                item.TotalBytes = probe.Length;
                item.Resumable = probe.Resumable && probe.Length > 0;
                item.Segments.Clear();
                item.DownloadedBytes = 0;
                if (item.Resumable) item.Segments.Add(new Segment { Start = 0, End = probe.Length - 1 });
            }
        }

        item.Status = DownloadStatus.Downloading;
        if (item.Resumable) await RunSegmentedAsync(item, settings, ct);
        else await RunSingleAsync(item, settings, ct);

        ct.ThrowIfCancellationRequested();
        var part = item.PartPath;
        if (File.Exists(item.FullPath))
        {
            // Something else took the name meanwhile; pick a free one (ignoring our own .wdmpart).
            var stem = Path.GetFileNameWithoutExtension(item.FileName);
            var ext = Path.GetExtension(item.FileName);
            for (int i = 1; File.Exists(item.FullPath); i++) item.FileName = $"{stem} ({i}){ext}";
        }
        File.Move(part, item.FullPath);
    }

    async Task RunSingleAsync(DownloadItem item, AppSettings settings, CancellationToken ct)
    {
        int attempt = 0;
        while (true)
        {
            try
            {
                item.DownloadedBytes = 0;
                using var req = CreateRequest(item, settings.UserAgent);
                using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();
                if (resp.Content.Headers.ContentLength is long len) item.TotalBytes = len;
                await using var stream = await resp.Content.ReadAsStreamAsync(ct);
                await using var fs = new FileStream(item.PartPath, FileMode.Create, FileAccess.Write, FileShare.Read, BufferSize, true);
                item.ActiveConnections = 1;
                var buf = ArrayPool<byte>.Shared.Rent(BufferSize);
                try
                {
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    while (true)
                    {
                        stall.CancelAfter(StallTimeout);
                        int n = await stream.ReadAsync(buf.AsMemory(0, BufferSize), stall.Token);
                        if (n == 0) break;
                        await _limiter.WaitAsync(n, ct);
                        await fs.WriteAsync(buf.AsMemory(0, n), ct);
                        item.AddDownloaded(n);
                    }
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(buf);
                    item.ActiveConnections = 0;
                }
                if (item.TotalBytes > 0 && item.DownloadedBytes < item.TotalBytes)
                    throw new IOException("Connection closed before the download finished.");
                item.TotalBytes = item.DownloadedBytes;
                return;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && IsRetryable(ex) && attempt++ < settings.RetryCount)
            {
                item.StatusDetail = $"Retrying ({attempt}/{settings.RetryCount}): {ex.Message}";
                await Task.Delay(Backoff(attempt), ct);
            }
        }
    }

    async Task RunSegmentedAsync(DownloadItem item, AppSettings settings, CancellationToken ct)
    {
        // Preallocate so every connection can write at its own offset.
        using (var fs = new FileStream(item.PartPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
            if (fs.Length != item.TotalBytes) fs.SetLength(item.TotalBytes);

        lock (item.Sync)
        {
            foreach (var s in item.Segments) s.Active = false;
            item.DownloadedBytes = item.Segments.Sum(s => Math.Min(s.Downloaded, s.End - s.Start + 1));
        }

        using var handle = File.OpenHandle(item.PartPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, FileOptions.Asynchronous);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        int connections = Math.Clamp(item.MaxConnections, 1, 32);
        var workers = Enumerable.Range(0, connections).Select(i => Task.Run(async () =>
        {
            // Stagger connection start a little, like a browser would.
            if (i > 0) await Task.Delay(i * 150, cts.Token);
            await WorkerAsync(item, handle, settings, cts.Token);
        }, cts.Token)).ToList();

        try
        {
            await Task.WhenAll(workers);
        }
        catch
        {
            cts.Cancel();
            try { await Task.WhenAll(workers); } catch { /* collected below */ }
            ct.ThrowIfCancellationRequested();
            var errors = workers.Where(w => w.IsFaulted).SelectMany(w => w.Exception!.InnerExceptions).ToList();
            if (errors.Count > 0) throw errors[0];
            throw;
        }

        lock (item.Sync)
        {
            if (item.Segments.Any(s => !s.Done))
                throw new IOException("Download ended with missing parts; resume to try again.");
            item.DownloadedBytes = item.TotalBytes;
        }
    }

    async Task WorkerAsync(DownloadItem item, SafeFileHandle handle, AppSettings settings, CancellationToken ct)
    {
        var seg = NextSegment(item);
        while (seg != null && !ct.IsCancellationRequested)
        {
            try
            {
                lock (item.Sync) item.ActiveConnections++;
                await DownloadSegmentAsync(item, seg, handle, settings, ct);
            }
            finally
            {
                lock (item.Sync)
                {
                    item.ActiveConnections--;
                    seg.Active = false;
                }
            }
            seg = NextSegment(item);
        }
    }

    /// <summary>Gives a connection an idle segment, or splits the largest active one.</summary>
    static Segment? NextSegment(DownloadItem item)
    {
        lock (item.Sync)
        {
            var idle = item.Segments.Where(s => !s.Done && !s.Active).OrderByDescending(s => s.Remaining).FirstOrDefault();
            if (idle != null)
            {
                idle.Active = true;
                return idle;
            }

            var biggest = item.Segments.Where(s => !s.Done && s.Active).OrderByDescending(s => s.Remaining).FirstOrDefault();
            if (biggest == null || biggest.Remaining < MinSplit * 2) return null;

            long mid = biggest.Position + biggest.Remaining / 2;
            var created = new Segment { Start = mid, End = biggest.End, Active = true };
            biggest.End = mid - 1;
            item.Segments.Add(created);
            return created;
        }
    }

    async Task DownloadSegmentAsync(DownloadItem item, Segment seg, SafeFileHandle handle, AppSettings settings, CancellationToken ct)
    {
        int attempt = 0;
        var buf = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            while (true)
            {
                long from, to;
                lock (item.Sync)
                {
                    if (seg.Done) return;
                    from = seg.Position;
                    to = seg.End;
                }

                try
                {
                    using var req = CreateRequest(item, settings.UserAgent);
                    req.Headers.Range = new RangeHeaderValue(from, to);
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    stall.CancelAfter(StallTimeout);
                    using var resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stall.Token);
                    if (resp.StatusCode != HttpStatusCode.PartialContent)
                    {
                        if (resp.IsSuccessStatusCode)
                            throw new NonRetryableException("Server stopped accepting ranged requests; restart the download.");
                        throw new HttpRequestException($"Server responded {(int)resp.StatusCode} {resp.ReasonPhrase}", null, resp.StatusCode);
                    }

                    await using var stream = await resp.Content.ReadAsStreamAsync(stall.Token);
                    while (true)
                    {
                        long remaining;
                        lock (item.Sync) remaining = seg.Remaining;
                        if (remaining <= 0) return; // reached our end (it may have shrunk after a split)

                        stall.CancelAfter(StallTimeout);
                        int want = (int)Math.Min(BufferSize, remaining);
                        int n = await stream.ReadAsync(buf.AsMemory(0, want), stall.Token);
                        if (n == 0) break; // server closed early; reconnect from current position

                        await _limiter.WaitAsync(n, ct);
                        long pos;
                        lock (item.Sync)
                        {
                            // A split can only move End to at least MinSplit past Position, so n always fits.
                            n = (int)Math.Min(n, seg.Remaining);
                            pos = seg.Position;
                        }
                        if (n <= 0) return;
                        await RandomAccess.WriteAsync(handle, buf.AsMemory(0, n), pos, ct);
                        lock (item.Sync)
                        {
                            seg.Downloaded += n;
                            item.DownloadedBytes += n;
                        }
                        attempt = 0;
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested && IsRetryable(ex))
                {
                    if (++attempt > settings.RetryCount) throw;
                    item.StatusDetail = $"Connection retry ({attempt}/{settings.RetryCount}): {ex.Message}";
                    await Task.Delay(Backoff(attempt), ct);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buf);
        }
    }

    static bool IsRetryable(Exception ex) => ex switch
    {
        NonRetryableException => false,
        HttpRequestException h when h.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone
            or HttpStatusCode.Unauthorized or HttpStatusCode.RequestedRangeNotSatisfiable => false,
        HttpRequestException or IOException or OperationCanceledException => true,
        _ => false,
    };

    static TimeSpan Backoff(int attempt) => TimeSpan.FromSeconds(Math.Min(30, Math.Pow(2, attempt - 1)));

    sealed class NonRetryableException(string message) : Exception(message);
}
