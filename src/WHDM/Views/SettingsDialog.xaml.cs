using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Storage.Pickers;
using Windows.UI;
using WHDM.Chrome;
using WHDM.Core;
using WinRT.Interop;

namespace WHDM.Views;

public sealed partial class SettingsDialog : ContentDialog
{
    static readonly string[] CookieSources = ["(none – use cookies sent by the extension)", "firefox", "chrome", "edge", "brave", "opera", "vivaldi", "chromium"];

    /// <summary>The edited copy; the caller applies it when the dialog closes.</summary>
    public AppSettings Result { get; }

    public SettingsDialog(AppSettings current, bool glassAvailable)
    {
        Result = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(current))!;
        InitializeComponent();
        var s = Result;

        // Appearance (applies live)
        ThemeChoice.SelectedIndex = Math.Clamp(s.Theme, 0, 2);
        var accent = Palette.Hex(s.Accent);
        Picker.Color = accent;
        ShowAccent(accent);
        GlassSlider.IsEnabled = glassAvailable;
        GlassSlider.Value = s.Glass;
        GlassValue.Text = $"{s.Glass}%";
        foreach (var (name, color) in Palette.Swatches)
        {
            var b = new Button
            {
                Width = 32, Height = 32, MinWidth = 32, MinHeight = 32, Padding = new Thickness(0),
                CornerRadius = new CornerRadius(16), Background = new SolidColorBrush(color),
            };
            AutomationProperties.SetName(b, name);
            ToolTipService.SetToolTip(b, name);
            b.Click += (_, _) => Picker.Color = color;
            Swatches.Children.Add(b);
        }
        ThemeChoice.SelectionChanged += (_, _) => { s.Theme = ThemeChoice.SelectedIndex; ApplyLook(); RequestedTheme = Palette.Theme; };
        Picker.ColorChanged += (_, e) => { s.Accent = Palette.ToHex(e.NewColor); ShowAccent(e.NewColor); ApplyLook(); };
        GlassSlider.ValueChanged += (_, e) => { s.Glass = (int)e.NewValue; GlassValue.Text = $"{s.Glass}%"; ApplyLook(); };

        // Downloads
        FolderBox.Text = s.DownloadFolder;
        CategoriesSwitch.IsOn = s.UseCategoryFolders;
        ConnectionsBox.Value = s.MaxConnections;
        ConcurrentBox.Value = s.MaxConcurrentDownloads;
        LimitBox.Value = s.SpeedLimitKBps;
        RetriesBox.Value = s.RetryCount;
        ResumeSwitch.IsOn = s.ResumeOnStartup;
        NotifySwitch.IsOn = s.NotifyOnComplete;
        AgentBox.Text = s.UserAgent;

        // Video & audio
        foreach (var p in MediaDownloader.Presets) QualityChoice.Items.Add(p.Label);
        QualityChoice.SelectedItem = s.DefaultMediaQuality;
        if (QualityChoice.SelectedIndex < 0) QualityChoice.SelectedIndex = 0;
        Mp4Switch.IsOn = s.PreferMp4;
        AutoToolsSwitch.IsOn = s.AutoManageTools;
        foreach (var c in CookieSources) CookiesChoice.Items.Add(c);
        CookiesChoice.SelectedItem = string.IsNullOrEmpty(s.CookiesFromBrowser) ? CookieSources[0] : s.CookiesFromBrowser;
        if (CookiesChoice.SelectedIndex < 0) CookiesChoice.SelectedIndex = 0;
        YtDlpBox.Text = s.YtDlpPath;
        FfmpegBox.Text = s.FfmpegPath;
        ToolsNote.Text = $"Leave empty to find them next to WHDM, in {Store.ToolsDir}, or on PATH. Tools installed by WHDM go to that folder.";

        // Integration
        PortBox.Value = s.BridgePort;
        AskSwitch.IsOn = s.ShowDialogForBrowserDownloads;
        ClipboardSwitch.IsOn = s.MonitorClipboard;
        TraySwitch.IsOn = s.MinimizeToTray;

