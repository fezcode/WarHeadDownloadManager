using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;
using WHDM.Chrome;
using WHDM.Core;
using WHDM.Models;

namespace WHDM.Views;

public sealed partial class MainWindow
{
    TrayIcon? _tray;
    bool _exiting;
    bool _toldAboutTray;
    string? _lastClipboard;
    string? _ignoreClipboard;
    string? _lastCompletedPath;

    OverlappedPresenter Frame => (OverlappedPresenter)AppWindow.Presenter;

    // ───────────────────────────── Caption ─────────────────────────────

    void UpdateCaption()
    {
        if (AppWindow.Presenter is not OverlappedPresenter p) return;
        bool maximized = p.State == OverlappedPresenterState.Maximized;
        MaximizeGlyph.Glyph = maximized ? "" : "";
        var label = maximized ? "Restore" : "Maximize";
        AutomationProperties.SetName(MaximizeButton, label);
        ToolTipService.SetToolTip(MaximizeButton, label);
    }

    void MinimizeClick(object sender, RoutedEventArgs e)
    {
        if (_mgr.Settings.MinimizeToTray) AppWindow.Hide();
        else Frame.Minimize();
    }

    void MaximizeClick(object sender, RoutedEventArgs e)
    {
        if (Frame.State == OverlappedPresenterState.Maximized) Frame.Restore();
        else Frame.Maximize();
    }

    void CloseClick(object sender, RoutedEventArgs e) => Close();

    public void ShowMain() => WindowChrome.BringToFront(this);

    // ───────────────────────────── Lifecycle ─────────────────────────────

