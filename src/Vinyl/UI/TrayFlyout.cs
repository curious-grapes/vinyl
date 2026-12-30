using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The tray hover strip: cover, title, artist, previous / play-pause / next, heart, position / length.
/// A small borderless topmost window placed next to the tray icon. It stays while the pointer is over the icon or
/// the strip (checked by polling the cursor) and goes away shortly after it leaves both.</summary>
public sealed class TrayFlyout : Window
{
    const double W = 340, Hgt = 96;
    static readonly TimeSpan Grace = TimeSpan.FromMilliseconds(400);
    readonly AppState s;
    readonly Window main;
    readonly DispatcherTimer poll;
    PixelRect icon;
    Func<PixelPoint>? cursor;
    DateTime lastInside;
    TextBlock? time;
    Border? fill;

    public TrayFlyout(AppState s, Window main)
    {
        this.s = s; this.main = main;
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowActivated = false; ShowInTaskbar = false; CanResize = false;
        Width = W; Height = Hgt;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        FontFamily = Ui.Font; FontSize = 14; Foreground = Ui.B(C.Text);
        Title = "Vinyl";
        if (OperatingSystem.IsWindows())
            Win32Properties.AddWindowStylesCallback(this, (style, ex) => (style, ex | 0x80u /* WS_EX_TOOLWINDOW */ | 0x8000000u /* WS_EX_NOACTIVATE */));
        poll = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, (_, _) => Poll());
        s.Changed += () => { if (IsVisible) Refresh(); };
        s.PosChanged += () => { if (IsVisible) UpdatePos(); };
    }

    /// <summary>Shows the strip beside the icon (pixel rect on screen).</summary>
    public void ShowNear(PixelRect iconRect, Func<PixelPoint> getCursor)
    {
        icon = iconRect; cursor = getCursor; lastInside = DateTime.Now;
        if (s.P.Cur == null && s.Lib.Tracks.Count == 0) return;
        Refresh();
        Place();
        if (!IsVisible) Show();
        poll.Start();
    }

    /// <summary>The shell says the pointer left the icon: the poll decides when to hide (the pointer may be on its way to the strip).</summary>
    public void IconLeft() { if (IsVisible) lastInside = DateTime.Now; }

    public void HideNow()
    {
        poll.Stop();
        if (IsVisible) Hide();
    }

    void Poll()
    {
        if (cursor == null) { HideNow(); return; }
        var c = cursor();
        var scale = Screens.ScreenFromPoint(c)?.Scaling ?? 1;
        var me = new PixelRect(Position, new PixelSize((int)(W * scale), (int)(Hgt * scale)));
        if (Grow(me, (int)(6 * scale)).Contains(c) || Grow(icon, 2).Contains(c)) lastInside = DateTime.Now;
        else if (DateTime.Now - lastInside > Grace) HideNow();
    }

    internal static PixelRect Grow(PixelRect r, int d) => new(r.X - d, r.Y - d, r.Width + 2 * d, r.Height + 2 * d);

    /// <summary>Above a bottom taskbar, below a top one, beside a side one; kept inside the work area.</summary>
    void Place()
    {
        var center = new PixelPoint(icon.X + icon.Width / 2, icon.Y + icon.Height / 2);
        var screen = main.Screens.ScreenFromPoint(center) ?? main.Screens.Primary;
        if (screen == null) return;
        var sc = screen.Scaling;
        int w = (int)(W * sc), h = (int)(Hgt * sc), gap = (int)(8 * sc);
        var wa = screen.WorkingArea;
        int x, y;
        if (icon.Y >= wa.Bottom - 1) { x = center.X - w / 2; y = wa.Bottom - h - gap; }
        else if (icon.Bottom <= wa.Y + 1) { x = center.X - w / 2; y = wa.Y + gap; }
        else if (icon.X >= wa.Right - 1) { x = wa.Right - w - gap; y = center.Y - h / 2; }
        else if (icon.Right <= wa.X + 1) { x = wa.X + gap; y = center.Y - h / 2; }
        else { x = center.X - w / 2; y = icon.Y - h - gap; } // e.g. in the overflow panel
        x = Math.Clamp(x, wa.X + gap, Math.Max(wa.X + gap, wa.Right - w - gap));
        y = Math.Clamp(y, wa.Y + gap, Math.Max(wa.Y + gap, wa.Bottom - h - gap));
        Position = new PixelPoint(x, y);
    }

    void Refresh() => Content = Build(s, out time, out fill);

    void UpdatePos()
    {
        var t = s.P.Cur;
        if (time != null) time.Text = Fmt.Time(s.P.Pos) + " / " + Fmt.Time(t?.Seconds ?? 0);
        if (fill != null) fill.Width = ((fill.Parent as Control)?.Bounds.Width ?? 0) * (t != null && t.Seconds > 0 ? Math.Clamp(s.P.Pos / t.Seconds, 0, 1) : 0);
    }

    // the space between Next and the heart is ~98 px; the bar sits on the buttons' line, so it must fit in it
    const double Bar = 88;

    /// <summary>The strip's content (public so a test can render it).</summary>
    public static Control Build(AppState s, out TextBlock time, out Border fill)
    {
        var p = s.P; var t = p.Cur;
        var cover = Ui.Cover(t, 64, 6);
        var title = Ui.T(t?.Title ?? "Nothing playing", 14, C.Text, FontWeight.SemiBold);
        var artist = Ui.T(t?.Artist ?? "", 12, C.Dim);

        Button Tr(string icon, string name, Action go, double size = 30, double iconSize = 16)
            => Ui.IconBtn(icon, size, iconSize, go, C.Dim2, null, 6, "ghost", name).Name(name);
        var play = Ui.Btn(Ui.Center(Ui.Icon(p.Playing ? "pause" : "playfill", 14, null, 0, fill: true)), () => p.TogglePlay(), C.Accent, 15, null, C.AccentText, "primary")
            .Name(p.Playing ? "Pause" : "Play").W(30).Hgt(30);
        var heart = Ui.Btn(Ui.Center(Ui.Heart(p.IsFav(t), 16)), () => { if (t != null) s.ToggleFav(t); }, null, 6, null, null, "heart", p.IsFav(t) ? "Remove from Favourites" : "Add to Favourites")
            .Name("Favourite").W(30).Hgt(30);

        fill = new Border { Height = 3, CornerRadius = new CornerRadius(2), Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Left, Width = Bar * (t != null && t.Seconds > 0 ? Math.Clamp(p.Pos / t.Seconds, 0, 1) : 0) };
        var bar = new Border { Width = Bar, Height = 3, CornerRadius = new CornerRadius(2), Background = Ui.B(C.Edge), Child = fill, VerticalAlignment = VerticalAlignment.Center };
        time = Ui.T(Fmt.Time(p.Pos) + " / " + Fmt.Time(t?.Seconds ?? 0), 11, C.Faint);

        // the bar sits on the buttons' centre line and fills the space up to the heart; the time sits on the artist line
        bar.Width = double.NaN; bar.HorizontalAlignment = HorizontalAlignment.Stretch; bar.Margin = new Thickness(6, 0, 4, 0);
        fill.Width = 0;
        var fillRef = fill; var frac = t != null && t.Seconds > 0 ? Math.Clamp(p.Pos / t.Seconds, 0, 1) : 0;
        bar.SizeChanged += (_, e) => fillRef.Width = e.NewSize.Width * frac;
        time.VerticalAlignment = VerticalAlignment.Center;
        var controls = Ui.HGrid("Auto,Auto,Auto,*,Auto", 4, Tr("prev", "Previous", () => p.Prev()), play, Tr("nexttrack", "Next", () => p.Next()), bar, heart);
        var artistRow = Ui.HGrid("*,Auto", 8, artist, time);
        var right = Ui.Col(2, title, artistRow, controls.M(0, 4, 0, 0));
        return new Border
        {
            Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12), Child = Ui.HGrid("Auto,*", 12, cover.VA(VerticalAlignment.Center), right),
        };
    }
}
