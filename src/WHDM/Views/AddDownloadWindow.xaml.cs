using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Storage.Pickers;
using Windows.System;
using WHDM.Chrome;
using WHDM.Core;
using WHDM.Models;
using WinRT.Interop;

namespace WHDM.Views;

public sealed class AddRequest
{
    public string Url { get; set; } = "";
    public string? Referer { get; set; }
    public string? Cookies { get; set; }
    public string? UserAgent { get; set; }
    public string? FileName { get; set; }
    /// <summary>auto | file | media</summary>
    public string Kind { get; set; } = "auto";
    public string? MediaHint { get; set; }
    public string? Title { get; set; }
    /// <summary>Preselect audio extraction in this format ("mp3"), e.g. from the browser's "Download audio".</summary>
    public string? AudioFormat { get; set; }
}

/// <summary>
/// "Add download": analyzes the link. Direct files go to the multi-connection downloader; video/audio
/// pages and HLS/DASH streams go through yt-dlp, as video (quality, container) or audio (MP3, M4A, …)
/// with optional subtitles, cover art, metadata, SponsorBlock, clipping and playlist ranges.
/// </summary>
public sealed partial class AddDownloadWindow : Window
{
    public static readonly List<AddDownloadWindow> Open = new();
    const double WindowWidth = 600;

