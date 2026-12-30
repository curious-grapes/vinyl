using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The notification-area icon. What a click, a double click and a middle click do is set in Settings.
/// On Windows the icon is a native Shell_NotifyIcon owned by the main window, so hover (NIN_POPUPOPEN / mouse moves)
/// and the icon's screen rectangle are available for the hover strip; elsewhere it is Avalonia's TrayIcon (no hover).
/// Both have a right-click menu: Show Vinyl, Play/Pause, Next, Previous, Quit.</summary>
public sealed class Tray : IDisposable
{
    readonly AppState s;
    readonly Window win;
    readonly TrayFlyout flyout;
    readonly WinTray? native;
    readonly TrayIcon? avalonia;
    WindowState restore = WindowState.Normal;

    // single vs double click
    DispatcherTimer? clickTimer;
    bool swallowUp;

    public Tray(AppState s, Window win, bool native = true)
    {
        this.s = s; this.win = win;
        flyout = new TrayFlyout(s, win);
        if (win.WindowState != WindowState.Minimized) restore = win.WindowState;
        win.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty && e.NewValue is WindowState st && st != WindowState.Minimized) restore = st;
        };
        if (native && OperatingSystem.IsWindows())
        {
            try { this.native = new WinTray(this, win); }
            catch { this.native = null; }
        }
        if (native && this.native == null) avalonia = MakeAvaloniaTray();
        s.Changed += RefreshIcon;
    }

    /// <summary>Another colour for the icon, when the setting or the taskbar's theme changed.</summary>
    void RefreshIcon()
    {
        native?.RefreshIcon();
        if (avalonia != null && look != AppIcon.TrayLook(s.S)) { look = AppIcon.TrayLook(s.S); avalonia.Icon = new WindowIcon(new MemoryStream(AppIcon.Png(32, look))); }
    }
    string? look;

    /// <summary>Is there a place where the icon shows? (Replaced in tests.)</summary>
    public Func<bool> HasTray { get; init; } = OperatingSystem.IsLinux() ? Linux.HasTray : () => true;

    TimeSpan DoubleClickTime => win.PlatformSettings?.GetDoubleTapTime(PointerType.Mouse) is { } t && t > TimeSpan.Zero ? t : TimeSpan.FromMilliseconds(500);

    // Opening the window or play/pause happens on the first click at once: opening does no harm before a second click,
    // and play/pause is taken back. Only when the first click can't be taken back does it wait for a possible second one.
    bool took;

    /// <summary>A button-up on the icon.</summary>
    public void Click()
    {
        if (swallowUp) { swallowUp = false; return; }
        if (s.S.TrayDouble == "none") { SingleClick(); return; }
        if (clickTimer != null) { DoubleClick(); return; } // second click without a native double-click message
        took = s.S.TrayClick is "show" or "play" or "none";
        clickTimer = new DispatcherTimer(DoubleClickTime, DispatcherPriority.Normal, (_, _) => { CancelClick(); if (!took) SingleClick(); });
        clickTimer.Start();
        if (took) SingleClick();
    }

    /// <summary>A native double-click message; the button-up that follows is ignored.</summary>
    internal void Double()
    {
        swallowUp = true;
        if (s.S.TrayDouble == "none") SingleClick(); else DoubleClick();
    }

    void DoubleClick()
    {
        if (clickTimer != null && took && s.S.TrayClick == "play") s.P.TogglePlay();
        CancelClick();
        Do(s.S.TrayDouble);
    }

    void CancelClick() { clickTimer?.Stop(); clickTimer = null; }

    internal void SingleClick() => Do(s.S.TrayClick);
    public void Middle() => Do(s.S.TrayMiddle);

    void Do(string action)
    {
        switch (action)
        {
            case "show": ShowWindow(); break;
            case "play": s.P.TogglePlay(); break;
            case "next": s.P.Next(); break;
            case "prev": s.P.Prev(); break;
            case "mini": if (!s.Mini) s.ToMini(); ShowWindow(); break;
        }
    }

    /// <summary>Restores and focuses the main window (also when it was hidden to the tray).</summary>
    public void ShowWindow()
    {
        flyout.HideNow();
        if (!win.IsVisible) win.Show();
        if (win.WindowState == WindowState.Minimized) win.WindowState = restore;
        win.Activate();
    }

    /// <summary>Minimize to tray: drop the taskbar button and hide the window; the player keeps running.</summary>
    public void HideToTray()
    {
        // hidden without an icon, there would be no way back
        if (!HasTray()) { win.WindowState = WindowState.Minimized; return; }
        win.Hide(); // a hidden window has no taskbar button
        if (OperatingSystem.IsLinux()) Linux.Withdraw(win);
    }

    internal void Quit()
    {
        flyout.HideNow();
        if (win is MainWindow m) m.Quitting = true;
        win.Close();
    }

    internal IEnumerable<(string Text, Action? Go)> MenuItems() => new (string, Action?)[]
    {
        ("Show Vinyl", ShowWindow),
        (s.P.Playing ? "Pause" : "Play", () => s.P.TogglePlay()),
        ("Next", () => s.P.Next()),
        ("Previous", () => s.P.Prev()),
        ("", null),
        ("Quit", Quit),
    };

    internal TrayFlyout Flyout => flyout;

    TrayIcon MakeAvaloniaTray()
    {
        var ti = new TrayIcon { ToolTipText = "Vinyl", Icon = new WindowIcon(new MemoryStream(AppIcon.Png(32, look = AppIcon.TrayLook(s.S)))), IsVisible = true };
        ti.Clicked += (_, _) => Click();
        var menu = new NativeMenu();
        menu.Opening += (_, _) =>
        {
            menu.Items.Clear();
            foreach (var (text, go) in MenuItems())
            {
                if (go == null) { menu.Items.Add(new NativeMenuItemSeparator()); continue; }
                var it = new NativeMenuItem(text);
                it.Click += (_, _) => go();
                menu.Items.Add(it);
            }
        };
        foreach (var (text, go) in MenuItems()) { if (go == null) menu.Items.Add(new NativeMenuItemSeparator()); else { var it = new NativeMenuItem(text); it.Click += (_, _) => go(); menu.Items.Add(it); } }
        ti.Menu = menu;
        if (Application.Current != null) TrayIcon.SetIcons(Application.Current, new TrayIcons { ti });
        return ti;
    }

    public void Dispose()
    {
        s.Changed -= RefreshIcon;
        CancelClick();
        flyout.HideNow();
        flyout.Close();
        native?.Dispose();
        avalonia?.Dispose();
    }

    // ------------------------------------------------------------ Windows: our own Shell_NotifyIcon on the main window's HWND

    sealed class WinTray : IDisposable
    {
        const int WM_NULL = 0, WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203, WM_MBUTTONUP = 0x208, WM_CONTEXTMENU = 0x7B, WM_SETTINGCHANGE = 0x1A;
        const int NIN_KEYSELECT = 0x401, NIN_POPUPOPEN = 0x406, NIN_POPUPCLOSE = 0x407;
        const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
        const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;
        const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2, MF_STRING = 0, MF_SEPARATOR = 0x800;
        const int Id = 1;

        readonly Tray tray;
        readonly IntPtr hwnd;
        readonly uint callbackMsg, taskbarCreated;
        readonly Win32Properties.CustomWndProcHookCallback hook;
        readonly Window win;
        IntPtr hicon;
        DispatcherTimer? hoverTimer;

        public WinTray(Tray tray, Window win)
        {
            this.tray = tray; this.win = win;
            hwnd = win.TryGetPlatformHandle()?.Handle ?? throw new InvalidOperationException("no window handle");
            callbackMsg = RegisterWindowMessage("VinylTrayCallback");
            taskbarCreated = RegisterWindowMessage("TaskbarCreated");
            hook = Hook;
            Win32Properties.AddWndProcHookCallback(win, hook);
            hicon = MakeIcon(look = AppIcon.TrayLook(tray.s.S));
            if (!Add()) { Win32Properties.RemoveWndProcHookCallback(win, hook); throw new InvalidOperationException("Shell_NotifyIcon failed"); }
        }

        string? look;
        static IntPtr MakeIcon(string? look)
        {
            var size = Math.Max(16, GetSystemMetrics(49 /* SM_CXSMICON */));
            var png = AppIcon.Png(size, look);
            unsafe { fixed (byte* p = png) return CreateIconFromResourceEx(p, png.Length, true, 0x00030000, size, size, 0); }
        }

        public void RefreshIcon()
        {
            var now = AppIcon.TrayLook(tray.s.S);
            if (now == look) return;
            var made = MakeIcon(now); if (made == IntPtr.Zero) return;
            var old = hicon; hicon = made; look = now;
            var d = Data(NIF_ICON); Shell_NotifyIcon(NIM_MODIFY, ref d);
            if (old != IntPtr.Zero) DestroyIcon(old);
        }

        NOTIFYICONDATA Data(int flags) => new()
        {
            cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = hwnd, uID = Id, uFlags = flags, uCallbackMessage = (int)callbackMsg,
            hIcon = hicon, szTip = "Vinyl", szInfo = "", szInfoTitle = "",
        };

        bool Add()
        {
            // no NIF_SHOWTIP: the shell then skips its own tooltip and sends NIN_POPUPOPEN/CLOSE for our hover strip
            var d = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
            if (!Shell_NotifyIcon(NIM_ADD, ref d)) return false;
            d.uVersion = 4;
            Shell_NotifyIcon(NIM_SETVERSION, ref d);
            return true;
        }

        IntPtr Hook(IntPtr h, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == taskbarCreated) { Add(); return IntPtr.Zero; } // Explorer restarted
            if (msg == WM_SETTINGCHANGE) { Dispatcher.UIThread.Post(RefreshIcon); return IntPtr.Zero; } // also when Windows goes from dark to light
            if (msg != callbackMsg) return IntPtr.Zero;
            handled = true;
            var ev = (int)(lParam.ToInt64() & 0xFFFF);
            switch (ev)
            {
                case WM_LBUTTONUP: tray.Click(); break;
                case WM_MBUTTONUP: tray.Middle(); break;
                case WM_LBUTTONDBLCLK: tray.Double(); break;
                case NIN_KEYSELECT: tray.SingleClick(); break;
                case WM_CONTEXTMENU: Dispatcher.UIThread.Post(ShowMenu); break;
                case NIN_POPUPOPEN: hoverTimer?.Stop(); tray.Flyout.ShowNear(IconRect(), Cursor); break;
                case NIN_POPUPCLOSE: tray.Flyout.IconLeft(); break;
                case WM_MOUSEMOVE: HoverFallback(); break;
            }
            return IntPtr.Zero;
        }

        /// <summary>Some shells don't send NIN_POPUPOPEN: show the strip after the pointer rests on the icon for a moment.</summary>
        void HoverFallback()
        {
            if (tray.Flyout.IsVisible || hoverTimer?.IsEnabled == true) return;
            hoverTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(450), DispatcherPriority.Normal, (_, _) =>
            {
                hoverTimer!.Stop();
                var r = IconRect();
                if (TrayFlyout.Grow(r, 2).Contains(Cursor())) tray.Flyout.ShowNear(r, Cursor);
            });
            hoverTimer.Start();
        }

        /// <summary>The icon's rectangle on screen in pixels (a small box around the pointer if the shell won't say).</summary>
        PixelRect IconRect()
        {
            var id = new NOTIFYICONIDENTIFIER { cbSize = Marshal.SizeOf<NOTIFYICONIDENTIFIER>(), hWnd = hwnd, uID = Id };
            if (Shell_NotifyIconGetRect(ref id, out var r) == 0 && r.Right > r.Left) return new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
            var c = Cursor();
            return new PixelRect(c.X - 12, c.Y - 12, 24, 24);
        }

        static PixelPoint Cursor() => GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : default;

        void ShowMenu()
        {
            tray.Flyout.HideNow();
            var items = tray.MenuItems().ToList();
            var menu = CreatePopupMenu();
            for (int i = 0; i < items.Count; i++)
                if (items[i].Go == null) AppendMenu(menu, MF_SEPARATOR, IntPtr.Zero, null);
                else AppendMenu(menu, MF_STRING, new IntPtr(i + 1), items[i].Text);
            var c = Cursor();
            SetForegroundWindow(hwnd); // so the menu closes when clicking elsewhere
            var cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, c.X, c.Y, hwnd, IntPtr.Zero);
            PostMessage(hwnd, WM_NULL, IntPtr.Zero, IntPtr.Zero);
            DestroyMenu(menu);
            if (cmd > 0 && cmd <= items.Count) items[cmd - 1].Go?.Invoke();
        }

        public void Dispose()
        {
            hoverTimer?.Stop();
            var d = Data(0);
            Shell_NotifyIcon(NIM_DELETE, ref d);
            try { Win32Properties.RemoveWndProcHookCallback(win, hook); } catch { }
            if (hicon != IntPtr.Zero) DestroyIcon(hicon);
            hicon = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NOTIFYICONDATA
        {
            public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
            public int dwState, dwStateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
            public int uVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
            public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
        }
        [StructLayout(LayoutKind.Sequential)] struct NOTIFYICONIDENTIFIER { public int cbSize; public IntPtr hWnd; public int uID; public Guid guidItem; }
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW")] static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA d);
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref NOTIFYICONIDENTIFIER id, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")] static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
        [DllImport("user32.dll")] static extern unsafe IntPtr CreateIconFromResourceEx(byte* bits, int size, bool icon, int ver, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW")] static extern bool AppendMenu(IntPtr m, uint flags, IntPtr id, string? text);
        [DllImport("user32.dll")] static extern int TrackPopupMenuEx(IntPtr m, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);
        [DllImport("user32.dll")] static extern bool DestroyMenu(IntPtr m);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    }
}

