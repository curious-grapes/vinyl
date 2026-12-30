using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>What Linux needs that Windows does by itself or in another way.</summary>
public static class Linux
{
    // ------------------------------------------------------------ libraries

    /// <summary>LibVLCSharp asks for "libvlc", but that name only exists in developer packages; the player itself is libvlc.so.5.</summary>
    public static void FindLibraries()
    {
        if (!OperatingSystem.IsLinux()) return;
        NativeLibrary.SetDllImportResolver(typeof(LibVLCSharp.Shared.LibVLC).Assembly, (name, _, _) =>
            name switch { "libvlc" => "libvlc.so.5", "libX11" => "libX11.so.6", _ => null } is { } real && NativeLibrary.TryLoad(real, out var lib) ? lib : IntPtr.Zero);
    }

    // ------------------------------------------------------------ files

    /// <summary>Opens the folder of a file with the file picked, or a folder.</summary>
    public static async Task ShowFile(string path)
    {
        if (File.Exists(path))
        {
            // commas part the entries of a list there
            var uri = new Uri(path).AbsoluteUri.Replace(",", "%2C");
            if (await Run("dbus-send", "--session", "--print-reply", "--reply-timeout=3000", "--dest=org.freedesktop.FileManager1", "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1.ShowItems", "array:string:" + uri, "string:")) return;
            path = Path.GetDirectoryName(path)!;
        }
        if (!await Run("xdg-open", path)) throw new InvalidOperationException("No program opens folders here");
    }

    static async Task<bool> Run(string program, params string[] args)
    {
        try
        {
            var i = new ProcessStartInfo(program) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in args) i.ArgumentList.Add(a);
            using var p = Process.Start(i)!;
            _ = p.StandardOutput.ReadToEndAsync(); _ = p.StandardError.ReadToEndAsync();
            // some file managers stay in front of xdg-open until they are closed
            using var wait = new CancellationTokenSource(5000);
            try { await p.WaitForExitAsync(wait.Token); } catch (OperationCanceledException) { return true; }
            return p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // not installed
    }

    // ------------------------------------------------------------ windows

