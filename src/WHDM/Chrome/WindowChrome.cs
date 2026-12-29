using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Windows.UI.ViewManagement;
using WinRT.Interop;

namespace WHDM.Chrome;

/// <summary>Shared window setup: custom title bar, rounded corners, glass, palette, and the press/entrance motion.</summary>
internal static class WindowChrome
{
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint window, uint attribute, ref int value, int size);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint window);

    delegate nint SubclassProc(nint window, uint msg, nint wParam, nint lParam, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint window, uint msg, nint wParam, nint lParam);
    static readonly HashSet<SubclassProc> MoveHooks = new(); // keep alive: the native side only holds a pointer

    static readonly UISettings SystemSettings = new();
    public static string IconPath => Path.Combine(AppContext.BaseDirectory, "Assets", "WHDM.ico");
    public static bool Animations => SystemSettings.AnimationsEnabled;

    public static void Setup(Window window, FrameworkElement root, UIElement dragSurface, int minWidth, int minHeight)
    {
        window.AppWindow.SetIcon(IconPath);
        Palette.RegisterAccent(root.Resources);
        window.ExtendsContentIntoTitleBar = true;
        window.SetTitleBar(dragSurface);
        window.AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Collapsed;
        if (window.AppWindow.Presenter is OverlappedPresenter p)
        {
            p.PreferredMinimumWidth = minWidth;
            p.PreferredMinimumHeight = minHeight;
        }
        int rounded = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(Handle(window), 33, ref rounded, sizeof(int));

        GlassBackdrop? glass = null;
        if (DesktopAcrylicController.IsSupported()) window.SystemBackdrop = glass = new GlassBackdrop();

        void Refresh()
        {
            if (root is FrameworkElement fe && fe.RequestedTheme != Palette.Theme) fe.RequestedTheme = Palette.Theme;
            bool dark = root.ActualTheme == ElementTheme.Dark;
            if (glass != null) glass.Update(dark);
            else if (root is Panel panel)
                panel.Background = new SolidColorBrush(Palette.BaseTint(dark));
        }
        Palette.Changed += Refresh;
        root.ActualThemeChanged += (_, _) => Refresh();
        window.Closed += (_, _) => Palette.Changed -= Refresh;
        Refresh();
        InstallPressMotion(root);
    }

    public static nint Handle(Window window) => WindowNative.GetWindowHandle(window);

    public static double Scale(Window window) => GetDpiForWindow(Handle(window)) / 96.0;

    /// <summary>Sizes the window in DIPs and centers it on the work area of the display it is on (or over an owner).</summary>
    public static void Place(Window window, double width, double height, Window? over = null, int cascade = 0)
    {
        double scale = Scale(window);
        var size = new SizeInt32((int)(width * scale), (int)(height * scale));
        RectInt32 area;
        if (over != null && over.AppWindow.IsVisible)
        {
            var o = over.AppWindow;
            area = new RectInt32(o.Position.X, o.Position.Y, o.Size.Width, o.Size.Height);
        }
        else
        {
            area = DisplayArea.GetFromWindowId(window.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        }
        int offset = (int)(cascade * 26 * scale);
        window.AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - size.Width) / 2 + offset,
            area.Y + (area.Height - size.Height) / 2 + offset,
            size.Width, size.Height));
    }

    /// <summary>
    /// Runs an action each time the user finishes dragging the window. Windows' drag loop puts back the size
    /// the window had when the drag began, so a resize made during a drag has to be repeated afterwards.
    /// </summary>
    public static void OnMoveEnded(Window window, Action action)
    {
        const uint WM_NCDESTROY = 0x0082, WM_EXITSIZEMOVE = 0x0232;
        const nuint id = 0x5749;
        SubclassProc? proc = null;
        proc = (hwnd, msg, wParam, lParam, _, _) =>
        {
            if (msg == WM_EXITSIZEMOVE) action();
            else if (msg == WM_NCDESTROY)
            {
                RemoveWindowSubclass(hwnd, proc!, id);
                MoveHooks.Remove(proc!);
            }
            return DefSubclassProc(hwnd, msg, wParam, lParam);
        };
        MoveHooks.Add(proc);
        SetWindowSubclass(Handle(window), proc, id, 0);
    }

    public static void BringToFront(Window window)
    {
        window.AppWindow.Show();
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        window.Activate();
        SetForegroundWindow(Handle(window));
    }

    /// <summary>Buttons shrink slightly while pressed.</summary>
    static void InstallPressMotion(FrameworkElement root)
    {
        ButtonBase? pressed = null;
        void Release()
        {
            if (pressed != null) pressed.Scale = Vector3.One;
            pressed = null;
        }
        root.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            Release();
            if (!Animations) return;
            var node = e.OriginalSource as DependencyObject;
            while (node != null && node is not ButtonBase) node = VisualTreeHelper.GetParent(node);
            if (node is not ButtonBase button) return;
            pressed = button;
            button.CenterPoint = new Vector3((float)button.ActualWidth / 2, (float)button.ActualHeight / 2, 0);
            button.ScaleTransition ??= new Vector3Transition { Duration = TimeSpan.FromMilliseconds(100) };
            button.Scale = new Vector3(0.96f, 0.96f, 1);
        }), true);
        root.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((_, _) => Release()), true);
        root.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((_, _) => Release()), true);
    }

    /// <summary>Fades and lifts content in when a window opens.</summary>
    public static void Enter(params (UIElement element, double lift)[] parts)
    {
        if (!Animations) return;
        var board = new Storyboard();
        int delay = 0;
        foreach (var (element, lift) in parts)
        {
            var t = new TranslateTransform();
            element.RenderTransform = t;
            Track(board, element, "Opacity", 0.05, 1, 230, delay);
            if (lift != 0) Track(board, t, "Y", lift, 0, 280, delay);
            delay += 40;
        }
        board.Begin();
    }

    public static void Track(Storyboard board, DependencyObject target, string property, double from, double to, int ms, int delay = 0, bool layout = false)
    {
        var a = new DoubleAnimation
        {
            From = from, To = to, Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            BeginTime = TimeSpan.FromMilliseconds(delay), EnableDependentAnimation = layout,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, property);
        board.Children.Add(a);
    }

    /// <summary>Shows or hides a panel with a short fade and slide.</summary>
    public static void SetPanel(FrameworkElement panel, bool visible)
    {
        var target = visible ? Visibility.Visible : Visibility.Collapsed;
        if (panel.Visibility == target) return;
        if (!Animations || !panel.IsLoaded && !visible)
        {
            panel.Visibility = target;
            return;
        }
        panel.Visibility = Visibility.Visible;
        var t = new TranslateTransform();
        panel.RenderTransform = t;
        var board = new Storyboard();
        Track(board, panel, "Opacity", visible ? 0 : 1, visible ? 1 : 0, visible ? 170 : 110);
        Track(board, t, "Y", visible ? 8 : 0, visible ? 0 : 8, 170);
        board.Completed += (_, _) => { panel.Visibility = target; panel.Opacity = 1; t.Y = 0; };
        board.Begin();
    }

    /// <summary>A ContentDialog in the app style. Only one dialog can be open per window, so calls queue up.</summary>
    static readonly Dictionary<XamlRoot, SemaphoreSlim> DialogGates = new();

    public static async Task<ContentDialogResult> ShowDialog(XamlRoot root, ContentDialog dialog)
    {
        if (!DialogGates.TryGetValue(root, out var gate)) DialogGates[root] = gate = new SemaphoreSlim(1, 1);
        await gate.WaitAsync();
        try
        {
            dialog.XamlRoot = root;
            Palette.RegisterAccent(dialog.Resources);
            bool dark = root.Content is FrameworkElement { ActualTheme: ElementTheme.Dark };
            if (Application.Current.Resources.ThemeDictionaries[dark ? "Default" : "Light"] is ResourceDictionary theme)
            {
                if (theme["ListFill"] is Brush fill) dialog.Background = fill;
                if (theme["Rule"] is Brush rule) dialog.BorderBrush = rule;
            }
            dialog.RequestedTheme = Palette.Theme;
            dialog.Style ??= (Style)Application.Current.Resources["DefaultContentDialogStyle"];
            return await dialog.ShowAsync();
        }
        finally
        {
            gate.Release();
        }
    }

    public static Task<ContentDialogResult> Message(XamlRoot root, string title, string text, string close = "OK", string? primary = null)
    {
        var d = new ContentDialog
        {
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 },
            CloseButtonText = close,
            DefaultButton = primary != null ? ContentDialogButton.Primary : ContentDialogButton.Close,
        };
        if (primary != null) d.PrimaryButtonText = primary;
        return ShowDialog(root, d);
    }
}