/// <summary>The logo: a record player from above, drawn on a 120 by 120 square at any size. Its colours are the same in both themes.</summary>
public sealed class Logo : Control
{
    static Avalonia.Media.Immutable.ImmutableSolidColorBrush Paint(string hex) => new(Color.Parse(hex));
    static readonly Avalonia.Media.Immutable.ImmutableSolidColorBrush Dark = Paint("#2B1D14"), Outer = Paint("#7A4A26"), OuterShine = Paint("#9C6636"), Inner = Paint("#C07A3C"), InnerShine = Paint("#DB9D5E"), Light = Paint("#F6C98A");
    static readonly Avalonia.Media.Immutable.ImmutablePen ArmPen = new(Light, 7, null, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    readonly IBrush? one;
    /// <summary>one: everything in this colour and without the tile, for a taskbar where icons are black or white.</summary>
    public Logo(double size, string? one = null) { Width = Height = size; IsHitTestVisible = false; this.one = one == null ? null : Paint(one); }

    public override void Render(DrawingContext c)
    {
        using var _ = c.PushTransform(Matrix.CreateScale(Bounds.Width / 120, Bounds.Height / 120));
        if (one != null)
        {
            // fewer and thicker lines, and no tile around them: it is mostly seen 16 pixels big
            c.DrawEllipse(null, new Pen(one, 11), new Point(50, 68), 42, 42);
            c.DrawEllipse(one, null, new Point(50, 68), 15, 15);
            c.DrawGeometry(null, new Pen(one, 11, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Geometry.Parse("M108,14 L108,72 L88,94"));
            c.DrawEllipse(one, null, new Point(108, 14), 11, 11);
            return;
        }
        var mid = new Point(54, 62);
        c.DrawRectangle(Dark, null, new RoundedRect(new Rect(0, 0, 120, 120), 28));
        c.DrawEllipse(Outer, null, mid, 40, 40);
        c.DrawGeometry(OuterShine, null, Geometry.Parse("M54,62 L70.9,25.7 A40,40 0 0 1 86.8,39.1 Z M54,62 L37.1,98.3 A40,40 0 0 1 21.2,84.9 Z"));
        c.DrawEllipse(Inner, null, mid, 28, 28);
        c.DrawGeometry(InnerShine, null, Geometry.Parse("M54,62 L65.8,36.6 A28,28 0 0 1 76.9,45.9 Z M54,62 L42.2,87.4 A28,28 0 0 1 31.1,78.1 Z"));
        c.DrawEllipse(Light, null, mid, 15, 15);
        c.DrawEllipse(Dark, null, mid, 4.5, 4.5);
        c.DrawGeometry(null, ArmPen, Geometry.Parse("M100,26 L100,64 L82,82"));
        c.DrawEllipse(Light, null, new Point(100, 26), 8.5, 8.5);
    }
}

/// <summary>Vinyl's icon for the window and the tray, made from the logo at runtime. vinyl.ico, the icon of the program file, shows the same drawing (the MakeIcon test writes it).</summary>
public static class AppIcon
{
    static readonly Dictionary<(int, string?), byte[]> cache = new();

    /// <summary>The one colour of the tray icon, or null for the logo in its own colours.</summary>
    public static string? TrayLook(Settings s) => !s.TrayMono ? null : TaskbarTheme.Light() ? "#000000" : "#FFFFFF";

    public static byte[] Png(int size, string? one = null)
    {
        if (cache.TryGetValue((size, one), out var b)) return b;
        var box = new Logo(size, one);
        box.Measure(new Size(size, size));
        box.Arrange(new Rect(0, 0, size, size));
        using var rtb = new RenderTargetBitmap(new PixelSize(size, size), new Vector(96, 96));
        rtb.Render(box);
        using var ms = new MemoryStream();
        rtb.Save(ms);
        return cache[(size, one)] = ms.ToArray();
    }

    public static WindowIcon Window(int size) => new(new MemoryStream(Png(size)));
}
