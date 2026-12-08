using System.Runtime.InteropServices;

namespace WHDM.Chrome;

/// <summary>
/// Notification-area icon, balloon notifications and clipboard change events, done with plain Win32
/// on the main window's HWND (WinUI 3 has no tray API).
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    const uint WM_APP_TRAY = 0x8000 + 0x4D;
    const uint WM_CLIPBOARDUPDATE = 0x031D;
    const uint WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205, NIN_BALLOONUSERCLICK = 0x0405;
    const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    const uint NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10, NIF_SHOWTIP = 0x80;
    const uint NIIF_INFO = 1, NIIF_ERROR = 3, NIIF_USER = 4, NIIF_LARGE_ICON = 0x20;
    const uint MF_STRING = 0, MF_SEPARATOR = 0x800, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

    delegate nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint data);

    [DllImport("comctl32.dll")] static extern bool SetWindowSubclass(nint hWnd, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")] static extern bool RemoveWindowSubclass(nint hWnd, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")] static extern nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint msg, ref NOTIFYICONDATAW data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadImageW(nint hInst, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")] static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool AppendMenuW(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hWnd, nint tpm);
    [DllImport("user32.dll")] static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint hWnd);
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(nint hWnd);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(nint hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] static extern bool OpenClipboard(nint hWnd);
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern nint GetClipboardData(uint format);
    [DllImport("kernel32.dll")] static extern nint GlobalLock(nint mem);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(nint mem);

    readonly nint _hwnd;
    readonly SubclassProc _proc; // keep alive: the native side only holds a pointer
    readonly uint _taskbarCreated;
    readonly nint _icon;
    readonly List<(string? text, Action? action)> _menu = new();
    bool _added;

    public event Action? Activated;
    public event Action? BalloonClicked;
    public event Action? ClipboardChanged;

    public TrayIcon(nint hwnd, string iconPath, string tooltip)
    {
        _hwnd = hwnd;
        _proc = WndProc;
        _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
        _icon = LoadImageW(0, iconPath, 1 /*IMAGE_ICON*/, GetSystemMetrics(49), GetSystemMetrics(50), 0x10 /*LR_LOADFROMFILE*/);
        SetWindowSubclass(hwnd, _proc, 0x5748, 0);
        AddClipboardFormatListener(hwnd);
        Tooltip = tooltip;
        Add();
    }

    public string Tooltip { get; private set; }

    public void AddMenuItem(string text, Action action) => _menu.Add((text, action));
    public void AddSeparator() => _menu.Add((null, null));

    NOTIFYICONDATAW Data(uint flags) => new()
    {
        cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = WM_APP_TRAY,
        hIcon = _icon,
        szTip = Tooltip,
        szInfo = "",
        szInfoTitle = "",
    };

    void Add()
    {
        var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        _added = Shell_NotifyIconW(NIM_ADD, ref d);
    }

    public void SetTooltip(string text)
    {
        text = text.Length > 127 ? text[..127] : text;
        if (text == Tooltip) return;
        Tooltip = text;
        var d = Data(NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    public void ShowBalloon(string title, string text, bool error = false)
    {
        var d = Data(NIF_INFO);
        d.szInfoTitle = title.Length > 63 ? title[..63] : title;
        d.szInfo = text.Length > 255 ? text[..255] : text;
        d.dwInfoFlags = error ? NIIF_ERROR : NIIF_USER | NIIF_LARGE_ICON;
        d.hBalloonIcon = _icon;
        if (!error && _icon == 0) d.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIconW(NIM_MODIFY, ref d);
    }

    nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        if (msg == WM_APP_TRAY)
        {
            switch ((uint)lParam & 0xFFFF)
            {
                case WM_LBUTTONUP:
                case WM_LBUTTONDBLCLK:
                    Activated?.Invoke();
                    break;
                case WM_RBUTTONUP:
                    ShowMenu();
                    break;
                case NIN_BALLOONUSERCLICK:
                    BalloonClicked?.Invoke();
                    break;
            }
            return 0;
        }
        if (msg == WM_CLIPBOARDUPDATE)
        {
            ClipboardChanged?.Invoke();
        }
        else if (msg == _taskbarCreated)
        {
            Add(); // Explorer restarted
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    void ShowMenu()
    {
        var menu = CreatePopupMenu();
        for (int i = 0; i < _menu.Count; i++)
        {
            var (text, _) = _menu[i];
            if (text == null) AppendMenuW(menu, MF_SEPARATOR, 0, null);
            else AppendMenuW(menu, MF_STRING, (nuint)(i + 1), text);
        }
        GetCursorPos(out var p);
        SetForegroundWindow(_hwnd); // so the menu closes when clicking elsewhere
        int cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.X, p.Y, _hwnd, 0);
        DestroyMenu(menu);
        if (cmd > 0 && cmd <= _menu.Count) _menu[cmd - 1].action?.Invoke();
    }

    /// <summary>Reads plain text from the clipboard (Win32, works while the window is hidden).</summary>
    public string? ReadClipboardText()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (OpenClipboard(_hwnd))
            {
                try
                {
                    var h = GetClipboardData(13 /*CF_UNICODETEXT*/);
                    if (h == 0) return null;
                    var p = GlobalLock(h);
                    if (p == 0) return null;
                    try { return Marshal.PtrToStringUni(p); }
                    finally { GlobalUnlock(h); }
                }
                finally
                {
                    CloseClipboard();
                }
            }
            Thread.Sleep(30); // another app holds the clipboard
        }
        return null;
    }

    public void Dispose()
    {
        if (_added)
        {
            var d = Data(0);
            Shell_NotifyIconW(NIM_DELETE, ref d);
            _added = false;
        }
        RemoveClipboardFormatListener(_hwnd);
        RemoveWindowSubclass(_hwnd, _proc, 0x5748);
        if (_icon != 0) DestroyIcon(_icon);
    }
}
