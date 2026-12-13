using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using WHDM.Chrome;
using WHDM.Core;
using WHDM.Models;

namespace WHDM.Views;

public sealed partial class MainWindow
{
    // ───────────────────────────── Toolbar ─────────────────────────────

    void AddClick(object sender, RoutedEventArgs e) => OpenAddWindow(new AddRequest());

    void PasteClick(object sender, RoutedEventArgs e) => PasteLink();

    void PasteLink()
    {
        var text = _tray?.ReadClipboardText()?.Trim() ?? "";
        var urls = SplitUrls(text);
        if (urls.Count == 1) { _ignoreClipboard = text; OpenAddWindow(new AddRequest { Url = urls[0] }); }
        else if (urls.Count > 1) { _ignoreClipboard = text; OpenBatch(urls.Select(u => new BridgeLink { Url = u }).ToList(), null, null, null, true); }
        else OpenAddWindow(new AddRequest());
    }

    static List<string> SplitUrls(string text) =>
        text.Split(['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries).Where(Util.IsHttpUrl).Distinct().ToList();

    void ResumeClick(object sender, RoutedEventArgs e) => ForSelected(_mgr.StartNow);
    void PauseClick(object sender, RoutedEventArgs e) => ForSelected(_mgr.Pause);
    void RemoveClick(object sender, RoutedEventArgs e) => _ = RemoveSelected(false);
    void DeleteFilesClick(object sender, RoutedEventArgs e) => _ = RemoveSelected(true);
    void ResumeAllClick(object sender, RoutedEventArgs e) => _mgr.ResumeAll();
    void PauseAllClick(object sender, RoutedEventArgs e) => _mgr.PauseAll();
    void OpenDownloadsClick(object sender, RoutedEventArgs e) { Directory.CreateDirectory(_mgr.Settings.DownloadFolder); Util.ShowInFolder(_mgr.Settings.DownloadFolder); }
    void OpenDataClick(object sender, RoutedEventArgs e) { Directory.CreateDirectory(Store.DataDir); Util.ShowInFolder(Store.DataDir); }
    void BatchClick(object sender, RoutedEventArgs e)
    {
        var urls = SplitUrls(_tray?.ReadClipboardText() ?? "");
        OpenBatch(urls.Select(u => new BridgeLink { Url = u }).ToList(), null, null, null, true);
    }

    void OpenFolderClick(object sender, RoutedEventArgs e)
    {
        var i = Selected().FirstOrDefault();
        if (i != null) Util.ShowInFolder(i.FullPath);
        else OpenDownloadsClick(sender, e);
    }

    void ClearFinishedClick(object sender, RoutedEventArgs e)
    {
        foreach (var i in _mgr.Items.Where(i => i.Status == DownloadStatus.Completed).ToList()) _mgr.Remove(i, false);
    }

    void ForSelected(Action<DownloadItem> action)
    {
        foreach (var i in Selected()) action(i);
    }

    async Task RemoveSelected(bool withFiles)
    {
        var sel = Selected();
        if (sel.Count == 0) return;
        if (withFiles)
        {
            if (await WindowChrome.Message(Root.XamlRoot, "Delete files?",
                    $"Remove {sel.Count} download(s) and delete their files from disk. This cannot be undone.", "Cancel", "Delete")
                != ContentDialogResult.Primary) return;
        }
        else if (sel.Any(i => i.Status != DownloadStatus.Completed))
        {
            if (await WindowChrome.Message(Root.XamlRoot, "Remove downloads?",
                    "Unfinished downloads lose what they have downloaded so far.", "Cancel", "Remove")
                != ContentDialogResult.Primary) return;
        }
        foreach (var i in sel) _mgr.Remove(i, withFiles);
    }

    void OpenItem(DownloadItem i)
    {
        if (i.Status == DownloadStatus.Completed)
        {
            if (File.Exists(i.FullPath) || Directory.Exists(i.FullPath)) Util.OpenPath(i.FullPath);
            else Notify("The file is gone: " + i.FullPath, InfoBarSeverity.Warning);
        }
        else if (!i.IsActive) _mgr.StartNow(i);
    }

    // ───────────────────────────── List interaction ─────────────────────────────

    void RowActionClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not DownloadRow row) return;
        var i = row.Item;
        if (i.Status == DownloadStatus.Completed) OpenItem(i);
        else if (i.IsActive || i.Status == DownloadStatus.Queued) _mgr.Pause(i);
        else _mgr.StartNow(i);
        row.Refresh();
    }

