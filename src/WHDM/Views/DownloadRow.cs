using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using WHDM.Chrome;
using WHDM.Core;
using WHDM.Models;

namespace WHDM.Views;

/// <summary>One row of the download table. Refresh() is called by the UI timer.</summary>
public sealed class DownloadRow : INotifyPropertyChanged
{
    public DownloadItem Item { get; }
    public DownloadRow Self => this;
    public event PropertyChangedEventHandler? PropertyChanged;

    public DownloadRow(DownloadItem item)
    {
        Item = item;
        Refresh();
    }

    string _name = "", _tag = "", _size = "", _state = "", _speed = "", _eta = "", _action = "", _actionTip = "", _tip = "";
    double _progress;
    bool _indeterminate;
    Brush _bar = Palette.Signal, _stateInk = Palette.Idle, _tagFill = Palette.SignalSoft, _tagInk = Palette.Signal;

    public string Name { get => _name; private set => Set(ref _name, value); }
    public string FileTag { get => _tag; private set => Set(ref _tag, value); }
    public string SizeText { get => _size; private set => Set(ref _size, value); }
    public string StateText { get => _state; private set => Set(ref _state, value); }
    public string SpeedText { get => _speed; private set => Set(ref _speed, value); }
    public string EtaText { get => _eta; private set => Set(ref _eta, value); }
    public string ActionGlyph { get => _action; private set => Set(ref _action, value); }
    public string ActionTip { get => _actionTip; private set => Set(ref _actionTip, value); }
    public string Tooltip { get => _tip; private set => Set(ref _tip, value); }
    public double Progress { get => _progress; private set => Set(ref _progress, value); }
    public bool Indeterminate { get => _indeterminate; private set => Set(ref _indeterminate, value); }
    public Brush BarBrush { get => _bar; private set => Set(ref _bar, value); }
    public Brush StateInk { get => _stateInk; private set => Set(ref _stateInk, value); }
    public Brush TagFill { get => _tagFill; private set => Set(ref _tagFill, value); }
    public Brush TagInk { get => _tagInk; private set => Set(ref _tagInk, value); }

    public static string DisplayName(DownloadItem i) => !string.IsNullOrEmpty(i.FileName) ? i.FileName : i.Url;

    /// <summary>Short file-type tag shown in the first column: MP4, ZIP, PDF, LIST…</summary>
    public static string TagFor(DownloadItem i)
    {
        if (i.Playlist) return "LIST";
        var ext = Path.GetExtension(i.FileName).TrimStart('.');
        if (ext.Length == 0 && i.Kind == DownloadKind.Media) ext = i.MediaExtraArgs.Contains("-x") ? "AUD" : "VID";
        if (ext.Length == 0) ext = "FILE";
        return ext.Length > 4 ? ext[..4].ToUpperInvariant() : ext.ToUpperInvariant();
    }

    public void Refresh()
    {
        var i = Item;
        Name = DisplayName(i);
        FileTag = TagFor(i);
        var (fill, ink) = Palette.Category(i.Playlist ? "Playlist" : i.Category);
        TagFill = fill;
        TagInk = ink;

        Progress = i.Progress * 100;
        Indeterminate = i.IsActive && (i.TotalBytes <= 0 || i.Status is DownloadStatus.Connecting or DownloadStatus.Processing);
        SizeText = i.TotalBytes > 0 ? Util.FormatSize(i.TotalBytes) : i.DownloadedBytes > 0 ? Util.FormatSize(i.DownloadedBytes) : "";

        (StateText, StateInk, BarBrush) = i.Status switch
        {
            DownloadStatus.Completed => ("Done", Palette.Done, Palette.Done),
            DownloadStatus.Error => ("Failed", Palette.Error, Palette.Error),
            DownloadStatus.Paused => (i.TotalBytes > 0 ? $"{i.Progress * 100:0}%" : "Paused", Palette.Idle, Palette.Idle),
            DownloadStatus.Queued => ("Queued", Palette.Idle, Palette.Idle),
            DownloadStatus.Connecting => ("…", Palette.Signal, Palette.Signal),
            DownloadStatus.Processing => ("Merge", Palette.Signal, Palette.Signal),
            _ => (i.TotalBytes > 0 ? $"{i.Progress * 100:0}%" : "…", Palette.Signal, Palette.Signal),
        };

        SpeedText = i.IsActive && i.Speed > 0 ? Util.FormatSpeed(i.Speed) : "";
        EtaText = i.IsActive && i.Speed > 0 && i.TotalBytes > 0 ? Util.FormatEta((i.TotalBytes - i.DownloadedBytes) / i.Speed) : "";

        Tooltip = i.Status switch
        {
            DownloadStatus.Error => i.Error ?? "Failed",
            DownloadStatus.Paused => $"Paused at {Util.FormatSize(i.DownloadedBytes)}",
            _ when i.IsActive && i.Kind == DownloadKind.Http && i.ActiveConnections > 0 => $"{i.ActiveConnections} connections",
            _ when i.IsActive => i.StatusDetail ?? "Downloading",
            _ => i.Url,
        };

        // The row's main action. Show in folder has its own button next to it.
        (ActionGlyph, ActionTip) = i.Status switch
        {
            DownloadStatus.Completed => ("\uE8A7", "Open"),
            _ when i.IsActive || i.Status == DownloadStatus.Queued => ("\uE769", "Pause"),
            DownloadStatus.Error => ("\uE72C", "Retry"),
            _ => ("\uE768", "Resume"),
        };
    }

    void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>A sidebar entry (status filter or file type) with a live count.</summary>
public sealed class NavEntry : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Key { get; init; } = "";
    public string Label { get; init; } = "";
    /// <summary>Category swatch; collapsed for status filters.</summary>
    public Brush Swatch { get; init; } = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
    public Visibility SwatchVisibility { get; init; } = Visibility.Collapsed;

    string _count = "";
    public string Count
    {
        get => _count;
        set { if (_count != value) { _count = value; PropertyChanged?.Invoke(this, new(nameof(Count))); } }
    }
}
