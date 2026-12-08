using System.Collections.ObjectModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using WHDM.Chrome;
using WHDM.Core;
using WHDM.Models;

namespace WHDM.Views;

public sealed partial class MainWindow : Window
{
    readonly DownloadManager _mgr;
    readonly BrowserBridge _bridge;
    readonly ObservableCollection<DownloadRow> _rows = new();
    readonly Dictionary<string, DownloadRow> _rowById = new();
    readonly ObservableCollection<NavEntry> _nav = new();
    readonly ObservableCollection<NavEntry> _cats = new();
    readonly DispatcherQueueTimer _timer;
    readonly Queue<double> _speedHistory = new();
    readonly SolidColorBrush _segmentActive = new();
    string _filter = "all";
    string _search = "";
    bool _syncingNav;
    int _tick;

    static readonly string[] CategoryOrder = ["Video", "Music", "Documents", "Compressed", "Programs", "Images", "Other"];

    public MainWindow(AppSettings settings, string? startUrl, bool startHidden)
    {
        InitializeComponent();
        Palette.Apply(Palette.Hex(settings.Accent), (ElementTheme)Math.Clamp(settings.Theme, 0, 2), settings.Glass);
        WindowChrome.Setup(this, Root, DragSurface, 780, 500);
        GraphFill.Fill = Palette.SignalSoft;
        CloseButton.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 196, 43, 28));
        CloseButton.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 160, 35, 24));
        CloseButton.Resources["ButtonForegroundPointerOver"] = new SolidColorBrush(Microsoft.UI.Colors.White);
        CloseButton.Resources["ButtonForegroundPressed"] = new SolidColorBrush(Microsoft.UI.Colors.White);
        GraphLine.Stroke = Palette.Signal;
        Palette.Changed += () => _segmentActive.Color = Palette.Shade(Palette.Accent, 255, 0.55);
        _segmentActive.Color = Palette.Shade(Palette.Accent, 255, 0.55);
        AppWindow.Changed += (_, _) => UpdateCaption();
        AppWindow.Closing += OnClosing;
        Closed += (_, _) => Application.Current.Exit();

        _mgr = new DownloadManager(settings);
        _bridge = new BrowserBridge(OnBridgeRequest);

        BuildNav();
        DownloadList.ItemsSource = _rows;
        _mgr.ItemAdded += i => { if (Matches(i)) InsertRow(i); UpdateCounts(); };
        _mgr.ItemRemoved += i => { RemoveRow(i); UpdateCounts(); };
        _mgr.ItemFinished += OnItemFinished;
        RebuildRows();
        UpdateCounts();

        _timer = DispatcherQueue.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(500);
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();

        RestoreWindow(settings);
        InstallAccelerators();
        Activate();
        if (settings.WindowMaximized && AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter p) p.Maximize();
        UpdateCaption();

        SetupTray();
        StartBridge();
        UpdateTools();
        _mgr.Pump();
        _ = EnsureToolsAsync();

        if (startHidden) AppWindow.Hide();
        else WindowChrome.Enter((Page, 6));

        if (startUrl != null) DispatcherQueue.TryEnqueue(() => OpenAddWindow(new AddRequest { Url = startUrl }));
    }

    // ───────────────────────────── Sidebar ─────────────────────────────

    void BuildNav()
    {
        _nav.Add(new NavEntry { Key = "all", Label = "All" });
        _nav.Add(new NavEntry { Key = "active", Label = "Downloading" });
        _nav.Add(new NavEntry { Key = "unfinished", Label = "Unfinished" });
        _nav.Add(new NavEntry { Key = "finished", Label = "Finished" });
        _nav.Add(new NavEntry { Key = "failed", Label = "Failed" });
        foreach (var c in CategoryOrder)
            _cats.Add(new NavEntry { Key = "cat:" + c, Label = c, Swatch = Palette.Category(c).Ink, SwatchVisibility = Visibility.Visible });
        NavList.ItemsSource = _nav;
        CategoryList.ItemsSource = _cats;
        NavList.SelectedIndex = 0;
    }

    void NavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingNav) return;
        var list = (ListView)sender;
        if (list.SelectedItem is not NavEntry entry) return;
        _syncingNav = true;
        (list == NavList ? CategoryList : NavList).SelectedItem = null;
        _syncingNav = false;
        _filter = entry.Key;
        RebuildRows();
    }

    void UpdateCounts()
    {
        var items = _mgr.Items;
        string N(int n) => n > 0 ? n.ToString() : "";
        foreach (var e in _nav)
        {
            e.Count = N(e.Key switch
            {
                "all" => items.Count,
                "active" => items.Count(i => i.IsActive || i.Status == DownloadStatus.Queued),
                "unfinished" => items.Count(i => i.Status != DownloadStatus.Completed),
                "finished" => items.Count(i => i.Status == DownloadStatus.Completed),
                "failed" => items.Count(i => i.Status == DownloadStatus.Error),
                _ => 0,
            });
        }
        foreach (var e in _cats) e.Count = N(items.Count(i => "cat:" + i.Category == e.Key));
    }

    // ───────────────────────────── Rows ─────────────────────────────

    bool Matches(DownloadItem i)
    {
        bool f = _filter switch
        {
            "all" => true,
            "active" => i.IsActive || i.Status == DownloadStatus.Queued,
            "unfinished" => i.Status != DownloadStatus.Completed,
            "finished" => i.Status == DownloadStatus.Completed,
            "failed" => i.Status == DownloadStatus.Error,
            _ when _filter.StartsWith("cat:") => i.Category == _filter[4..],
            _ => true,
        };
        if (!f) return false;
        if (_search.Length == 0) return true;
        return DownloadRow.DisplayName(i).Contains(_search, StringComparison.OrdinalIgnoreCase) ||
               i.Url.Contains(_search, StringComparison.OrdinalIgnoreCase);
    }

    IEnumerable<DownloadItem> Ordered() => _mgr.Items.OrderByDescending(i => i.Added);

    void RebuildRows()
    {
        var selected = Selected().Select(i => i.Id).ToHashSet();
        _rows.Clear();
        _rowById.Clear();
        foreach (var i in Ordered().Where(Matches))
        {
            var row = new DownloadRow(i);
            _rowById[i.Id] = row;
            _rows.Add(row);
        }
        foreach (var r in _rows.Where(r => selected.Contains(r.Item.Id))) DownloadList.SelectedItems.Add(r);
        UpdateEmptyState();
        UpdateDetails();
    }

    void InsertRow(DownloadItem item)
    {
        if (_rowById.ContainsKey(item.Id)) return;
        var row = new DownloadRow(item);
        _rowById[item.Id] = row;
        _rows.Insert(0, row);
        UpdateEmptyState();
    }

    void RemoveRow(DownloadItem item)
    {
        if (_rowById.Remove(item.Id, out var row)) _rows.Remove(row);
        UpdateEmptyState();
    }

    void UpdateEmptyState()
    {
        bool empty = _rows.Count == 0;
        if (empty)
        {
            bool nothingAtAll = _mgr.Items.Count == 0 && _search.Length == 0;
            EmptyTitle.Text = nothingAtAll ? "No downloads yet" : _search.Length > 0 ? "No matches" : "Nothing in this view";
            EmptyText.Text = nothingAtAll
                ? "Paste a link with Ctrl+V, drop one here, or send it from Firefox."
                : _search.Length > 0 ? $"No download matches \"{_search}\"." : "Pick another filter on the left.";
        }
        EmptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    List<DownloadItem> Selected() => DownloadList.SelectedItems.OfType<DownloadRow>().Select(r => r.Item).ToList();

    void DownloadSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateDetails();

    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        _search = SearchBox.Text.Trim();
        RebuildRows();
    }

    // ───────────────────────────── Tick ─────────────────────────────

    void OnTick()
    {
        _tick++;
        _mgr.Tick();

        if (_mgr.Items.Any(i => Matches(i) != _rowById.ContainsKey(i.Id))) RebuildRows();
        foreach (var r in _rows) r.Refresh();
        UpdateDetails();

        double speed = _mgr.Items.Where(i => i.IsActive).Sum(i => i.Speed);
        int active = _mgr.ActiveCount;
        int queued = _mgr.Items.Count(i => i.Status == DownloadStatus.Queued);

        if (_tick % 2 == 0)
        {
            _speedHistory.Enqueue(speed);
            while (_speedHistory.Count > 60) _speedHistory.Dequeue();
            DrawGraph();
            UpdateCounts();
        }

        TotalSpeed.Text = active > 0 ? (Util.FormatSpeed(speed) is { Length: > 0 } sp ? sp : "Starting") : "Idle";
        long total = _rows.Sum(r => Math.Max(0, r.Item.TotalBytes));
        ActiveSummary.Text = active + queued > 0
            ? $"{active} downloading, {queued} queued"
            : _rows.Count == 0 ? "" : $"{_rows.Count} item{(_rows.Count == 1 ? "" : "s")}, {Util.FormatSize(total)}";
        _tray?.SetTooltip(active > 0 ? $"WHDM: {active} downloading, {Util.FormatSpeed(speed)}" : "WarHead Download Manager");

        if (_tick % 6 == 0) _mgr.SaveIfDirty();
    }

    void DrawGraph()
    {
        double w = GraphHost.ActualWidth, h = GraphHost.ActualHeight;
        if (w <= 0 || h <= 0) return;
        var values = _speedHistory.ToArray();
        double max = Math.Max(values.DefaultIfEmpty(0).Max(), 64 * 1024);
        var line = new PointCollection();
        var fill = new PointCollection();
        int slots = 59;
        int offset = slots - (values.Length - 1);
        for (int k = 0; k < values.Length; k++)
        {
            double x = (offset + k) / (double)slots * w;
            double y = h - 1 - values[k] / max * (h - 4);
            line.Add(new Point(x, y));
        }
        if (line.Count > 0)
        {
            fill.Add(new Point(line[0].X, h));
            foreach (var pt in line) fill.Add(pt);
            fill.Add(new Point(line[^1].X, h));
        }
        GraphLine.Points = line;
        GraphFill.Points = fill;
    }

    // ───────────────────────────── Details ─────────────────────────────

    void UpdateDetails()
    {
        var sel = DownloadList.SelectedItems.OfType<DownloadRow>().ToList();
        if (sel.Count != 1)
        {
            WindowChrome.SetPanel(Details, false);
            return;
        }
        var i = sel[0].Item;
        WindowChrome.SetPanel(Details, true);
        DetailStatus.Text = i.Status switch
        {
            DownloadStatus.Error => "Failed: " + i.Error,
            DownloadStatus.Downloading when i.Kind == DownloadKind.Http => $"{i.ActiveConnections} of {i.MaxConnections} connections",
            DownloadStatus.Completed => "Done",
            _ => i.StatusDetail ?? i.Status.ToString(),
        };
        DetailUrl.Text = i.Url;
        DetailPath.Text = i.FullPath;
        DetailEngine.Text = i.Kind == DownloadKind.Media
            ? $"yt-dlp, {i.FormatLabel ?? i.MediaFormat}"
            : $"HTTP, up to {i.MaxConnections} connections, {(i.Resumable ? "resumable" : i.TotalBytes < 0 && i.Status != DownloadStatus.Completed ? "resume unknown" : "no resume")}";
        DetailSize.Text = i.TotalBytes > 0 ? $"{Util.FormatSize(i.DownloadedBytes)} of {Util.FormatSize(i.TotalBytes)}" : Util.FormatSize(i.DownloadedBytes);
        DetailAdded.Text = i.Added.ToString("g");
        DrawSegments(i);
    }

    void SegmentTrackSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DownloadList.SelectedItems.Count == 1 && DownloadList.SelectedItems[0] is DownloadRow r) DrawSegments(r.Item);
    }

    void DrawSegments(DownloadItem item)
    {
        double w = SegmentTrack.ActualWidth, h = SegmentTrack.ActualHeight;
        SegmentCanvas.Children.Clear();
        if (w <= 0) return;
        SegmentCanvas.Clip = new RectangleGeometry { Rect = new Rect(0, 0, w, h) };
        List<(long s, long e, long d, bool a)> segs;
        lock (item.Sync) segs = item.Segments.Select(s => (s.Start, s.End, s.Downloaded, s.Active)).ToList();
        var done = item.Status == DownloadStatus.Error ? Palette.Error : item.Status == DownloadStatus.Completed ? Palette.Done : Palette.Signal;

        if (item.TotalBytes > 0 && segs.Count > 0)
        {
            foreach (var (s, e, d, a) in segs)
            {
                double x = s / (double)item.TotalBytes * w;
                double width = Math.Min(d, e - s + 1) / (double)item.TotalBytes * w;
                if (width <= 0) continue;
                var rect = new Rectangle { Width = Math.Max(1, width), Height = h, Fill = a ? _segmentActive : done };
                Canvas.SetLeft(rect, x);
                SegmentCanvas.Children.Add(rect);
            }
        }
        else if (item.Progress > 0)
        {
            SegmentCanvas.Children.Add(new Rectangle { Width = item.Progress * w, Height = h, Fill = done });
        }
    }
}