    /// <summary>The window manager would put a second title bar above ours. Without it the edges are ours too.</summary>
    public static void OwnFrame(Window win, Panel root, Func<bool> resizable)
    {
        win.SystemDecorations = SystemDecorations.None;
        var edges = new Panel();
        void Edge(WindowEdge edge, StandardCursorType cursor, HorizontalAlignment h, VerticalAlignment v, double w, double t)
        {
            var b = new Border { Background = Brushes.Transparent, Cursor = new Cursor(cursor), HorizontalAlignment = h, VerticalAlignment = v, Width = w, Height = t };
            b.PointerPressed += (_, e) => { if (e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) { win.BeginResizeDrag(edge, e); e.Handled = true; } };
            edges.Children.Add(b);
        }
        const double n = double.NaN, thin = 5, corner = 12;
        Edge(WindowEdge.North, StandardCursorType.TopSide, HorizontalAlignment.Stretch, VerticalAlignment.Top, n, thin);
        Edge(WindowEdge.South, StandardCursorType.BottomSide, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, n, thin);
        Edge(WindowEdge.West, StandardCursorType.LeftSide, HorizontalAlignment.Left, VerticalAlignment.Stretch, thin, n);
        Edge(WindowEdge.East, StandardCursorType.RightSide, HorizontalAlignment.Right, VerticalAlignment.Stretch, thin, n);
        Edge(WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Top, corner, thin);
        Edge(WindowEdge.NorthEast, StandardCursorType.TopRightCorner, HorizontalAlignment.Right, VerticalAlignment.Top, corner, thin);
        Edge(WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Bottom, corner, corner);
        Edge(WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, HorizontalAlignment.Right, VerticalAlignment.Bottom, corner, corner);
        root.Children.Add(edges);
        void Look() => edges.IsVisible = win.WindowState == WindowState.Normal && resizable();
        win.SizeChanged += (_, _) => Look();
        win.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty) Look(); };
        Look();
    }

    /// <summary>
    /// Moves the window once the pointer moves. From the first press on, the window manager would keep the mouse to itself
    /// and the second press of a double click would never get here.
    /// </summary>
    public static void MoveLater(Window win, Control on, PointerPressedEventArgs press)
    {
        var from = press.GetPosition(win);
        void Moved(object? _, PointerEventArgs e)
        {
            if (!e.GetCurrentPoint(on).Properties.IsLeftButtonPressed) { Done(); return; }
            var d = e.GetPosition(win) - from;
            if (Math.Abs(d.X) + Math.Abs(d.Y) < 5) return;
            Done(); win.BeginMoveDrag(press);
        }
        void Up(object? _, PointerReleasedEventArgs e) => Done();
        void Done() { on.PointerMoved -= Moved; on.PointerReleased -= Up; }
        on.PointerMoved += Moved; on.PointerReleased += Up;
    }

    // ------------------------------------------------------------ X11, through a connection of our own

    static IntPtr display; static bool tried;
    static IntPtr Display { get { if (!tried) { tried = true; try { display = XOpenDisplay(IntPtr.Zero); } catch (DllNotFoundException) { } } return display; } }

    static IntPtr Id(Window w) => OperatingSystem.IsLinux() && w.TryGetPlatformHandle() is { HandleDescriptor: "XID" } h && Display != IntPtr.Zero ? h.Handle : IntPtr.Zero;

    /// <summary>The window manager leaves this window alone: no title bar, no taskbar button, no focus, and above the panels. For a window that wasn't shown yet.</summary>
    public static void Unmanaged(Window w)
    {
        if (Id(w) is var id && id == IntPtr.Zero) return;
        var a = new WindowAttributes { OverrideRedirect = 1 };
        XChangeWindowAttributes(Display, id, (UIntPtr)(1 << 9), ref a); XFlush(Display);
    }

    /// <summary>Above all others: nobody else does that for an unmanaged window.</summary>
    public static void Raise(Window w) { if (Id(w) is var id && id != IntPtr.Zero) { XRaiseWindow(Display, id); XFlush(Display); } }

    /// <summary>
    /// After Hide(): a minimized window is off the screen already, and some window managers (Xfce) then don't notice
    /// that it was hidden and keep its taskbar button. This tells them.
    /// </summary>
    public static void Withdraw(Window w) { if (Id(w) is var id && id != IntPtr.Zero) { XWithdrawWindow(Display, id, XDefaultScreen(Display)); XFlush(Display); } }

    static readonly bool wayland = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 };

    /// <summary>Null on Wayland: a program is only told where the pointer is while it is over one of its windows.</summary>
    public static PixelPoint? Pointer() => !wayland && Display != IntPtr.Zero && XQueryPointer(Display, XDefaultRootWindow(Display), out _, out _, out var x, out var y, out _, out _, out _) != 0 ? new PixelPoint(x, y) : null;

    // ------------------------------------------------------------ tray

    /// <summary>Does the desktop show tray icons? GNOME doesn't without an extension.</summary>
    public static bool HasTray()
    {
        try
        {
            var i = new ProcessStartInfo("dbus-send") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var a in new[] { "--session", "--print-reply", "--reply-timeout=500", "--dest=org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus.NameHasOwner", "string:org.kde.StatusNotifierWatcher" }) i.ArgumentList.Add(a);
            using var p = Process.Start(i)!;
            if (!p.WaitForExit(800)) return true;
            return !p.StandardOutput.ReadToEnd().Contains("boolean false");
        }
        catch (System.ComponentModel.Win32Exception) { return true; } // no dbus-send: can't tell
    }

    [StructLayout(LayoutKind.Sequential)]
    struct WindowAttributes
    {
        IntPtr backgroundPixmap, backgroundPixel, borderPixmap, borderPixel;
        int bitGravity, winGravity, backingStore;
        IntPtr backingPlanes, backingPixel;
        int saveUnder;
        IntPtr eventMask, doNotPropagate;
        public int OverrideRedirect;
        IntPtr colormap, cursor;
    }

    [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libX11.so.6")] static extern int XDefaultScreen(IntPtr display);
    [DllImport("libX11.so.6")] static extern int XFlush(IntPtr display);
    [DllImport("libX11.so.6")] static extern int XRaiseWindow(IntPtr display, IntPtr window);
    [DllImport("libX11.so.6")] static extern int XWithdrawWindow(IntPtr display, IntPtr window, int screen);
    [DllImport("libX11.so.6")] static extern int XChangeWindowAttributes(IntPtr display, IntPtr window, UIntPtr which, ref WindowAttributes a);
    [DllImport("libX11.so.6")] static extern int XQueryPointer(IntPtr display, IntPtr window, out IntPtr root, out IntPtr child, out int rootX, out int rootY, out int winX, out int winY, out uint mask);
}
