using System.Diagnostics;
using System.Text;

namespace WHDM.Core;

public static class Util
{
    /// <summary>The app version, from the assembly (set by &lt;Version&gt; in WHDM.csproj).</summary>
    public static string AppVersion
    {
        get
        {
            var v = typeof(Util).Assembly.GetName().Version;
            return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static readonly Dictionary<string, string[]> Categories = new()
    {
        ["Compressed"] = ["zip", "rar", "7z", "tar", "gz", "tgz", "bz2", "xz", "zst", "iso", "cab", "arj", "lz", "lzma"],
        ["Documents"] = ["pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "odt", "ods", "odp", "txt", "rtf", "epub", "mobi", "csv", "md", "djvu"],
        ["Music"] = ["mp3", "m4a", "aac", "flac", "wav", "ogg", "opus", "wma", "alac", "aiff", "ape", "mka"],
        ["Video"] = ["mp4", "mkv", "webm", "avi", "mov", "wmv", "flv", "m4v", "mpg", "mpeg", "3gp", "ts", "m2ts", "vob", "ogv"],
        ["Programs"] = ["exe", "msi", "msix", "appx", "apk", "dmg", "pkg", "deb", "rpm", "appimage", "bat", "jar"],
        ["Images"] = ["jpg", "jpeg", "png", "gif", "webp", "bmp", "svg", "tif", "tiff", "heic", "avif", "ico", "psd"],
    };

    public static string CategoryFor(string fileName)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        foreach (var (cat, exts) in Categories)
            if (exts.Contains(ext)) return cat;
        return "Other";
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 0) return "Unknown";
        string[] u = ["B", "KB", "MB", "GB", "TB"];
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes} B" : $"{v:0.##} {u[i]}";
    }

    public static string FormatSpeed(double bps) => bps <= 0 ? "" : FormatSize((long)bps) + "/s";

    public static string FormatEta(double seconds)
    {
        if (seconds <= 0 || double.IsInfinity(seconds) || double.IsNaN(seconds)) return "";
        var t = TimeSpan.FromSeconds(Math.Min(seconds, 359999));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes:00}m" : t.TotalMinutes >= 1 ? $"{t.Minutes}m {t.Seconds:00}s" : $"{t.Seconds}s";
    }

    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "download";
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(invalid.Contains(c) || c < 32 ? '_' : c);
        var s = sb.ToString().Trim().TrimEnd('.', ' ');
        if (s.Length > 200)
        {
            var ext = Path.GetExtension(s);
            s = s[..(200 - ext.Length)] + ext;
        }
        return s.Length == 0 ? "download" : s;
    }

    /// <summary>Returns a file name in folder that does not collide with an existing file or partial download.</summary>
    public static string UniqueFileName(string folder, string fileName, ISet<string>? reserved = null)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = fileName;
        for (int i = 1; ; i++)
        {
            var full = Path.Combine(folder, candidate);
            bool taken = File.Exists(full) || File.Exists(full + ".wdmpart") ||
                         (reserved?.Contains(full.ToLowerInvariant()) ?? false);
            if (!taken) return candidate;
            candidate = $"{name} ({i}){ext}";
        }
    }

    public static string FileNameFromUrl(string url)
    {
        try
        {
            var u = new Uri(url);
            var last = Uri.UnescapeDataString(u.AbsolutePath.TrimEnd('/').Split('/').LastOrDefault() ?? "");
            if (!string.IsNullOrWhiteSpace(last)) return SanitizeFileName(last);
            return SanitizeFileName(u.Host);
        }
        catch
        {
            return "download";
        }
    }

    public static bool IsHttpUrl(string? s) =>
        Uri.TryCreate(s?.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps);

    static readonly string[] MediaHosts =
    [
        "youtube.com", "youtu.be", "youtube-nocookie.com", "dailymotion.com", "dai.ly", "vimeo.com", "twitch.tv",
        "twitter.com", "x.com", "tiktok.com", "instagram.com", "facebook.com", "fb.watch", "soundcloud.com",
        "bandcamp.com", "reddit.com", "v.redd.it", "bilibili.com", "rumble.com", "odysee.com", "streamable.com",
        "mixcloud.com", "vk.com", "ok.ru", "bitchute.com", "kick.com", "nicovideo.jp", "imgur.com", "pinterest.com",
        "tumblr.com", "ted.com", "archive.org", "music.youtube.com", "audiomack.com", "coub.com", "9gag.com",
    ];

    public static bool IsKnownMediaSite(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return false;
        var host = u.Host.ToLowerInvariant();
        return MediaHosts.Any(h => host == h || host.EndsWith("." + h));
    }

    public static bool IsStreamManifest(string url)
    {
        var path = url.Split('?', '#')[0].ToLowerInvariant();
        return path.EndsWith(".m3u8") || path.EndsWith(".mpd") || path.EndsWith(".f4m") || path.EndsWith(".ism/manifest");
    }

    /// <summary>True for URLs worth reacting to when they show up on the clipboard.</summary>
    public static bool LooksDownloadable(string url)
    {
        if (!IsHttpUrl(url)) return false;
        if (IsKnownMediaSite(url) && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.AbsolutePath.Length > 1) return true;
        if (IsStreamManifest(url)) return true;
        var ext = Path.GetExtension(url.Split('?', '#')[0]).TrimStart('.').ToLowerInvariant();
        return ext.Length > 0 && Categories.Values.Any(e => e.Contains(ext)) && !Categories["Images"].Contains(ext);
    }

    public static void OpenPath(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* ignore */ }
    }

    public static void ShowInFolder(string path)
    {
        try
        {
            if (File.Exists(path)) Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path)) Process.Start("explorer.exe", $"\"{path}\"");
            else if (Directory.Exists(Path.GetDirectoryName(path))) Process.Start("explorer.exe", $"\"{Path.GetDirectoryName(path)}\"");
        }
        catch { /* ignore */ }
    }
}
