using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using WHDM.Chrome;
using WHDM.Core;
using WinRT.Interop;

namespace WHDM.Views;

public sealed class BatchEntry
{
    public BridgeLink Link { get; init; } = new();
    public string Url => Link.Url;
    public string Name => Link.FileName ?? Util.FileNameFromUrl(Link.Url);
    public string Type => Link.Kind == "media" || Util.IsStreamManifest(Url) || Util.IsKnownMediaSite(Url) ? "Video" : Util.CategoryFor(Name);
    public string FileTag
    {
        get
        {
            if (Type == "Video" && !Path.HasExtension(Name)) return "VID";
            var ext = Path.GetExtension(Name).TrimStart('.').ToUpperInvariant();
            return ext.Length == 0 ? "FILE" : ext.Length > 4 ? ext[..4] : ext;
        }
    }
    public Brush Fill => Palette.Category(Type).Fill;
    public Brush Ink => Palette.Category(Type).Ink;
}

/// <summary>Pick several links at once: Firefox's "download all links", a drop, or pasted text.</summary>
public sealed partial class BatchWindow : Window
{
    public static readonly List<BatchWindow> Open = new();

    readonly DownloadManager _mgr;
    readonly string? _referer, _cookies, _userAgent;
    readonly HashSet<string> _unchecked = new();
    List<BatchEntry> _entries;
    bool _populating;

    public BatchWindow(DownloadManager mgr, List<BridgeLink> links, string? referer, string? cookies, string? userAgent, bool editable, Window? owner)
    {
        _mgr = mgr;
        _referer = referer;
        _cookies = cookies;
        _userAgent = userAgent;
        _entries = ToEntries(links);
        InitializeComponent();
        WindowChrome.Setup(this, Root, DragSurface, 560, 460);
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsMinimizable = false;
            p.IsAlwaysOnTop = owner == null;
        }
        WindowChrome.Place(this, 820, 640, owner, Open.Count);

        FolderBox.Text = mgr.Settings.DownloadFolder;
        CategoryBox.IsChecked = mgr.Settings.UseCategoryFolders;
        if (editable)
        {
            PasteBox.Visibility = Visibility.Visible;
            PasteBox.Text = string.Join(Environment.NewLine, _entries.Select(e => e.Url));
        }
        Closed += (_, _) => Open.Remove(this);
        Open.Add(this);
        Populate();
    }

    public void Show()
    {
        Activate();
        WindowChrome.BringToFront(this);
    }

    static List<BatchEntry> ToEntries(IEnumerable<BridgeLink> links) =>
        links.Where(l => Util.IsHttpUrl(l.Url)).GroupBy(l => l.Url).Select(g => new BatchEntry { Link = g.First() }).ToList();

    void Populate()
    {
        _populating = true;
        var terms = FilterBox.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var shown = _entries.Where(e => terms.Length == 0 ||
            terms.Any(t => e.Url.Contains(t, StringComparison.OrdinalIgnoreCase) || e.Name.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
        LinkList.ItemsSource = shown;
        // ItemsSource replaces the containers; restore checks once they exist.
        DispatcherQueue.TryEnqueue(() =>
        {
            _populating = true;
            foreach (var e in shown.Where(e => !_unchecked.Contains(e.Url))) LinkList.SelectedItems.Add(e);
            _populating = false;
            UpdateHeading();
        });
        _populating = false;
        UpdateHeading();
    }

    void UpdateHeading()
    {
        int total = (LinkList.ItemsSource as List<BatchEntry>)?.Count ?? 0;
        Heading.Text = $"Add several downloads: {LinkList.SelectedItems.Count} of {total} selected";
        StartButton.IsEnabled = LaterButton.IsEnabled = LinkList.SelectedItems.Count > 0;
    }

    void LinkSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_populating) return;
        foreach (var a in e.AddedItems.OfType<BatchEntry>()) _unchecked.Remove(a.Url);
        foreach (var r in e.RemovedItems.OfType<BatchEntry>()) _unchecked.Add(r.Url);
        UpdateHeading();
    }

    void SetChecks(Func<BatchEntry, bool> pick)
    {
        if (LinkList.ItemsSource is not List<BatchEntry> shown) return;
        foreach (var e in shown)
        {
            if (pick(e)) _unchecked.Remove(e.Url);
            else _unchecked.Add(e.Url);
        }
        Populate();
    }

    void AllClick(object sender, RoutedEventArgs e) => SetChecks(_ => true);
    void NoneClick(object sender, RoutedEventArgs e) => SetChecks(_ => false);
    void MediaClick(object sender, RoutedEventArgs e) => SetChecks(x => x.Type is "Video" or "Music");
    void FilterChanged(object sender, TextChangedEventArgs e) => Populate();
    void CancelClick(object sender, RoutedEventArgs e) => Close();
    void StartClick(object sender, RoutedEventArgs e) => Submit(true);
    void LaterClick(object sender, RoutedEventArgs e) => Submit(false);

    void PasteChanged(object sender, TextChangedEventArgs e)
    {
        _entries = ToEntries(PasteBox.Text.Split(['\r', '\n', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
            .Select(u => new BridgeLink { Url = u }));
        Populate();
    }

    async void BrowseClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowChrome.Handle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) FolderBox.Text = folder.Path;
    }

    void Submit(bool start)
    {
        var chosen = LinkList.SelectedItems.OfType<BatchEntry>().ToList();
        if (chosen.Count == 0) return;
        var baseDir = FolderBox.Text.Trim();
        bool categories = CategoryBox.IsChecked == true;
        foreach (var c in chosen)
        {
            var req = new AddRequest
            {
                Url = c.Url, FileName = c.Link.FileName, Referer = c.Link.Referer ?? _referer, Cookies = _cookies, UserAgent = _userAgent,
                Kind = c.Link.Kind ?? (Util.IsStreamManifest(c.Url) ? "media" : "auto"),
            };
            var item = AddDownloadWindow.CreateQuick(_mgr, req, categories ? null : baseDir);
            if (categories)
            {
                item.Folder = Path.Combine(baseDir, item.Category);
                if (!string.IsNullOrEmpty(item.FileName)) item.FileName = Util.UniqueFileName(item.Folder, item.FileName);
            }
            _mgr.Add(item, start);
        }
        Close();
    }
}