    void RowFolderClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is DownloadRow row) Util.ShowInFolder(row.Item.FullPath);
    }

    void DownloadDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is DownloadRow row) OpenItem(row.Item);
    }

    void DownloadKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (e.Key == Windows.System.VirtualKey.Delete) { _ = RemoveSelected(shift); e.Handled = true; }
        else if (e.Key == Windows.System.VirtualKey.Enter && Selected().FirstOrDefault() is { } i) { OpenItem(i); e.Handled = true; }
    }

    void DownloadRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not DownloadRow row) return;
        if (!DownloadList.SelectedItems.Contains(row))
        {
            DownloadList.SelectedItems.Clear();
            DownloadList.SelectedItems.Add(row);
        }
        var sel = Selected();
        var first = sel[0];
        var menu = new MenuFlyout();
        MenuFlyoutItem Item(string text, string glyph, Action action, bool enabled = true)
        {
            var mi = new MenuFlyoutItem { Text = text, IsEnabled = enabled };
            mi.Click += (_, _) => action();
            menu.Items.Add(mi);
            return mi;
        }
        Item("Open", "", () => OpenItem(first), first.Status == DownloadStatus.Completed);
        Item("Show in folder", "", () => Util.ShowInFolder(first.FullPath));
        menu.Items.Add(new MenuFlyoutSeparator());
        Item("Resume", "", () => ForSelected(_mgr.StartNow), sel.Any(i => !i.IsActive && i.Status != DownloadStatus.Completed));
        Item("Pause", "", () => ForSelected(_mgr.Pause), sel.Any(i => i.IsActive || i.Status == DownloadStatus.Queued));
        Item("Add to queue", "", () => ForSelected(_mgr.Resume), sel.Any(i => i.Status is DownloadStatus.Paused or DownloadStatus.Error));
        Item("Download again", "", async () =>
        {
            if (await WindowChrome.Message(Root.XamlRoot, "Download again?", "Start the selected download(s) over from the beginning.", "Cancel", "Download again")
                == ContentDialogResult.Primary) ForSelected(_mgr.Redownload);
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        Item("Copy address", "", () =>
        {
            var text = string.Join(Environment.NewLine, sel.Select(i => i.Url));
            _ignoreClipboard = text;
            var dp = new DataPackage();
            dp.SetText(text);
            Clipboard.SetContent(dp);
        });
        menu.Items.Add(new MenuFlyoutSeparator());
        Item("Remove from list", "", () => _ = RemoveSelected(false));
        Item("Delete with files…", "", () => _ = RemoveSelected(true));
        menu.ShowAt((FrameworkElement)e.OriginalSource, e.GetPosition((UIElement)e.OriginalSource));
        e.Handled = true;
    }

    // ───────────────────────────── Windows & dialogs ─────────────────────────────

    public void OpenAddWindow(AddRequest req)
    {
        var existing = AddDownloadWindow.Open.FirstOrDefault(w => req.Url.Length > 0 && w.InitialUrl == req.Url);
        if (existing != null) { WindowChrome.BringToFront(existing); return; }
        var win = new AddDownloadWindow(_mgr, req, AppWindow.IsVisible ? this : null);
        win.Show();
    }

    void OpenBatch(List<BridgeLink> links, string? referer, string? cookies, string? userAgent, bool editable)
    {
        var win = new BatchWindow(_mgr, links, referer, cookies, userAgent, editable, AppWindow.IsVisible ? this : null);
        win.Show();
    }

    async void SettingsClick(object sender, RoutedEventArgs e) => await ShowSettings();

    async Task ShowSettings()
    {
        ShowMain();
        var dialog = new SettingsDialog(_mgr.Settings, DesktopAcrylic);
        await WindowChrome.ShowDialog(Root.XamlRoot, dialog);
        var result = dialog.Result;
        int oldPort = _mgr.Settings.BridgePort;
        _mgr.ApplySettings(result);
        if (oldPort != result.BridgePort || !_bridge.Running) StartBridge();
        UpdateTools();
    }

    static bool DesktopAcrylic => Microsoft.UI.Composition.SystemBackdrops.DesktopAcrylicController.IsSupported();

    async void AboutClick(object sender, RoutedEventArgs e) =>
        await WindowChrome.Message(Root.XamlRoot, $"WarHead Download Manager {Util.AppVersion}",
            "WHDM downloads files over many connections at once and resumes where it left off. " +
            "Videos and music from YouTube, Dailymotion and 1800+ other sites come through yt-dlp and ffmpeg.\n\n" +
            $"Settings: {Store.DataDir}\nDownloads: {_mgr.Settings.DownloadFolder}");

    /// <summary>WHDM for Firefox on Mozilla's add-on store.</summary>
    const string FirefoxAddonUrl = "https://addons.mozilla.org/firefox/addon/warhead-download-manager/";

    async void ExtensionClick(object sender, RoutedEventArgs e)
    {
        var status = _bridge.Running
            ? $"WHDM is ready for it, listening on port {_bridge.Port}."
            : $"Browser integration is off right now: {_bridge.LastError} Choose another port in Settings, Desktop.";
        var r = await WindowChrome.Message(Root.XamlRoot, "WHDM for Firefox",
            "Send Firefox downloads, links, videos and music to WHDM: a Download bar on video and audio players, " +
            "MP3 in one click, and every Firefox download of the file types you choose.\n\n" + status,
            "Close", "Get it from Firefox Add-ons");
        if (r == ContentDialogResult.Primary) await Windows.System.Launcher.LaunchUriAsync(new Uri(FirefoxAddonUrl));
    }

    // ───────────────────────────── Tools ─────────────────────────────

    void UpdateTools()
    {
        bool yt = Tools.FindYtDlp(_mgr.Settings) != null;
        bool ff = Tools.FindFfmpeg(_mgr.Settings) != null;
        YtDlpDot.Fill = yt ? Palette.Done : Palette.Error;
        FfmpegDot.Fill = ff ? Palette.Done : Palette.Error;
        ToolTipService.SetToolTip(YtDlpChip, yt ? "yt-dlp is ready. Click to update it." : "yt-dlp is needed for video and audio sites. Click to install.");
        ToolTipService.SetToolTip(FfmpegChip, ff ? "ffmpeg is ready." : "ffmpeg merges HD video with audio and converts to MP3. Click to install.");
    }

    async void ToolChipClick(object sender, RoutedEventArgs e)
    {
        var tool = (string)((FrameworkElement)sender).Tag;
        bool present = tool == "yt-dlp" ? Tools.FindYtDlp(_mgr.Settings) != null : Tools.FindFfmpeg(_mgr.Settings) != null;
        if (!present) await InstallTool(tool);
        else if (tool == "yt-dlp") await UpdateYtDlp();
        else Notify($"ffmpeg: {Tools.FindFfmpeg(_mgr.Settings)}", InfoBarSeverity.Success);
    }

    async void InstallToolClick(object sender, RoutedEventArgs e) => await InstallTool((string)((FrameworkElement)sender).Tag);
    async void UpdateYtDlpClick(object sender, RoutedEventArgs e) => await UpdateYtDlp();

    async Task InstallTool(string tool)
    {
        var progress = new Progress<string>(s => Notify(s, InfoBarSeverity.Informational, sticky: true));
        try
        {
            if (tool == "yt-dlp") await Tools.InstallYtDlpAsync(progress, CancellationToken.None);
            else await Tools.InstallFfmpegAsync(progress, CancellationToken.None);
            Notify($"{tool} is installed.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Notify($"Could not install {tool}: {ex.Message}", InfoBarSeverity.Error);
        }
        UpdateTools();
    }

    /// <summary>
    /// yt-dlp and ffmpeg never have to be on PATH: WHDM finds them (settings, next to the exe, its tools
    /// folder, PATH) and calls them by full path. When missing it installs them into its tools folder,
    /// and it updates its own yt-dlp weekly because sites change often.
    /// </summary>
    async Task EnsureToolsAsync()
    {
        var s = _mgr.Settings;
        if (!s.AutoManageTools) return;
        var installed = new List<string>();
        string current = "";
        var progress = new Progress<string>(m => Notify(m, InfoBarSeverity.Informational, sticky: true));
        try
        {
            if (Tools.FindYtDlp(s) == null)
            {
                current = "yt-dlp";
                Notify("Setting up yt-dlp for video and music sites…", InfoBarSeverity.Informational, sticky: true);
                await Tools.InstallYtDlpAsync(progress, CancellationToken.None);
                installed.Add("yt-dlp");
                UpdateTools();
            }
            else if (Tools.OwnsYtDlp(s) && Tools.FindYtDlp(s) is { } own && File.GetLastWriteTime(own) < DateTime.Now.AddDays(-7))
            {
                current = "yt-dlp";
                await Tools.UpdateYtDlpAsync(s, CancellationToken.None);
                try { File.SetLastWriteTime(own, DateTime.Now); } catch { /* updated file may be locked briefly */ }
            }
            if (Tools.FindFfmpeg(s) == null)
            {
                current = "ffmpeg";
                Notify("Setting up ffmpeg for HD merging and MP3…", InfoBarSeverity.Informational, sticky: true);
                await Tools.InstallFfmpegAsync(progress, CancellationToken.None);
                installed.Add("ffmpeg");
            }
            if (installed.Count > 0) Notify($"{string.Join(" and ", installed)} ready.", InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Notify($"Could not set up {current}: {ex.Message} Click its dot in the status bar to try again.", InfoBarSeverity.Error);
        }
        UpdateTools();
    }

    async Task UpdateYtDlp()
    {
        Notify("Updating yt-dlp…", InfoBarSeverity.Informational, sticky: true);
        try
        {
            var output = await Tools.UpdateYtDlpAsync(_mgr.Settings, CancellationToken.None);
            var last = output.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "Done.";
            Notify("yt-dlp: " + last, InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            Notify("yt-dlp update failed: " + ex.Message, InfoBarSeverity.Error);
        }
        UpdateTools();
    }

    // ───────────────────────────── Notices ─────────────────────────────

    DispatcherTimer? _noticeTimer;

    void NoticeClosed(InfoBar sender, InfoBarClosedEventArgs args) => Notice.Margin = new Thickness(0);

    void Notify(string message, InfoBarSeverity severity, bool sticky = false)
    {
        Notice.Margin = new Thickness(8, 8, 8, 0);
        Notice.Message = message;
        Notice.Severity = severity;
        Notice.IsOpen = true;
        _noticeTimer?.Stop();
        if (sticky) return;
        _noticeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(severity == InfoBarSeverity.Error ? 9 : 5) };
        _noticeTimer.Tick += (_, _) => { _noticeTimer.Stop(); Notice.IsOpen = false; Notice.Margin = new Thickness(0); };
        _noticeTimer.Start();
    }
}