        Closing += (_, _) => Collect();
    }

    void ShowAccent(Color c)
    {
        CurrentSwatch.Color = c;
        HexValue.Text = Palette.ToHex(c);
    }

    void ApplyLook() => Palette.Apply(Palette.Hex(Result.Accent), (ElementTheme)Result.Theme, Result.Glass);

    void SectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (IntegrationPage == null) return;
        var item = sender.SelectedItem;
        AppearancePage.Visibility = item == AppearanceTab ? Visibility.Visible : Visibility.Collapsed;
        DownloadsPage.Visibility = item == DownloadsTab ? Visibility.Visible : Visibility.Collapsed;
        MediaPage.Visibility = item == MediaTab ? Visibility.Visible : Visibility.Collapsed;
        IntegrationPage.Visibility = item == IntegrationTab ? Visibility.Visible : Visibility.Collapsed;
    }

    static int Num(NumberBox box, int fallback, int min, int max) =>
        double.IsFinite(box.Value) ? Math.Clamp((int)Math.Round(box.Value), min, max) : fallback;

    void Collect()
    {
        var s = Result;
        if (!string.IsNullOrWhiteSpace(FolderBox.Text)) s.DownloadFolder = FolderBox.Text.Trim();
        s.UseCategoryFolders = CategoriesSwitch.IsOn;
        s.MaxConnections = Num(ConnectionsBox, s.MaxConnections, 1, 32);
        s.MaxConcurrentDownloads = Num(ConcurrentBox, s.MaxConcurrentDownloads, 1, 20);
        s.SpeedLimitKBps = Num(LimitBox, s.SpeedLimitKBps, 0, 10_000_000);
        s.RetryCount = Num(RetriesBox, s.RetryCount, 0, 100);
        s.ResumeOnStartup = ResumeSwitch.IsOn;
        s.NotifyOnComplete = NotifySwitch.IsOn;
        s.UserAgent = string.IsNullOrWhiteSpace(AgentBox.Text) ? AppSettings.DefaultUserAgent : AgentBox.Text.Trim();
        s.DefaultMediaQuality = QualityChoice.SelectedItem as string ?? MediaDownloader.Presets[0].Label;
        s.PreferMp4 = Mp4Switch.IsOn;
        s.AutoManageTools = AutoToolsSwitch.IsOn;
        s.CookiesFromBrowser = CookiesChoice.SelectedIndex <= 0 ? "" : (string)CookiesChoice.SelectedItem;
        s.YtDlpPath = YtDlpBox.Text.Trim();
        s.FfmpegPath = FfmpegBox.Text.Trim();
        s.BridgePort = Num(PortBox, s.BridgePort, 1024, 65535);
        s.ShowDialogForBrowserDownloads = AskSwitch.IsOn;
        s.MonitorClipboard = ClipboardSwitch.IsOn;
        s.MinimizeToTray = TraySwitch.IsOn;
    }

    nint OwnerHandle => XamlRoot?.ContentIslandEnvironment?.AppWindowId is { } id
        ? Microsoft.UI.Win32Interop.GetWindowFromWindowId(id) : 0;

    async void BrowseFolder(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker { SuggestedStartLocation = PickerLocationId.Downloads };
        picker.FileTypeFilter.Add("*");
        InitializeWithWindow.Initialize(picker, OwnerHandle);
        var folder = await picker.PickSingleFolderAsync();
        if (folder != null) FolderBox.Text = folder.Path;
    }

    async void BrowseExe(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".exe");
        InitializeWithWindow.Initialize(picker, OwnerHandle);
        var file = await picker.PickSingleFileAsync();
        if (file == null) return;
        if ((string)((FrameworkElement)sender).Tag == "yt") YtDlpBox.Text = file.Path;
        else FfmpegBox.Text = file.Path;
    }
}
