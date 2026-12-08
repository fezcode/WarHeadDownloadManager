using System.Text.Json.Serialization;

namespace WHDM.Models;

public enum DownloadStatus { Queued, Connecting, Downloading, Processing, Paused, Completed, Error }

public enum DownloadKind { Http, Media }

/// <summary>A byte range of an HTTP download. End is inclusive.</summary>
public sealed class Segment
{
    public long Start { get; set; }
    public long End { get; set; }
    public long Downloaded { get; set; }

    [JsonIgnore] public long Position => Start + Downloaded;
    [JsonIgnore] public long Remaining => End - Position + 1;
    [JsonIgnore] public bool Done => Position > End;
    [JsonIgnore] public bool Active { get; set; }
}

public sealed class DownloadItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Url { get; set; } = "";
    public string? Referer { get; set; }
    public string? Cookies { get; set; }
    public string? UserAgent { get; set; }
    public Dictionary<string, string> Headers { get; set; } = new();

    public DownloadKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string Folder { get; set; } = "";
    public string Category { get; set; } = "Other";

    public DownloadStatus Status { get; set; } = DownloadStatus.Queued;
    public long TotalBytes { get; set; } = -1;
    public long DownloadedBytes { get; set; }
    public bool Resumable { get; set; }
    public int MaxConnections { get; set; } = 8;
    public List<Segment> Segments { get; set; } = new();

    // Media (yt-dlp) options
    public string? MediaFormat { get; set; }
    public List<string> MediaExtraArgs { get; set; } = new();
    public bool Playlist { get; set; }
    public string? FormatLabel { get; set; }

    public DateTime Added { get; set; } = DateTime.Now;
    public DateTime? Finished { get; set; }
    public string? Error { get; set; }

    // Runtime only
    [JsonIgnore] public double Speed { get; set; }
    [JsonIgnore] public string? StatusDetail { get; set; }
    [JsonIgnore] public int ActiveConnections { get; set; }
    [JsonIgnore] public readonly object Sync = new();

    [JsonIgnore] public string FullPath => Path.Combine(Folder, FileName);
    [JsonIgnore] public string PartPath => FullPath + ".wdmpart";

    [JsonIgnore]
    public bool IsActive => Status is DownloadStatus.Connecting or DownloadStatus.Downloading or DownloadStatus.Processing;

    [JsonIgnore]
    public double Progress => TotalBytes > 0 ? Math.Clamp((double)DownloadedBytes / TotalBytes, 0, 1) : (Status == DownloadStatus.Completed ? 1 : 0);

    public void AddDownloaded(long n)
    {
        lock (Sync) DownloadedBytes += n;
    }
}
