using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using WHDM.Models;

namespace WHDM.Core;

public sealed record MediaFormatOption(string Label, string Format, string[] ExtraArgs, string Ext, long? Size = null)
{
    public override string ToString() => Label;
}

public sealed record MediaInfo(string Title, string Ext, bool IsPlaylist, int EntryCount, double? Duration,
    string? Uploader, string Extractor, List<MediaFormatOption> Formats);

/// <summary>Downloads from video/audio sites (YouTube, Dailymotion, Vimeo, … and HLS/DASH streams) through yt-dlp.</summary>
public sealed class MediaDownloader
{
    readonly Func<AppSettings> _settings;

    public MediaDownloader(Func<AppSettings> settings) => _settings = settings;

    public static readonly MediaFormatOption[] Presets =
    [
        new("Best quality", "bv*+ba/b", [], "mp4"),
        new("2160p (4K)", "bv*[height<=2160]+ba/b[height<=2160]", [], "mp4"),
        new("1440p", "bv*[height<=1440]+ba/b[height<=1440]", [], "mp4"),
        new("1080p", "bv*[height<=1080]+ba/b[height<=1080]", [], "mp4"),
        new("720p", "bv*[height<=720]+ba/b[height<=720]", [], "mp4"),
        new("480p", "bv*[height<=480]+ba/b[height<=480]", [], "mp4"),
        new("360p", "bv*[height<=360]+ba/b[height<=360]", [], "mp4"),
        new("Audio only – MP3", "ba/b", ["-x", "--audio-format", "mp3", "--audio-quality", "0"], "mp3"),
        new("Audio only – M4A", "ba[ext=m4a]/ba/b", ["-x", "--audio-format", "m4a"], "m4a"),
        new("Audio only – Opus", "ba/b", ["-x", "--audio-format", "opus"], "opus"),
        new("Audio only – original", "ba/b", ["-x"], "m4a"),
    ];

    public static bool IsAudioPreset(MediaFormatOption o) => o.ExtraArgs.Contains("-x");

    public async Task<MediaInfo> ProbeAsync(DownloadItem ctx, bool playlist, CancellationToken ct)
    {
        var s = _settings();
        var exe = Tools.FindYtDlp(s) ?? throw new FileNotFoundException("yt-dlp is not installed. Install it from Tools → Install yt-dlp.");
        var args = new List<string> { "-J", "--no-warnings", "--no-progress" };
        args.Add(playlist ? "--flat-playlist" : "--no-playlist");
        if (playlist) args.Add("--yes-playlist");
        string? cookieFile = AddCommonArgs(args, ctx, s);
        args.Add(ctx.Url);

        try
        {
            var (code, stdout, stderr) = await RunToEndAsync(exe, args, ct);
            if (code != 0 || string.IsNullOrWhiteSpace(stdout))
                throw new InvalidOperationException(LastError(stderr) ?? $"yt-dlp exited with code {code}");
            return ParseInfo(stdout);
        }
        finally
        {
            TryDelete(cookieFile);
        }
    }

    static MediaInfo ParseInfo(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        double? Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

        var title = Str(root, "title");
        if (title.Length == 0) title = Str(root, "id");
        var extractor = Str(root, "extractor_key");
        var type = Str(root, "_type");

        if (type == "playlist")
        {
            int count = root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array
                ? entries.GetArrayLength()
                : (int)(Num(root, "playlist_count") ?? 0);
            return new MediaInfo(title, "", true, count, null, Str(root, "uploader"), extractor, new());
        }

        var formats = new List<(MediaFormatOption opt, double height, double tbr, bool audio)>();
        if (root.TryGetProperty("formats", out var fmts) && fmts.ValueKind == JsonValueKind.Array)
        {
            foreach (var f in fmts.EnumerateArray())
            {
                var id = Str(f, "format_id");
                var vcodec = Str(f, "vcodec");
                var acodec = Str(f, "acodec");
                var ext = Str(f, "ext");
                var proto = Str(f, "protocol");
                var note = Str(f, "format_note");
                if (id.Length == 0 || proto == "mhtml" || note.Contains("storyboard", StringComparison.OrdinalIgnoreCase)) continue;

                bool hasVideo = vcodec != "none" && (vcodec.Length > 0 || Num(f, "height") != null);
                bool hasAudio = acodec != "none"; // empty = unknown (typical for HLS), assume muxed
                if (!hasVideo && !hasAudio && vcodec != "") continue;

                long? size = (long?)(Num(f, "filesize") ?? Num(f, "filesize_approx"));
                double height = Num(f, "height") ?? 0;
                double tbr = Num(f, "tbr") ?? 0;
                var sizeText = size is > 0 ? " – " + Util.FormatSize(size.Value) : "";
                string label;
                string spec;
                string[] extra = [];
                if (hasVideo)
                {
                    var fps = Num(f, "fps") ?? 0;
                    var res = height > 0 ? $"{height}p{(fps > 30 ? ((int)fps).ToString(CultureInfo.InvariantCulture) : "")}" : (note.Length > 0 ? note : id);
                    var vc = vcodec.Split('.')[0];
                    label = hasAudio
                        ? $"{res} {ext} ({vc}+{acodec.Split('.')[0]}){sizeText}"
                        : $"{res} {ext} ({vc}, + best audio){sizeText}";
                    spec = hasAudio ? id : $"{id}+ba/{id}";
                }
                else
                {
                    var abr = Num(f, "abr") ?? tbr;
                    label = $"Audio {(abr > 0 ? $"{abr:0}kbps " : "")}{ext} ({acodec.Split('.')[0]}){sizeText}";
                    spec = id;
                    extra = ["-x"];
                }
                formats.Add((new MediaFormatOption($"[{id}] {label}", spec, extra, ext, size), height, tbr, !hasVideo));
            }
        }

        var ordered = formats
            .OrderBy(f => f.audio)
            .ThenByDescending(f => f.height)
            .ThenByDescending(f => f.tbr)
            .Select(f => f.opt)
            .ToList();

        return new MediaInfo(title, Str(root, "ext"), false, 1, Num(root, "duration"), Str(root, "uploader"), extractor, ordered);
    }

