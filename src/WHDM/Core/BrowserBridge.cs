using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WHDM.Core;

public sealed class BridgeLink
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("filename")] public string? FileName { get; set; }
    [JsonPropertyName("referer")] public string? Referer { get; set; }
    [JsonPropertyName("kind")] public string? Kind { get; set; }
}

public sealed class BridgeRequest
{
    [JsonPropertyName("url")] public string Url { get; set; } = "";
    [JsonPropertyName("referer")] public string? Referer { get; set; }
    [JsonPropertyName("cookies")] public string? Cookies { get; set; }
    [JsonPropertyName("userAgent")] public string? UserAgent { get; set; }
    [JsonPropertyName("filename")] public string? FileName { get; set; }
    /// <summary>auto | file | media</summary>
    [JsonPropertyName("kind")] public string? Kind { get; set; }
    /// <summary>A direct media URL to fall back to when the page itself is not supported by yt-dlp.</summary>
    [JsonPropertyName("mediaHint")] public string? MediaHint { get; set; }
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("fileSize")] public long? FileSize { get; set; }
    /// <summary>Extract audio in this format (e.g. "mp3") instead of downloading the video.</summary>
    [JsonPropertyName("audioFormat")] public string? AudioFormat { get; set; }
    /// <summary>Several links at once ("download all links / media").</summary>
    [JsonPropertyName("items")] public List<BridgeLink>? Items { get; set; }
}

/// <summary>
/// Tiny HTTP server on 127.0.0.1 that the browser extension talks to. Only extension origins are
/// accepted, and POSTs require a custom header, so ordinary web pages cannot push downloads (a page's
/// request with that header would need a CORS preflight, which is refused).
/// </summary>
public sealed class BrowserBridge : IDisposable
{
    readonly SynchronizationContext _ui;
    readonly Action<BridgeRequest> _onRequest;
    TcpListener? _listener;
    CancellationTokenSource? _cts;

    public int Port { get; private set; }
    public bool Running => _listener != null;
    public string? LastError { get; private set; }

    public BrowserBridge(Action<BridgeRequest> onRequest)
    {
        _ui = SynchronizationContext.Current ?? throw new InvalidOperationException("Create the bridge on the UI thread.");
        _onRequest = onRequest;
    }

    public bool Start(int port)
    {
        Stop();
        try
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            Port = port;
            _cts = new CancellationTokenSource();
            _ = AcceptLoop(_listener, _cts.Token);
            LastError = null;
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _listener = null;
            return false;
        }
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { /* ignore */ }
        _listener = null;
    }

    public void Dispose() => Stop();

    async Task AcceptLoop(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch { break; }
            _ = Task.Run(() => Handle(client), ct);
        }
    }

    async Task Handle(TcpClient client)
    {
        using var _ = client;
        try
        {
            client.ReceiveTimeout = 5000;
            using var stream = client.GetStream();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            // Read headers
            var buffer = new MemoryStream();
            var tmp = new byte[8192];
            int headerEnd = -1;
            while (headerEnd < 0)
            {
                int n = await stream.ReadAsync(tmp, cts.Token);
                if (n == 0) return;
                buffer.Write(tmp, 0, n);
                if (buffer.Length > 64 * 1024) return;
                headerEnd = IndexOf(buffer.GetBuffer(), (int)buffer.Length, "\r\n\r\n"u8);
            }

            var raw = buffer.GetBuffer();
            var headerText = Encoding.ASCII.GetString(raw, 0, headerEnd);
            var lines = headerText.Split("\r\n");
            var reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2) return;
            var method = reqLine[0];
            var path = reqLine[1].Split('?')[0];
            var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in lines.Skip(1))
            {
                int c = l.IndexOf(':');
                if (c > 0) headers[l[..c].Trim()] = l[(c + 1)..].Trim();
            }

            headers.TryGetValue("Origin", out var origin);
            bool originOk = string.IsNullOrEmpty(origin) || origin == "null" ||
                            origin.StartsWith("moz-extension://") || origin.StartsWith("chrome-extension://");
            if (!originOk || method == "OPTIONS")
            {
                await Respond(stream, 403, "{\"error\":\"forbidden\"}");
                return;
            }

            if (method == "GET" && path == "/ping")
            {
                await Respond(stream, 200, "{\"app\":\"WHDM\",\"version\":\"" + Util.AppVersion + "\"}");
                return;
            }

            if (method == "POST" && path == "/show")
            {
                if (!headers.ContainsKey("X-WDM")) { await Respond(stream, 403, "{\"error\":\"missing X-WDM header\"}"); return; }
                int length = headers.TryGetValue("Content-Length", out var cl0) && int.TryParse(cl0, out var len0) ? Math.Min(len0, 65536) : 0;
                var body = await ReadBody(stream, raw, (int)buffer.Length, headerEnd, length, cts.Token);
                string url = "";
                try { url = JsonSerializer.Deserialize<BridgeRequest>(body)?.Url ?? ""; } catch { /* ignore */ }
                _ui.Post(_ => _onRequest(new BridgeRequest { Kind = "show", Url = url }), null);
                await Respond(stream, 200, "{\"ok\":true}");
                return;
            }

            if (method == "POST" && path == "/add")
            {
                if (!headers.ContainsKey("X-WDM"))
                {
                    await Respond(stream, 403, "{\"error\":\"missing X-WDM header\"}");
                    return;
                }
                int length = headers.TryGetValue("Content-Length", out var cl) && int.TryParse(cl, out var len) ? len : 0;
                if (length > 8 * 1024 * 1024) { await Respond(stream, 413, "{\"error\":\"too large\"}"); return; }
                var json = await ReadBody(stream, raw, (int)buffer.Length, headerEnd, length, cts.Token);
                var req = JsonSerializer.Deserialize<BridgeRequest>(json);
                bool valid = req != null && (Util.IsHttpUrl(req.Url) || (req.Items?.Any(i => Util.IsHttpUrl(i.Url)) ?? false));
                if (!valid)
                {
                    await Respond(stream, 400, "{\"error\":\"invalid url\"}");
                    return;
                }
                _ui.Post(_ => _onRequest(req!), null);
                await Respond(stream, 200, "{\"ok\":true}");
                return;
            }

            await Respond(stream, 404, "{\"error\":\"not found\"}");
        }
        catch
        {
            // Broken request: drop it.
        }
    }

    static async Task Respond(NetworkStream stream, int code, string json)
    {
        var body = Encoding.UTF8.GetBytes(json);
        var reason = code switch { 200 => "OK", 400 => "Bad Request", 403 => "Forbidden", 404 => "Not Found", 413 => "Payload Too Large", _ => "Error" };
        var head = $"HTTP/1.1 {code} {reason}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(head));
        await stream.WriteAsync(body);
        await stream.FlushAsync();
    }

    static async Task<string> ReadBody(NetworkStream stream, byte[] raw, int rawLength, int headerEnd, int length, CancellationToken ct)
    {
        var body = new byte[length];
        int have = Math.Min(rawLength - (headerEnd + 4), length);
        Array.Copy(raw, headerEnd + 4, body, 0, have);
        while (have < length)
        {
            int n = await stream.ReadAsync(body.AsMemory(have, length - have), ct);
            if (n == 0) break;
            have += n;
        }
        return Encoding.UTF8.GetString(body, 0, have);
    }

    static int IndexOf(byte[] data, int length, ReadOnlySpan<byte> pattern)
    {
        var idx = data.AsSpan(0, length).IndexOf(pattern);
        return idx;
    }
}
