namespace WHDM.Core;

public sealed class AppSettings
{
    public const string DefaultUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:140.0) Gecko/20100101 Firefox/140.0";

    public string DownloadFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "WHDM");

    public bool UseCategoryFolders { get; set; } = true;
    public int MaxConnections { get; set; } = 8;
    public int MaxConcurrentDownloads { get; set; } = 3;
    public int SpeedLimitKBps { get; set; }
    public int RetryCount { get; set; } = 10;

    public bool ShowDialogForBrowserDownloads { get; set; } = true;
    public bool MonitorClipboard { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public bool NotifyOnComplete { get; set; } = true;
    public bool ResumeOnStartup { get; set; }

    /// <summary>Browser yt-dlp reads cookies from ("", firefox, chrome, edge, brave, opera, vivaldi).</summary>
    public string CookiesFromBrowser { get; set; } = "";
    public bool PreferMp4 { get; set; } = true;
    public string DefaultMediaQuality { get; set; } = "Best quality";

    /// <summary>Download yt-dlp/ffmpeg when missing and keep WHDM's own yt-dlp updated.</summary>
    public bool AutoManageTools { get; set; } = true;
    public string YtDlpPath { get; set; } = "";
    public string FfmpegPath { get; set; } = "";

    public int BridgePort { get; set; } = 47800;
    public string UserAgent { get; set; } = DefaultUserAgent;

    // Appearance
    /// <summary>0 = follow Windows, 1 = light, 2 = dark (ElementTheme values).</summary>
    public int Theme { get; set; } = 2;
    public string Accent { get; set; } = "#F2C230";
    public int Glass { get; set; } = 30;

    // Window state
    public int[]? WindowBounds { get; set; }
    public bool WindowMaximized { get; set; }
    public int[]? ColumnWidths { get; set; }
}