    public async Task RunAsync(DownloadItem item, CancellationToken ct)
    {
        var s = _settings();
        var exe = Tools.FindYtDlp(s) ?? throw new FileNotFoundException("yt-dlp is not installed. Install it from Tools → Install yt-dlp.");
        Directory.CreateDirectory(item.Folder);

        var args = new List<string>
        {
            "--newline", "--progress", "--no-colors", "--no-mtime", "--continue", "--windows-filenames",
            "--progress-template",
            "download:[wdm] %(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(info.playlist_index)s|%(info.n_entries)s|%(progress.fragment_index)s|%(progress.fragment_count)s",
            "--print", "after_move:[wdmfile] %(filepath)s",
            "-f", string.IsNullOrWhiteSpace(item.MediaFormat) ? "bv*+ba/b" : item.MediaFormat,
            "-P", item.Folder,
            "--concurrent-fragments", Math.Clamp(item.MaxConnections, 1, 16).ToString(CultureInfo.InvariantCulture),
            "--retries", s.RetryCount.ToString(CultureInfo.InvariantCulture),
            "--fragment-retries", s.RetryCount.ToString(CultureInfo.InvariantCulture),
        };
        args.AddRange(item.MediaExtraArgs);

        bool audio = item.MediaExtraArgs.Contains("-x");
        if (s.PreferMp4 && !audio && !item.MediaExtraArgs.Contains("--merge-output-format")) args.AddRange(["--merge-output-format", "mp4"]);
        if (s.SpeedLimitKBps > 0) args.AddRange(["--limit-rate", $"{s.SpeedLimitKBps}K"]);

        var ffmpeg = Tools.FindFfmpeg(s);
        if (ffmpeg != null) args.AddRange(["--ffmpeg-location", Path.GetDirectoryName(ffmpeg)!]);

        var baseName = EscapeTemplate(Path.GetFileNameWithoutExtension(item.FileName));
        if (item.Playlist)
        {
            args.Add("--yes-playlist");
            args.AddRange(["-o", EscapeTemplate(item.FileName) + "/%(playlist_index|0)03d - %(title).150B.%(ext)s"]);
        }
        else
        {
            args.Add("--no-playlist");
            args.AddRange(["-o", (baseName.Length > 0 ? baseName : "%(title).180B") + ".%(ext)s"]);
        }

        string? cookieFile = AddCommonArgs(args, item, s);
        args.Add(item.Url);

        var psi = CreateStartInfo(exe, args);
        using var proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var errors = new StringBuilder();
        string? lastError = null;
        int finishedFiles = 0;

        void OnLine(string? line)
        {
            if (string.IsNullOrEmpty(line)) return;
            if (line.StartsWith("[wdm] ", StringComparison.Ordinal)) { ParseProgress(item, line[6..]); return; }
            if (line.StartsWith("[wdmfile] ", StringComparison.Ordinal))
            {
                var path = line[10..].Trim();
                finishedFiles++;
                if (!item.Playlist && File.Exists(path))
                {
                    item.Folder = Path.GetDirectoryName(path)!;
                    item.FileName = Path.GetFileName(path);
                    try { item.TotalBytes = item.DownloadedBytes = new FileInfo(path).Length; } catch { /* ignore */ }
                }
                return;
            }
            if (line.StartsWith("ERROR:", StringComparison.Ordinal))
            {
                lastError = line[6..].Trim();
                lock (errors) errors.AppendLine(line);
            }
        }

        proc.OutputDataReceived += (_, e) => OnLine(e.Data);
        proc.ErrorDataReceived += (_, e) => OnLine(e.Data);

        try
        {
            item.Status = DownloadStatus.Connecting;
            item.StatusDetail = "Extracting media info…";
            proc.Start();
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
            using (ct.Register(() => { try { proc.Kill(entireProcessTree: true); } catch { /* exited */ } }))
                await proc.WaitForExitAsync(CancellationToken.None);
            ct.ThrowIfCancellationRequested();

            if (proc.ExitCode != 0)
                throw new InvalidOperationException(lastError ?? $"yt-dlp exited with code {proc.ExitCode}");
            if (finishedFiles == 0 && !item.Playlist)
                throw new InvalidOperationException(lastError ?? "yt-dlp finished without producing a file.");

            if (item.Playlist)
            {
                item.StatusDetail = $"{finishedFiles} file(s)";
                item.TotalBytes = item.DownloadedBytes = DirectorySize(item.FullPath);
            }
        }
        finally
        {
            TryDelete(cookieFile);
        }
    }