    readonly DownloadManager _mgr;
    readonly AddRequest _req;
    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(650) };
    CancellationTokenSource? _probeCts;
    DownloadKind _kind = DownloadKind.Http;
    ProbeResult? _httpProbe;
    MediaInfo? _mediaInfo;
    MediaInfo? _playlistInfo;
    string _effectiveUrl = "";
    bool _folderEdited, _nameEdited, _analyzing, _submitted, _filling;

    public string InitialUrl => _req.Url;

    public AddDownloadWindow(DownloadManager mgr, AddRequest req, Window? owner)
    {
        _mgr = mgr;
        _req = req;
        InitializeComponent();
        WindowChrome.Setup(this, Root, DragSurface, 520, 300);
        Busy.Foreground = Palette.Signal;
        if (AppWindow.Presenter is OverlappedPresenter p)
        {
            p.IsMaximizable = false;
            p.IsMinimizable = false;
            p.IsResizable = false;
            p.IsAlwaysOnTop = owner == null; // from the browser or tray: stay above the browser, like IDM
        }
        WindowChrome.Place(this, WindowWidth, 330, owner, Open.Count);
        WindowChrome.OnMoveEnded(this, FitHeight);

        foreach (var q in MediaChoice.VideoQualities) QualityBox.Items.Add(q);
        foreach (var c in MediaChoice.Containers) ContainerBox.Items.Add(c);
        foreach (var f in MediaChoice.AudioFormats) AudioFormatBox.Items.Add(f);
        foreach (var q in MediaChoice.AudioQualities) AudioQualityBox.Items.Add(q);
        var def = MediaChoice.FromDefault(mgr.Settings.DefaultMediaQuality);
        if (req.AudioFormat != null)
        {
            def.Audio = true;
            def.AudioFormat = MediaChoice.AudioFormats.FirstOrDefault(f => f.Equals(req.AudioFormat, StringComparison.OrdinalIgnoreCase)) ?? "MP3";
        }
        _filling = true;
        QualityBox.SelectedItem = def.Quality;
        ContainerBox.SelectedItem = mgr.Settings.PreferMp4 ? "MP4" : "Original";
        AudioFormatBox.SelectedItem = def.AudioFormat;
        AudioQualityBox.SelectedItem = "Best";
        SetMode(def.Audio);
        _filling = false;

        UrlBox.Text = req.Url;
        ConnSlider.Value = Math.Clamp(mgr.Settings.MaxConnections, 1, 32);
        ConnValue.Text = ((int)ConnSlider.Value).ToString();
        SetFolder(mgr.Settings.DownloadFolder);
        if (!string.IsNullOrWhiteSpace(req.FileName)) SetName(Util.SanitizeFileName(req.FileName));

        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = AnalyzeAsync(); };
        Root.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape) { Close(); e.Handled = true; }
            else if (e.Key == VirtualKey.Enter && FocusManager.GetFocusedElement(Root.XamlRoot) is not ComboBox && StartButton.IsEnabled)
            {
                Submit(true);
                e.Handled = true;
            }
        };
        Closed += (_, _) => { _probeCts?.Cancel(); Open.Remove(this); };
        Open.Add(this);
    }

    public void Show()
    {
        Activate();
        WindowChrome.BringToFront(this);
        FitHeight();
        if (Root.IsLoaded) UrlBox.Focus(FocusState.Programmatic);
        else Root.Loaded += (_, _) => UrlBox.Focus(FocusState.Programmatic);
        if (Util.IsHttpUrl(UrlBox.Text)) _ = AnalyzeAsync();
        else
        {
            SetInfo("Paste a link", "A file, a video or music page, or a stream", "URL", "Other");
            SetButtons(false);
        }
    }

    /// <summary>Resizes the window to its content, so it never shows empty space.</summary>
    void FitHeight()
    {
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            // Measure fresh: rows above and below the form are fixed, the form decides the height.
            Root.UpdateLayout();
            Form.InvalidateMeasure();
            Form.Measure(new Size(WindowWidth, double.PositiveInfinity));
            Footer.Measure(new Size(WindowWidth, double.PositiveInfinity));
            double height = 36 + Form.DesiredSize.Height + Footer.DesiredSize.Height;
            double scale = WindowChrome.Scale(this);
            int frame = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height);
            // Never taller than the screen: the form scrolls and the buttons stay in view.
            int screen = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea.Height;
            var size = new SizeInt32((int)(WindowWidth * scale), Math.Min((int)Math.Ceiling(height * scale) + frame, screen));
            if (AppWindow.Size.Height != size.Height) AppWindow.Resize(size);
        });
    }

    // ───────────────────────────── UI helpers ─────────────────────────────

    void SetInfo(string title, string text, string tag, string category, bool error = false)
    {
        InfoTitle.Text = title;
        InfoText.Text = text;
        InfoText.Foreground = error ? Palette.Error : (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["MutedInk"];
        var (fill, ink) = Palette.Category(category);
        TagBox.Background = error ? new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(40, 228, 106, 78)) : fill;
        TagText.Foreground = error ? Palette.Error : ink;
        TagText.Text = tag;
    }

    void SetBusy(bool busy, string? title = null, string? text = null)
    {
        Busy.IsActive = busy;
        TagBox.Opacity = busy ? 0 : 1;
        if (title != null) { InfoTitle.Text = title; InfoText.Text = text ?? ""; InfoText.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["MutedInk"]; }
    }

    void ShowError(string? message)
    {
        ErrorText.Text = message ?? "";
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
        ToolTipService.SetToolTip(ErrorText, message);
    }

    void SetButtons(bool enabled) => StartButton.IsEnabled = LaterButton.IsEnabled = enabled;

    // TextChanged fires after the setter returns, so "was this the user?" is decided by comparing
    // against the last value the window itself put in the box, not by a flag around the assignment.
    string _setName = "", _setFolder = "";

    void SetName(string name)
    {
        _setName = name;
        NameBox.Text = name;
    }

    void SetFolder(string folder)
    {
        _setFolder = folder;
        FolderBox.Text = folder;
    }

    bool _settingMode;

    void SetMode(bool audio)
    {
        _settingMode = true;
        VideoToggle.IsChecked = !audio;
        AudioToggle.IsChecked = audio;
        _settingMode = false;
        QualityBox.Visibility = ContainerBox.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        AudioFormatBox.Visibility = AudioQualityBox.Visibility = audio ? Visibility.Visible : Visibility.Collapsed;
        SubsBox.IsEnabled = !audio;
    }

    void SetMediaUi(bool media)
    {
        var v = media ? Visibility.Visible : Visibility.Collapsed;
        MediaArea.Visibility = ModeRow.Visibility = MoreArea.Visibility = v;
        if (!media) OptionsPanel.Visibility = Visibility.Collapsed;
        FitHeight();
    }

    void UrlChanged(object sender, TextChangedEventArgs e) { _debounce.Stop(); _debounce.Start(); }
    void NameChanged(object sender, TextChangedEventArgs e) { if (NameBox.Text != _setName) _nameEdited = true; }
    void FolderChanged(object sender, TextChangedEventArgs e) { if (FolderBox.Text != _setFolder) _folderEdited = true; }
    void ConnChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (ConnValue != null) ConnValue.Text = ((int)e.NewValue).ToString();
    }
    void CancelClick(object sender, RoutedEventArgs e) => Close();
    void StartClick(object sender, RoutedEventArgs e) => Submit(true);
    void LaterClick(object sender, RoutedEventArgs e) => Submit(false);

    void ModeChecked(object sender, RoutedEventArgs e)
    {
        if (_settingMode || AudioFormatBox == null) return;
        SetMode(ReferenceEquals(sender, AudioToggle));
        if (_kind != DownloadKind.Media) return;
        ApplyMediaName();
        UpdateMediaInfo();
    }

    /// <summary>A segmented control: the active side cannot be switched off directly.</summary>
    void ModeUnchecked(object sender, RoutedEventArgs e)
    {
        if (_settingMode) return;
        if (VideoToggle.IsChecked != true && AudioToggle.IsChecked != true) ((Microsoft.UI.Xaml.Controls.Primitives.ToggleButton)sender).IsChecked = true;
    }

    void ChoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_filling) return;
        if (QualityBox.SelectedItem is ComboBoxItem) { QualityBox.SelectedIndex = 0; return; }
        if (_kind != DownloadKind.Media) return;
        ApplyMediaName();
        UpdateMediaInfo();
    }

    void MoreClick(object sender, RoutedEventArgs e)
    {
        bool open = OptionsPanel.Visibility != Visibility.Visible;
        OptionsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        MoreText.Text = open ? "Fewer options" : "More options";
        MoreGlyph.Glyph = open ? "" : "";
        FitHeight();
    }

    async void PasteClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var content = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (content.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Text))
                UrlBox.Text = (await content.GetTextAsync()).Trim();
        }
        catch { /* clipboard busy */ }
    }

    async void BrowseClick(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, WindowChrome.Handle(this));
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) { SetFolder(folder.Path); _folderEdited = true; }
    }

    DownloadItem ContextItem(string url) => new() { Url = url, Referer = _req.Referer, Cookies = _req.Cookies, UserAgent = _req.UserAgent };

    // ───────────────────────────── Analysis ─────────────────────────────

    async Task AnalyzeAsync()
    {
        _probeCts?.Cancel();
        var cts = _probeCts = new CancellationTokenSource();
        var ct = cts.Token;
        var url = UrlBox.Text.Trim();
        _httpProbe = null;
        _mediaInfo = null;
        _playlistInfo = null;
        _effectiveUrl = url;
        ShowError(null);
        if (!Util.IsHttpUrl(url))
        {
            SetInfo("Paste a link", "That is not an http(s) address yet", "URL", "Other");
            SetMediaUi(false);
            SetButtons(false);
            return;
        }

        _analyzing = true;
        SetButtons(false);
        SetBusy(true, "Checking the link", url);

        try
        {
            bool tryMedia = _req.Kind == "media" || _req.AudioFormat != null || Util.IsKnownMediaSite(url) || Util.IsStreamManifest(url);
            string? httpError = null;

            if (!tryMedia)
            {
                try
                {
                    _httpProbe = await HttpDownloader.ProbeAsync(ContextItem(url), _mgr.Settings.UserAgent, ct);
                    var ctype = _httpProbe.ContentType ?? "";
                    if (ctype.Contains("mpegurl") || ctype.Contains("dash+xml")) tryMedia = true;
                    else if ((ctype.Contains("html") || ctype.Contains("xml")) && _req.Kind != "file") tryMedia = true;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    httpError = ex.Message;
                    tryMedia = _req.Kind != "file";
                }
            }

            if (tryMedia)
            {
                SetBusy(true, "Looking for video and audio", "yt-dlp is reading the page");
                try
                {
                    _mediaInfo = await _mgr.Media.ProbeAsync(ContextItem(url), false, ct);
                    ShowMedia(url);
                    return;
                }
                catch (FileNotFoundException) when (!ct.IsCancellationRequested)
                {
                    SetBusy(false);
                    if (await OfferInstallYtDlp(ct)) { _ = AnalyzeAsync(); return; }
                    if (_httpProbe != null) { ShowFile(url, "yt-dlp is not installed, so the page is saved as a file"); return; }
                    SetInfo("yt-dlp is not installed", "Install it from the status bar of the main window", "!", "Other", error: true);
                    return;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    // Page not supported: fall back to the media the browser saw playing. yt-dlp reads
                    // streams and plain audio/video files alike, so audio can still become an MP3;
                    // only if that fails is the file saved as it is.
                    if (Util.IsHttpUrl(_req.MediaHint) && _req.MediaHint != url)
                    {
                        var hint = _req.MediaHint!;
                        try
                        {
                            SetBusy(true, "Trying the media the page played", hint);
                            _mediaInfo = await _mgr.Media.ProbeAsync(ContextItem(hint), false, ct);
                            ShowMedia(hint);
                            return;
                        }
                        catch when (!ct.IsCancellationRequested) { /* not readable by yt-dlp */ }
                        try
                        {
                            _httpProbe = await HttpDownloader.ProbeAsync(ContextItem(hint), _mgr.Settings.UserAgent, ct);
                            ShowFile(hint, "Downloading the media the page played");
                            return;
                        }
                        catch when (!ct.IsCancellationRequested) { /* fall through */ }
                    }
                    if (_httpProbe != null) { ShowFile(url, "No video on this page, saving it as a file"); return; }
                    FailOpen(url, httpError ?? ex.Message);
                    return;
                }
            }

            if (_httpProbe != null) ShowFile(url, null);
            else FailOpen(url, httpError ?? "The server did not answer.");
        }
        catch (OperationCanceledException) { /* replaced by a newer analysis */ }
        finally
        {
            if (_probeCts == cts)
            {
                _analyzing = false;
                SetBusy(false);
            }
        }
    }

    void FailOpen(string url, string error)
    {
        SetBusy(false);
        SetInfo("Could not read this link", error, "!", "Other", error: true);
        _kind = DownloadKind.Http;
        if (!_nameEdited) SetName(Util.FileNameFromUrl(url));
        SetMediaUi(false);
        SetButtons(true); // let the user try anyway
    }

    void ShowFile(string url, string? note)
    {
        var p = _httpProbe!;
        SetBusy(false);
        _kind = DownloadKind.Http;
        _effectiveUrl = url;
        if (!_nameEdited || string.IsNullOrWhiteSpace(NameBox.Text)) SetName(p.FileName ?? Util.FileNameFromUrl(url));
        var cat = Util.CategoryFor(NameBox.Text);
        var size = p.Length > 0 ? Util.FormatSize(p.Length) : "Unknown size";
        var resume = p.Resumable ? "resumable, multi-connection" : "single connection, no resume";
        SetInfo(NameBox.Text, note ?? $"{size}, {resume}", TagOf(NameBox.Text), cat);
        SetMediaUi(false);
        ConnectionsRow.Opacity = p.Resumable ? 1 : 0.4;
        ConnSlider.IsEnabled = p.Resumable;
        UpdateFolder(cat);
        SetButtons(true);
    }

    static string TagOf(string name)
    {
        var ext = Path.GetExtension(name).TrimStart('.').ToUpperInvariant();
        return ext.Length == 0 ? "FILE" : ext.Length > 4 ? ext[..4] : ext;
    }

    void ShowMedia(string url)
    {
        var info = _mediaInfo!;
        SetBusy(false);
        _kind = DownloadKind.Media;
        _effectiveUrl = url;
        ConnectionsRow.Opacity = 1;
        ConnSlider.IsEnabled = true;

        _filling = true;
        var keep = QualityBox.SelectedItem as string ?? "Best";
        QualityBox.Items.Clear();
        foreach (var q in MediaChoice.VideoQualities) QualityBox.Items.Add(q);
        if (info.Formats.Count > 0)
        {
            QualityBox.Items.Add(new ComboBoxItem { Content = "Exact format", IsEnabled = false, FontSize = 12 });
            foreach (var f in info.Formats.Where(f => !f.ExtraArgs.Contains("-x"))) QualityBox.Items.Add(f);
        }
        QualityBox.SelectedItem = keep;
        _filling = false;

        // Music: a source with only audio formats (SoundCloud, Bandcamp, an <audio> player, an .mp3)
        // opens in Audio mode, in the default audio format, or MP3.
        if (_req.AudioFormat == null && !info.IsPlaylist && info.Formats.Count > 0 && info.Formats.All(f => f.ExtraArgs.Contains("-x")))
        {
            var preferred = MediaChoice.FromDefault(_mgr.Settings.DefaultMediaQuality);
            _filling = true;
            AudioFormatBox.SelectedItem = preferred.Audio ? preferred.AudioFormat : "MP3";
            SetMode(true);
            _filling = false;
        }

        bool playlist = info.IsPlaylist || LooksLikePlaylist(url);
        if (info.IsPlaylist) { _playlistInfo = info; PlaylistBox.IsChecked = true; }
        ItemsLabel.Visibility = ItemsPanel.Visibility = playlist ? Visibility.Visible : Visibility.Collapsed;
        SetMediaUi(true);
        UpdateMediaInfo();
        ApplyMediaName();
        SetButtons(true);
    }

    static bool LooksLikePlaylist(string url) =>
        url.Contains("list=", StringComparison.OrdinalIgnoreCase) || url.Contains("/playlist", StringComparison.OrdinalIgnoreCase) ||
        url.Contains("/sets/", StringComparison.OrdinalIgnoreCase);

    bool AudioMode => AudioToggle.IsChecked == true;
    bool PlaylistChosen => ItemsPanel.Visibility == Visibility.Visible && PlaylistBox.IsChecked == true;

    MediaChoice CurrentChoice() => new()
    {
        Audio = AudioMode,
        Quality = QualityBox.SelectedItem as string ?? "Best",
        Exact = QualityBox.SelectedItem as MediaFormatOption,
        Container = ContainerBox.SelectedItem as string ?? "MP4",
        AudioFormat = AudioFormatBox.SelectedItem as string ?? "MP3",
        AudioQuality = AudioQualityBox.SelectedItem as string ?? "Best",
        EmbedThumbnail = CoverBox.IsChecked == true,
        Metadata = MetaBox.IsChecked == true,
        Chapters = MetaBox.IsChecked == true,
        SponsorBlock = SponsorBox.IsChecked == true,
        SaveThumbnail = ThumbBox.IsChecked == true,
        Subtitles = SubsBox.IsChecked == true,
        SubtitleFiles = SubFilesBox.IsChecked == true,
        SubtitleLanguages = LangBox.Text,
        SectionStart = StartBox.Text,
        SectionEnd = EndBox.Text,
        PlaylistItems = PlaylistChosen ? ItemsBox.Text : "",
    };

    void UpdateMediaInfo()
    {
        var info = PlaylistChosen && _playlistInfo != null ? _playlistInfo : _mediaInfo;
        if (info == null) return;
        var choice = CurrentChoice();
        if (info.IsPlaylist)
        {
            SetInfo(info.Title, $"{info.Extractor} playlist, {info.EntryCount} items", "LIST", "Playlist");
            return;
        }
        var parts = new List<string> { info.Extractor };
        if (info.Duration is > 0) parts.Add(TimeSpan.FromSeconds(info.Duration.Value).ToString(info.Duration >= 3600 ? @"h\:mm\:ss" : @"m\:ss"));
        if (!string.IsNullOrEmpty(info.Uploader)) parts.Add(info.Uploader);
        if (choice.Exact?.Size is > 0) parts.Add("about " + Util.FormatSize(choice.Exact.Size.Value));
        SetInfo(info.Title, string.Join(", ", parts), choice.Extension.ToUpperInvariant(), choice.Audio ? "Music" : "Video");
    }

    async void PlaylistClick(object sender, RoutedEventArgs e)
    {
        if (_kind != DownloadKind.Media) return;
        if (_mediaInfo?.IsPlaylist == true && PlaylistBox.IsChecked != true)
        {
            PlaylistBox.IsChecked = true; // a playlist address cannot be saved as one video
            return;
        }
        if (PlaylistBox.IsChecked == true && _playlistInfo == null)
        {
            var ct = (_probeCts ??= new CancellationTokenSource()).Token;
            SetButtons(false);
            SetBusy(true, "Reading the playlist", _effectiveUrl);
            try
            {
                _playlistInfo = await _mgr.Media.ProbeAsync(ContextItem(_effectiveUrl), true, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex)
            {
                PlaylistBox.IsChecked = false;
                SetBusy(false);
                ShowError("Could not read the playlist: " + ex.Message);
                SetButtons(true);
                return;
            }
            SetBusy(false);
            SetButtons(true);
        }
        UpdateMediaInfo();
        ApplyMediaName();
    }

    void ApplyMediaName()
    {
        var choice = CurrentChoice();
        if (PlaylistChosen && _playlistInfo != null)
        {
            if (!_nameEdited) SetName(Util.SanitizeFileName(_playlistInfo.Title));
            UpdateFolder(choice.Audio ? "Music" : "Video");
            return;
        }
        var title = _mediaInfo?.Title ?? _req.Title ?? "video";
        SetName((_nameEdited ? Path.GetFileNameWithoutExtension(NameBox.Text) : Util.SanitizeFileName(title)) + "." + choice.Extension);
        UpdateFolder(choice.Audio ? "Music" : "Video");
    }

    void UpdateFolder(string category)
    {
        if (_folderEdited) return;
        var baseDir = _mgr.Settings.DownloadFolder;
        SetFolder(_mgr.Settings.UseCategoryFolders ? Path.Combine(baseDir, category) : baseDir);
    }

    async Task<bool> OfferInstallYtDlp(CancellationToken ct)
    {
        var r = await WindowChrome.Message(Root.XamlRoot, "Install yt-dlp?",
            "Video and music sites need yt-dlp (free and open source). WHDM can download it now, together with ffmpeg for merging HD video and making MP3s.",
            "Not now", "Install");
        if (r != ContentDialogResult.Primary) return false;
        try
        {
            var progress = new Progress<string>(s => SetBusy(true, "Installing tools", s));
            await Tools.InstallYtDlpAsync(progress, ct);
            if (Tools.FindFfmpeg(_mgr.Settings) == null) await Tools.InstallFfmpegAsync(progress, ct);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            SetBusy(false);
            ShowError("Install failed: " + ex.Message);
            return false;
        }
    }

    // ───────────────────────────── Submit ─────────────────────────────

    async void Submit(bool start)
    {
        if (_analyzing || _submitted) return;
        var url = _effectiveUrl.Length > 0 ? _effectiveUrl : UrlBox.Text.Trim();
        if (!Util.IsHttpUrl(url)) return;
        var folder = FolderBox.Text.Trim();
        var name = Util.SanitizeFileName(NameBox.Text.Trim());
        try { Directory.CreateDirectory(folder); }
        catch (Exception ex) { ShowError("That folder cannot be used: " + ex.Message); return; }

        var item = new DownloadItem
        {
            Url = url, Referer = _req.Referer, Cookies = _req.Cookies, UserAgent = _req.UserAgent,
            Kind = _kind, Folder = folder, MaxConnections = (int)ConnSlider.Value,
        };

        if (_kind == DownloadKind.Media)
        {
            var choice = CurrentChoice();
            if (choice.Validate() is { } problem) { ShowError(problem); return; }
            if ((choice.NeedsFfmpeg || Util.IsStreamManifest(url)) && Tools.FindFfmpeg(_mgr.Settings) == null)
            {
                var r = await WindowChrome.Message(Root.XamlRoot, "Install ffmpeg?",
                    "ffmpeg merges HD video with its audio, converts to MP3 and embeds covers and subtitles. Without it you may get a lower quality single file.",
                    "Continue without", "Install (about 80 MB)");
                if (r == ContentDialogResult.Primary)
                {
                    SetButtons(false);
                    try { await Tools.InstallFfmpegAsync(new Progress<string>(s => SetBusy(true, "Installing ffmpeg", s)), CancellationToken.None); }
                    catch (Exception ex) { ShowError("ffmpeg install failed: " + ex.Message); }
                    SetBusy(false);
                    SetButtons(true);
                }
            }
            item.MediaFormat = choice.Format;
            item.MediaExtraArgs = choice.BuildArgs();
            item.FormatLabel = choice.Label;
            item.Playlist = PlaylistChosen;
            item.FileName = item.Playlist ? name : Util.UniqueFileName(folder, name);
            item.Category = choice.Audio ? "Music" : "Video";
            if (!item.Playlist && !choice.Audio) item.TotalBytes = choice.Exact?.Size ?? -1;
        }
        else
        {
            item.FileName = Util.UniqueFileName(folder, name);
            item.Category = Util.CategoryFor(item.FileName);
            if (_httpProbe != null) item.TotalBytes = _httpProbe.Length;
        }

        _submitted = true;
        _mgr.Add(item, start);
        Close();
    }

    /// <summary>Builds a download without showing the window (browser integration with "don't ask", batches).</summary>
    public static DownloadItem CreateQuick(DownloadManager mgr, AddRequest req, string? folderOverride = null)
    {
        var s = mgr.Settings;
        bool media = req.Kind == "media" || req.AudioFormat != null ||
                     (req.Kind != "file" && (Util.IsKnownMediaSite(req.Url) || Util.IsStreamManifest(req.Url)));
        var item = new DownloadItem
        {
            Url = req.Url, Referer = req.Referer, Cookies = req.Cookies, UserAgent = req.UserAgent,
            MaxConnections = s.MaxConnections, Kind = media ? DownloadKind.Media : DownloadKind.Http,
        };
        if (media)
        {
            var choice = MediaChoice.FromDefault(s.DefaultMediaQuality);
            if (req.AudioFormat != null)
            {
                choice.Audio = true;
                choice.AudioFormat = MediaChoice.AudioFormats.FirstOrDefault(f => f.Equals(req.AudioFormat, StringComparison.OrdinalIgnoreCase)) ?? "MP3";
            }
            if (!s.PreferMp4) choice.Container = "Original";
            item.MediaFormat = choice.Format;
            item.MediaExtraArgs = choice.BuildArgs();
            item.FormatLabel = choice.Label;
            item.Category = choice.Audio ? "Music" : "Video";
            item.Folder = folderOverride ?? (s.UseCategoryFolders ? Path.Combine(s.DownloadFolder, item.Category) : s.DownloadFolder);
            item.FileName = string.IsNullOrWhiteSpace(req.Title) ? "" : Util.UniqueFileName(item.Folder, Util.SanitizeFileName(req.Title) + "." + choice.Extension);
        }
        else
        {
            var name = Util.SanitizeFileName(string.IsNullOrWhiteSpace(req.FileName) ? Util.FileNameFromUrl(req.Url) : req.FileName);
            item.Category = Util.CategoryFor(name);
            item.Folder = folderOverride ?? (s.UseCategoryFolders ? Path.Combine(s.DownloadFolder, item.Category) : s.DownloadFolder);
            item.FileName = Util.UniqueFileName(item.Folder, name);
        }
        return item;
    }
}