    void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_exiting && _mgr.Settings.MinimizeToTray)
        {
            args.Cancel = true;
            AppWindow.Hide();
            if (!_toldAboutTray && _mgr.ActiveCount > 0)
            {
                _toldAboutTray = true;
                _tray?.ShowBalloon("Still downloading", "WHDM keeps going in the tray. Right-click the icon to exit.");
            }
            return;
        }
        SaveWindow();
        _timer.Stop();
        _bridge.Stop();
        _mgr.Shutdown();
        foreach (var w in AddDownloadWindow.Open.ToList()) w.Close();
        foreach (var w in BatchWindow.Open.ToList()) w.Close();
        _tray?.Dispose();
        _tray = null;
    }

    async void ExitClick(object sender, RoutedEventArgs e) => await ExitApp();

    async Task ExitApp()
    {
        if (_mgr.ActiveCount > 0)
        {
            ShowMain();
            if (await WindowChrome.Message(Root.XamlRoot, "Exit WHDM?",
                    "Running downloads will be paused. You can resume them next time.", "Cancel", "Exit") != ContentDialogResult.Primary)
                return;
        }
        _exiting = true;
        Close();
    }

    void RestoreWindow(AppSettings s)
    {
        if (s.WindowBounds is { Length: 4 } b && b[2] > 300 && b[3] > 200)
        {
            var rect = new RectInt32(b[0], b[1], b[2], b[3]);
            bool onScreen = DisplayArea.FindAll().Any(d =>
            {
                var a = d.WorkArea;
                return rect.X < a.X + a.Width && rect.X + rect.Width > a.X && rect.Y < a.Y + a.Height && rect.Y + 40 > a.Y;
            });
            if (onScreen)
            {
                AppWindow.MoveAndResize(rect);
                return;
            }
        }
        WindowChrome.Place(this, 1180, 740);
    }

    void SaveWindow()
    {
        var s = _mgr.Settings;
        s.WindowMaximized = Frame.State == OverlappedPresenterState.Maximized;
        if (Frame.State == OverlappedPresenterState.Restored)
            s.WindowBounds = [AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height];
        Store.SaveSettings(s);
    }

    void InstallAccelerators()
    {
        void Add(VirtualKey key, VirtualKeyModifiers mods, Action action)
        {
            var acc = new KeyboardAccelerator { Key = key, Modifiers = mods };
            acc.Invoked += (_, e) => { action(); e.Handled = true; };
            Root.KeyboardAccelerators.Add(acc);
        }
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Add(VirtualKey.N, VirtualKeyModifiers.Control, () => OpenAddWindow(new AddRequest()));
        Add((VirtualKey)188, VirtualKeyModifiers.Control, () => _ = ShowSettings()); // Ctrl+,
        Add(VirtualKey.F, VirtualKeyModifiers.Control, () => SearchBox.Focus(FocusState.Keyboard));
        Root.KeyDown += (_, e) =>
        {
            bool ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (ctrl && e.Key == VirtualKey.V && FocusManager.GetFocusedElement(Root.XamlRoot) is not TextBox)
            {
                PasteLink();
                e.Handled = true;
            }
        };
    }

    // ───────────────────────────── Tray & clipboard ─────────────────────────────

    void SetupTray()
    {
        _tray = new TrayIcon(WindowChrome.Handle(this), WindowChrome.IconPath, "WarHead Download Manager");
        _tray.AddMenuItem("Open WHDM", ShowMain);
        _tray.AddMenuItem("New download…", () => OpenAddWindow(new AddRequest()));
        _tray.AddSeparator();
        _tray.AddMenuItem("Resume all", () => _mgr.ResumeAll());
        _tray.AddMenuItem("Pause all", () => _mgr.PauseAll());
        _tray.AddSeparator();
        _tray.AddMenuItem("Exit", () => _ = ExitApp());
        _tray.Activated += ShowMain;
        _tray.BalloonClicked += () =>
        {
            if (_lastCompletedPath != null) Util.ShowInFolder(_lastCompletedPath);
            else ShowMain();
        };
        _tray.ClipboardChanged += () => DispatcherQueue.TryEnqueue(CheckClipboard);
    }

    void CheckClipboard()
    {
        if (!_mgr.Settings.MonitorClipboard || _tray == null) return;
        var text = _tray.ReadClipboardText()?.Trim();
        if (string.IsNullOrEmpty(text) || text == _lastClipboard || text == _ignoreClipboard) return;
        _lastClipboard = text;
        if (text.Contains('\n') || !Util.LooksDownloadable(text)) return;
        if (_mgr.Items.Any(i => i.Url == text && i.Status != DownloadStatus.Completed)) return;
        OpenAddWindow(new AddRequest { Url = text });
    }

    void OnItemFinished(DownloadItem item)
    {
        UpdateCounts();
        if (!_mgr.Settings.NotifyOnComplete || _tray == null) return;
        if (item.Status == DownloadStatus.Completed)
        {
            _lastCompletedPath = item.FullPath;
            _tray.ShowBalloon("Download complete", DownloadRow.DisplayName(item));
        }
        else if (item.Status == DownloadStatus.Error)
        {
            _lastCompletedPath = null;
            _tray.ShowBalloon("Download failed", $"{DownloadRow.DisplayName(item)}\n{item.Error}", error: true);
        }
    }

    // ───────────────────────────── Browser bridge ─────────────────────────────

    void StartBridge()
    {
        bool ok = _bridge.Start(_mgr.Settings.BridgePort);
        BridgeDot.Fill = ok ? Palette.Done : Palette.Error;
        BridgeLabel.Text = ok ? $"Firefox :{_bridge.Port}" : "Firefox off";
        ToolTipService.SetToolTip(BridgeChip, ok
            ? $"Listening for the Firefox extension on 127.0.0.1:{_bridge.Port}"
            : $"Browser integration is off: {_bridge.LastError}");
    }

    void OnBridgeRequest(BridgeRequest req)
    {
        if (req.Kind == "show")
        {
            ShowMain();
            if (Util.IsHttpUrl(req.Url)) OpenAddWindow(new AddRequest { Url = req.Url });
            return;
        }

        if (req.Items is { Count: > 0 })
        {
            OpenBatch(req.Items, req.Referer, req.Cookies, req.UserAgent, false);
            return;
        }

        var add = new AddRequest
        {
            Url = req.Url, Referer = req.Referer, Cookies = req.Cookies, UserAgent = req.UserAgent,
            FileName = req.FileName, Kind = req.Kind ?? "auto", MediaHint = req.MediaHint, Title = req.Title, AudioFormat = req.AudioFormat,
        };
        if (_mgr.Settings.ShowDialogForBrowserDownloads) OpenAddWindow(add);
        else
        {
            var item = AddDownloadWindow.CreateQuick(_mgr, add);
            _mgr.Add(item, true);
            _tray?.ShowBalloon("Download added", DownloadRow.DisplayName(item));
        }
    }

    // ───────────────────────────── Drag & drop ─────────────────────────────

    void RootDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.WebLink) || e.DataView.Contains(StandardDataFormats.Text))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "Download";
        }
    }

    async void RootDrop(object sender, DragEventArgs e)
    {
        string text = "";
        if (e.DataView.Contains(StandardDataFormats.WebLink)) text = (await e.DataView.GetWebLinkAsync()).ToString();
        else if (e.DataView.Contains(StandardDataFormats.Text)) text = await e.DataView.GetTextAsync();
        var urls = SplitUrls(text);
        if (urls.Count == 1) OpenAddWindow(new AddRequest { Url = urls[0] });
        else if (urls.Count > 1) OpenBatch(urls.Select(u => new BridgeLink { Url = u }).ToList(), null, null, null, true);
    }
}