    static void ParseProgress(DownloadItem item, string data)
    {
        var p = data.Split('|');
        if (p.Length < 10) return;
        static double? D(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

        var status = p[0];
        var done = D(p[1]);
        var total = D(p[2]) ?? D(p[3]);
        var speed = D(p[4]);
        var idx = p[6];
        var count = p[7];
        var frag = p[8];
        var frags = p[9];

        if (status == "finished")
        {
            item.Status = DownloadStatus.Processing;
            item.Speed = 0;
            item.StatusDetail = "Processing (merge / convert)…";
            return;
        }

        item.Status = DownloadStatus.Downloading;
        if (total is > 0) item.TotalBytes = (long)total.Value;
        if (done != null) item.DownloadedBytes = (long)done.Value;
        item.Speed = speed ?? 0;

        var detail = new List<string>();
        if (idx != "NA" && count != "NA") detail.Add($"Item {idx}/{count}");
        if (frag != "NA" && frags != "NA") detail.Add($"Fragment {frag}/{frags}");
        item.StatusDetail = detail.Count > 0 ? string.Join(" · ", detail) : null;
    }

    /// <summary>Adds cookie, referer and user-agent options. Returns a temp cookie file to delete afterwards.</summary>
    static string? AddCommonArgs(List<string> args, DownloadItem item, AppSettings s)
    {
        if (!string.IsNullOrEmpty(item.Referer)) args.AddRange(["--referer", item.Referer]);
        if (!string.IsNullOrEmpty(item.UserAgent)) args.AddRange(["--user-agent", item.UserAgent]);
        foreach (var (k, v) in item.Headers) args.AddRange(["--add-headers", $"{k}:{v}"]);

        if (!string.IsNullOrWhiteSpace(s.CookiesFromBrowser))
        {
            args.AddRange(["--cookies-from-browser", s.CookiesFromBrowser]);
            return null;
        }
        if (string.IsNullOrWhiteSpace(item.Cookies) || !Uri.TryCreate(item.Url, UriKind.Absolute, out var uri)) return null;

        // Cookies handed over by the browser extension, written as a Netscape cookie file scoped to the site.
        var dir = Path.Combine(Store.DataDir, "cookies");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"{item.Id}-{Environment.TickCount64}.txt");
        var host = uri.Host;
        var parts = host.Split('.');
        var domain = parts.Length >= 2 ? "." + string.Join('.', parts[^2..]) : host;
        var sb = new StringBuilder("# Netscape HTTP Cookie File\n");
        foreach (var pair in item.Cookies.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq <= 0) continue;
            sb.Append(domain).Append("\tTRUE\t/\tFALSE\t2147483647\t")
              .Append(pair[..eq]).Append('\t').Append(pair[(eq + 1)..]).Append('\n');
        }
        File.WriteAllText(file, sb.ToString());
        args.AddRange(["--cookies", file]);
        return file;
    }

    static ProcessStartInfo CreateStartInfo(string exe, IEnumerable<string> args)
    {
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        psi.Environment["PYTHONUTF8"] = "1";
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        return psi;
    }

    static async Task<(int code, string stdout, string stderr)> RunToEndAsync(string exe, IEnumerable<string> args, CancellationToken ct)
    {
        using var p = Process.Start(CreateStartInfo(exe, args))!;
        var o = p.StandardOutput.ReadToEndAsync(ct);
        var e = p.StandardError.ReadToEndAsync(ct);
        using (ct.Register(() => { try { p.Kill(true); } catch { /* exited */ } }))
            await p.WaitForExitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return (p.ExitCode, await o, await e);
    }

    static string? LastError(string stderr) =>
        stderr.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR:"))?[6..].Trim();

    static string EscapeTemplate(string s) => s.Replace("%", "%%");

    static long DirectorySize(string dir)
    {
        try { return Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) : 0; }
        catch { return 0; }
    }

    static void TryDelete(string? file)
    {
        if (file == null) return;
        try { File.Delete(file); } catch { /* ignore */ }
    }
}
