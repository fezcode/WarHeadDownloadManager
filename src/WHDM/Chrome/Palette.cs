using System.Globalization;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace WHDM.Chrome;

/// <summary>
/// WHDM's look: olive-drab surfaces (fixed, in App.xaml) and one signal color, the user's accent.
/// Changing the accent recolors the shared brushes in place, so every open window follows.
/// </summary>
internal static class Palette
{
    public static readonly (string Name, Color Color)[] Swatches =
    [
        ("Signal", Hex("#F2C230")), ("Flare", Hex("#F08A3C")), ("Tracer", Hex("#E5554A")),
        ("Radar", Hex("#69C98E")), ("Sonar", Hex("#4DB6E0")), ("Violet", Hex("#A98BF0")),
    ];

    public static Color Accent { get; private set; } = Swatches[0].Color;
    public static ElementTheme Theme { get; private set; } = ElementTheme.Dark;
    public static int Glass { get; private set; } = 30;

    public static event Action? Changed;

    // Brushes used from code. Signal follows the accent; the status colors are fixed.
    public static readonly SolidColorBrush Signal = new(Swatches[0].Color);
    public static readonly SolidColorBrush SignalSoft = new(Swatches[0].Color);
    public static readonly SolidColorBrush Done = new(Hex("#8DBF6A"));
    public static readonly SolidColorBrush Error = new(Hex("#E46A4E"));
    public static readonly SolidColorBrush Idle = new(Hex("#8E9281"));

    static readonly Dictionary<string, Color> CategoryColors = new()
    {
        ["Video"] = Hex("#F2A65A"), ["Music"] = Hex("#C49BE0"), ["Documents"] = Hex("#7FB2E5"),
        ["Compressed"] = Hex("#E5C46B"), ["Programs"] = Hex("#6CC5B0"), ["Images"] = Hex("#9CCB77"),
        ["Other"] = Hex("#A3A795"), ["Playlist"] = Hex("#F2A65A"),
    };
    static readonly Dictionary<string, (SolidColorBrush Fill, SolidColorBrush Ink)> CategoryBrushes = new();

    /// <summary>Tint (fill) and text color for a category's file-type tag.</summary>
    public static (SolidColorBrush Fill, SolidColorBrush Ink) Category(string category)
    {
        if (!CategoryBrushes.TryGetValue(category, out var pair))
        {
            var c = CategoryColors.TryGetValue(category, out var v) ? v : CategoryColors["Other"];
            pair = (new SolidColorBrush(Color.FromArgb(40, c.R, c.G, c.B)), new SolidColorBrush(c));
            CategoryBrushes[category] = pair;
        }
        return pair;
    }

    public static void Apply(Color accent, ElementTheme theme, int glass)
    {
        Accent = accent;
        Theme = theme;
        Glass = Math.Clamp(glass, 0, 100);
        Recolor();
        Changed?.Invoke();
    }

    static Color OnAccent(Color c)
    {
        double l = 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
        return l > 150 ? Hex("#1A1A12") : Color.FromArgb(255, 255, 255, 255);
    }

    static void Recolor()
    {
        var a = Accent;
        void Theme(string key, bool dark)
        {
            if (Application.Current.Resources.ThemeDictionaries[key] is not ResourceDictionary r) return;
            void Paint(string brush, Color color) { if (r.TryGetValue(brush, out var v) && v is SolidColorBrush b) b.Color = color; }
            Paint("SignalFill", a);
            Paint("SignalInk", dark ? a : Shade(a, 0, 0.58));
            Paint("OnSignal", OnAccent(a));
        }
        Theme("Default", true);
        Theme("Light", false);
        Signal.Color = a;
        SignalSoft.Color = Color.FromArgb(56, a.R, a.G, a.B);
        PaintWinUiAccent();
    }

    // WinUI's own accent keys (accent buttons, toggles, check boxes, sliders, rings). Control templates
    // resolve these from the element tree first, so they are registered on every window root and dialog.
    static readonly Dictionary<string, SolidColorBrush> WinUiAccent = new()
    {
        ["AccentButtonBackground"] = new(), ["AccentButtonBackgroundPointerOver"] = new(), ["AccentButtonBackgroundPressed"] = new(),
        ["AccentButtonBorderBrush"] = new(), ["AccentButtonBorderBrushPointerOver"] = new(), ["AccentButtonBorderBrushPressed"] = new(),
        ["AccentButtonForeground"] = new(), ["AccentButtonForegroundPointerOver"] = new(), ["AccentButtonForegroundPressed"] = new(),
        ["AccentFillColorDefaultBrush"] = new(), ["AccentFillColorSecondaryBrush"] = new(), ["AccentFillColorTertiaryBrush"] = new(),
        ["TextOnAccentFillColorPrimaryBrush"] = new(),
        ["SliderTrackValueFill"] = new(), ["SliderTrackValueFillPointerOver"] = new(), ["SliderTrackValueFillPressed"] = new(),
        ["SliderThumbBackground"] = new(), ["SliderThumbBackgroundPointerOver"] = new(), ["SliderThumbBackgroundPressed"] = new(),
        ["ToggleSwitchFillOn"] = new(), ["ToggleSwitchFillOnPointerOver"] = new(), ["ToggleSwitchFillOnPressed"] = new(),
        ["ToggleSwitchKnobFillOn"] = new(), ["ToggleSwitchKnobFillOnPointerOver"] = new(), ["ToggleSwitchKnobFillOnPressed"] = new(),
        ["CheckBoxCheckBackgroundFillChecked"] = new(), ["CheckBoxCheckBackgroundFillCheckedPointerOver"] = new(),
        ["CheckBoxCheckBackgroundFillCheckedPressed"] = new(), ["CheckBoxCheckBackgroundStrokeChecked"] = new(),
        ["CheckBoxCheckBackgroundStrokeCheckedPointerOver"] = new(), ["CheckBoxCheckBackgroundStrokeCheckedPressed"] = new(),
        ["CheckBoxCheckGlyphForegroundChecked"] = new(), ["CheckBoxCheckGlyphForegroundCheckedPointerOver"] = new(),
        ["CheckBoxCheckGlyphForegroundCheckedPressed"] = new(),
        ["ProgressRingForegroundThemeBrush"] = new(), ["TextControlBorderBrushFocused"] = new(),
        ["ToggleButtonBackgroundChecked"] = new(), ["ToggleButtonBackgroundCheckedPointerOver"] = new(), ["ToggleButtonBackgroundCheckedPressed"] = new(),
        ["ToggleButtonForegroundChecked"] = new(), ["ToggleButtonForegroundCheckedPointerOver"] = new(), ["ToggleButtonForegroundCheckedPressed"] = new(),
        ["ToggleButtonBorderBrushChecked"] = new(), ["ToggleButtonBorderBrushCheckedPointerOver"] = new(), ["ToggleButtonBorderBrushCheckedPressed"] = new(),
    };

