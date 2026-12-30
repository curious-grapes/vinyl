using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Vinyl.UI;

/// <summary>Where the window is. The full window and the mini player each have a place of their own, so moving one never moves the other.</summary>
public sealed class Placement
{
    readonly MainWindow win; readonly AppState s;
    /// <summary>The full window when it is neither maximized nor mini.</summary>
    public PixelPoint? Pos { get; private set; }
    public Size Size { get; private set; }
    public bool Maximized { get; private set; }
    bool mini;

    public Placement(MainWindow win, AppState s)
    {
        this.win = win; this.s = s;
        Size = new Size(s.S.WinW, s.S.WinH); Maximized = s.S.Maximized;
        if (s.S.WinX != int.MinValue) Pos = new PixelPoint(s.S.WinX, s.S.WinY);
        win.PositionChanged += (_, _) => Later();
        win.SizeChanged += (_, _) => Later();
        win.PropertyChanged += (_, e) => { if (e.Property == Window.WindowStateProperty) Later(); };
    }

    // Windows moves the window first and says "maximized" after that, so wait until both are known
    bool queued;
    void Later()
    {
        if (queued) return;
        queued = true;
        Dispatcher.UIThread.Post(() => { queued = false; Note(); }, DispatcherPriority.Background);
    }
    void Note()
    {
        if (mini || s.Mini || !win.IsVisible || win.WindowState == WindowState.Minimized) return;
        Maximized = win.WindowState == WindowState.Maximized;
        if (win.WindowState != WindowState.Normal) return;
        Pos = win.Position; Size = new Size(win.Width, win.Height);
    }

    public void Fit(bool toMini, bool art)
    {
        if (toMini)
        {
            if (!mini)
            {
                if (win.WindowState == WindowState.Normal && win.IsVisible) { Pos = win.Position; Size = new Size(win.Width, win.Height); Maximized = false; }
                else if (win.WindowState == WindowState.Maximized) Maximized = true;
                mini = true;
                if (win.WindowState != WindowState.Normal) win.WindowState = WindowState.Normal;
                win.MinWidth = 0; win.MinHeight = 0;
                Go(s.S.MiniX == int.MinValue ? null : new PixelPoint(s.S.MiniX, s.S.MiniY), 380);
            }
            win.Width = 380; win.Height = art ? 420 : 236;
        }
        else
        {
            if (mini) { s.S.MiniX = win.Position.X; s.S.MiniY = win.Position.Y; }
            Go(Pos, Size.Width);
            win.MinWidth = 960; win.MinHeight = 540;
            win.Width = Math.Max(960, Size.Width); win.Height = Math.Max(540, Size.Height);
            mini = false;
            if (Maximized) win.WindowState = WindowState.Maximized;
        }
    }

    void Go(PixelPoint? p, double width) { if (p is { } at && OnScreen(at, width)) win.Position = at; }

    /// <summary>False when the place was on a screen that is gone.</summary>
    public bool OnScreen(PixelPoint p, double width)
    {
        try
        {
            var all = win.Screens.All;
            return all.Count == 0 || all.Any(x => x.WorkingArea.Intersect(new PixelRect(p.X + 40, p.Y, Math.Max(80, (int)(width * x.Scaling) - 80), 40)) is { Width: > 40, Height: > 10 });
        }
        catch { return true; }
    }

    /// <summary>For the start: puts the window where it was last time.</summary>
    public void Restore()
    {
        if (Pos is { } p && OnScreen(p, Size.Width)) win.Position = p;
        else if (Pos != null) win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (!Maximized) return;
        // the first frame is drawn for the whole screen, not for the size the window goes back to
        try { if (((Pos is { } q ? win.Screens.ScreenFromPoint(q) : null) ?? win.Screens.Primary) is { } sc && !s.Mini) { s.W = sc.WorkingArea.Width / sc.Scaling; s.H = sc.WorkingArea.Height / sc.Scaling; s.Touch(); s.FlushNow(); } } catch { }
        win.WindowState = WindowState.Maximized;
    }

    public void Save()
    {
        if (mini) { s.S.MiniX = win.Position.X; s.S.MiniY = win.Position.Y; }
        else Note();
        s.S.WinW = Size.Width; s.S.WinH = Size.Height;
        if (Pos is { } p) { s.S.WinX = p.X; s.S.WinY = p.Y; }
        s.S.Maximized = Maximized;
    }
}