    public static void RegisterAccent(ResourceDictionary resources)
    {
        foreach (var (key, brush) in WinUiAccent) resources[key] = brush;
    }

    static void PaintWinUiAccent()
    {
        var a = Accent;
        var on = OnAccent(a);
        var clear = Color.FromArgb(0, 0, 0, 0);
        var hover = Shade(a, 255, 0.86);
        var pressed = Shade(a, 0, 0.84);
        void Paint(string key, Color c) => WinUiAccent[key].Color = c;
        foreach (var group in new[] { "AccentButtonBackground", "ToggleButtonBackgroundChecked", "SliderTrackValueFill", "SliderThumbBackground", "ToggleSwitchFillOn",
                     "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked" })
        {
            Paint(group, a);
            Paint(group + "PointerOver", hover);
            Paint(group + "Pressed", pressed);
        }
        foreach (var group in new[] { "AccentButtonForeground", "ToggleButtonForegroundChecked", "ToggleSwitchKnobFillOn", "CheckBoxCheckGlyphForegroundChecked" })
        {
            Paint(group, on);
            Paint(group + "PointerOver", on);
            Paint(group + "Pressed", on);
        }
        Paint("ToggleButtonBorderBrushChecked", clear);
        Paint("ToggleButtonBorderBrushCheckedPointerOver", clear);
        Paint("ToggleButtonBorderBrushCheckedPressed", clear);
        Paint("AccentButtonBorderBrush", clear);
        Paint("AccentButtonBorderBrushPointerOver", clear);
        Paint("AccentButtonBorderBrushPressed", clear);
        Paint("AccentFillColorDefaultBrush", a);
        Paint("AccentFillColorSecondaryBrush", Color.FromArgb(230, a.R, a.G, a.B));
        Paint("AccentFillColorTertiaryBrush", Color.FromArgb(204, a.R, a.G, a.B));
        Paint("TextOnAccentFillColorPrimaryBrush", on);
        Paint("ProgressRingForegroundThemeBrush", a);
        Paint("TextControlBorderBrushFocused", a);
    }

    /// <summary>Blends with a neutral tone (0 = toward black, 255 = toward white).</summary>
    public static Color Shade(Color color, byte neutral, double strength, byte alpha = 255)
    {
        byte Channel(byte value) => (byte)Math.Clamp(Math.Round(neutral + (value - neutral) * strength), 0, 255);
        return Color.FromArgb(alpha, Channel(color.R), Channel(color.G), Channel(color.B));
    }

    public static Color Hex(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            return Color.FromArgb(255, 242, 194, 48);
        return Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color BaseTint(bool dark) => dark ? Hex("#1C1F18") : Hex("#E6E7DC");
}

/// <summary>Desktop acrylic tinted with the drab base; the glass amount sets how much shows through.</summary>
internal sealed class GlassBackdrop : SystemBackdrop
{
    DesktopAcrylicController? _controller;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        _controller = new DesktopAcrylicController();
        _controller.SetSystemBackdropConfiguration(GetDefaultSystemBackdropConfiguration(target, root));
        _controller.AddSystemBackdropTarget(target);
        Update(root.Content is FrameworkElement { ActualTheme: ElementTheme.Dark });
    }

    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        if (root?.Content is FrameworkElement content) Update(content.ActualTheme == ElementTheme.Dark);
    }

    public void Update(bool dark)
    {
        if (_controller == null) return;
        var tint = Palette.BaseTint(dark);
        _controller.TintColor = _controller.FallbackColor = tint;
        float clarity = Palette.Glass / 100f;
        _controller.TintOpacity = 1f - clarity * 0.85f;
        _controller.LuminosityOpacity = 1f - clarity * 0.5f;
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        _controller?.RemoveSystemBackdropTarget(target);
        _controller?.Dispose();
        _controller = null;
        base.OnTargetDisconnected(target);
    }
}
