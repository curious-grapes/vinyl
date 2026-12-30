using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The track-change banner: a click-through strip across the top of the screen
/// the main window is on, shown for 3 s when a song starts. Full (116 px) or compact (56 px).
/// On Linux clicks don't go through, but it leaves as soon as the pointer reaches it.</summary>
public sealed class BannerWindow : Window
{
    const double ShowSeconds = 3;
    double animMs = 220;
    readonly AppState s;
    readonly Window owner;
    readonly Border slide = new();
    Border? progress;
    double progressWidth;
    DispatcherTimer? anim, hold, watch;
    DateTime animStart;
    /// <summary>Where the pointer is on the screen (replaced in tests).</summary>
    public Func<PixelPoint?> PointerAt { get; init; } = Native.Cursor;
    bool showing;

    /// <param name="feels">The pointer reaches the banner itself instead of what is under it. On Linux, where a click-through window can't always find out where the pointer is.</param>
    public BannerWindow(AppState s, Window owner, bool? feels = null)
    {
        this.s = s; this.owner = owner;
        SystemDecorations = SystemDecorations.None;
        Topmost = true; ShowActivated = false; ShowInTaskbar = false; CanResize = false;
        Focusable = false; IsHitTestVisible = feels ?? OperatingSystem.IsLinux();
        PointerEntered += (_, _) => { if (!Leaving) Leave(100); };
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        FontFamily = Ui.Font;
        Title = "Vinyl banner";
        slide.RenderTransform = new TranslateTransform();
        Content = slide;
        if (OperatingSystem.IsWindows())
            Win32Properties.AddWindowStylesCallback(this, (style, ex) => (style, ex | Native.ClickThrough));
        Opened += (_, _) => Native.MakeClickThrough(this);
        if (OperatingSystem.IsLinux()) Linux.Unmanaged(this);
        s.PosChanged += UpdateProgress;
    }

    /// <summary>Shows the banner for the current song (restarts the 3 s if it is already up).</summary>
    public void Flash()
    {
        var t = s.P.Cur;
        if (t == null) return;
        var full = s.S.BannerStyle != "compact";
        var h = full ? 116 : 56;
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        if (screen == null) return;
        var scale = screen.Scaling;
        var w = screen.Bounds.Width / scale;
        // the pointer is already up there: don't get in the way
        if (PointerAt() is { } at && new PixelRect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, (int)(h * scale)).Contains(at)) { if (showing) Leave(); return; }
        slide.Child = Build(s, full, w, out progress, out progressWidth);
        UpdateProgress();
        Width = w; Height = h;
        Position = new PixelPoint(screen.Bounds.X, screen.Bounds.Y);
        if (!showing || Leaving)
        {
            showing = true; animMs = 220;
            Animate(true);
            if (!IsVisible) Show();
            Linux.Raise(this);
        }
        hold?.Stop();
        hold = new DispatcherTimer(TimeSpan.FromSeconds(ShowSeconds), DispatcherPriority.Background, (_, _) => Leave());
        hold.Start();
        // clicks go through the banner, so it gets no pointer events: look where the pointer is instead
        watch ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Input, (_, _) => { if (showing && PointerAt() is { } c && IsUnder(c)) Leave(100); });
        watch.Start();
    }

    /// <summary>Is this screen point on the banner?</summary>
    public bool IsUnder(PixelPoint c) => new PixelRect(Position, PixelSize.FromSize(new Size(Width, Height), RenderScaling)).Contains(c);

    /// <summary>Slides away: after its time, or at once when the pointer reaches it.</summary>
    public void Leave(double ms = 220)
    {
        hold?.Stop(); watch?.Stop();
        if (!showing) return;
        animMs = ms; Animate(false);
    }
    public bool Leaving => showing && watch is { IsEnabled: false };

    /// <summary>Slides down and fades in (or back up and out), ~60 fps for 220 ms.</summary>
    void Animate(bool enter)
    {
        anim?.Stop();
        animStart = DateTime.Now;
        var tr = (TranslateTransform)slide.RenderTransform!;
        var h = Height;
        void Step()
        {
            var p = Math.Clamp((DateTime.Now - animStart).TotalMilliseconds / animMs, 0, 1);
            var e = 1 - Math.Pow(1 - p, 3); // ease out
            var v = enter ? e : 1 - e;
            tr.Y = -h * (1 - v) * 0.6;
            slide.Opacity = v;
            if (p >= 1)
            {
                anim!.Stop();
                if (!enter) { showing = false; Hide(); }
            }
        }
        anim = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Step());
        Step();
        anim.Start();
    }

    void UpdateProgress()
    {
        if (progress == null || !showing && !IsVisible) return;
        var t = s.P.Cur;
        var f = t != null && t.Seconds > 0 ? Math.Clamp(s.P.Pos / t.Seconds, 0, 1) : 0;
        progress.Width = Math.Max(progressWidth * 0.01, progressWidth * f);
    }

    // ------------------------------------------------------------ content

    /// <summary>The banner's content for the current song (public so a test can render it).</summary>
    public static Control Build(AppState s, bool full, double width, out Border progressFill, out double progressWidth)
    {
        using var _ = C.AlwaysDark();
        var t = s.P.Cur!;
        var p = s.P;
        progressWidth = width;
        var bg = Ui.B("rgba(0,0,0,0.7)");
        var album = t.Album?.Name ?? (t.AlbumName.Length > 0 ? t.AlbumName : "");
        var year = t.Album?.Year > 0 ? t.Album.Year : t.Year;
        progressFill = new Border { Height = 3, Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Left, Width = width * 0.01 };
        if (!full)
        {
            var line = string.Join(", ", new[] { t.Artist, album }.Where(x => x.Length > 0));
            var row = Ui.Row(12, Ui.Cover(t, 36, 4),
                Ui.T(t.Title, 18, "#FFFFFF", FontWeight.SemiBold),
                line.Length > 0 ? Ui.T(line, 16, C.Dim2) : null);
            row.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Height = 56, Background = bg, Padding = new Thickness(32, 0), Child = row };
        }

        var sub = string.Join(", ", new[] { t.Artist, album, year > 0 ? year.ToString() : "" }.Where(x => x.Length > 0));
        var title = new TextBlock { Text = t.Title, FontFamily = Ui.HeadFont, FontSize = 32, FontWeight = FontWeight.Bold, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis };
        var mid = Ui.Col(3, title, Ui.T(sub, 16, C.Dim2));
        mid.VerticalAlignment = VerticalAlignment.Center;

        var (n, of) = TrackPlace(p, t);
        var meta = Ui.Col(6);
        meta.HorizontalAlignment = HorizontalAlignment.Right; meta.VerticalAlignment = VerticalAlignment.Center;
        meta.Children.Add(Ui.T((of > 0 ? "Track " + n + " of " + of + ", " : "") + Fmt.Time(t.Seconds), 14, C.Dim2).HA(HorizontalAlignment.Right));
        meta.Children.Add(new Border
        {
            BorderBrush = Ui.B("rgba(255,255,255,0.45)"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(6, 2),
            HorizontalAlignment = HorizontalAlignment.Right, Child = Ui.T(FormatBadge(t), 12, C.Dim2, FontWeight.SemiBold),
        });
        var next = p.NextUp();
        if (next != null && next != t) meta.Children.Add(Ui.T("Next: " + next.Title, 14, C.Dim2).HA(HorizontalAlignment.Right));

        var row2 = Ui.HGrid("Auto,*,Auto", 24, Ui.Cover(t, 80, 6), mid, meta);
        var track = new Border { Height = 3, Background = Ui.B("rgba(255,255,255,0.15)"), VerticalAlignment = VerticalAlignment.Bottom, Child = progressFill };
        var g = new Grid { Height = 116, Background = bg };
        g.Children.Add(new Border { Padding = new Thickness(48, 0), Child = row2 });
        g.Children.Add(track);
        return g;
    }

    /// <summary>"Track n of N": the place in its album, else in what is playing.</summary>
    static (int n, int of) TrackPlace(Player p, Track t)
    {
        if (t.Album != null) { var i = t.Album.Tracks.IndexOf(t); if (i >= 0) return (t.TrackNo > 0 ? t.TrackNo : i + 1, t.Album.Tracks.Count); }
        var k = p.Ctx.Refs.IndexOf(t);
        return k >= 0 ? (k + 1, p.Ctx.Refs.Count) : (0, 0);
    }

    /// <summary>"FLAC 16/44.1", "MP3".</summary>
    public static string FormatBadge(Track t)
    {
        var f = t.Format.Length > 0 ? t.Format : "AUDIO";
        if (t.BitDepth > 0 && t.SampleRate > 0) f += " " + t.BitDepth + "/" + (t.SampleRate / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        else if (t.SampleRate > 0) f += " " + (t.SampleRate / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " kHz";
        return f;
    }

    // ------------------------------------------------------------ Windows: click-through, never activated

    static class Native
    {
        const int GWL_EXSTYLE = -20;
        const uint WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000, WS_EX_TOOLWINDOW = 0x80;
        const uint LWA_ALPHA = 0x2;
        public const uint ClickThrough = WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;

        // not the ...Ptr ones: 32-bit Windows doesn't have them
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern uint GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern uint SetWindowLong(IntPtr h, int i, uint v);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        public static PixelPoint? Cursor() => OperatingSystem.IsLinux() ? Linux.Pointer() : OperatingSystem.IsWindows() && GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : null;
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);

        public static void MakeClickThrough(Window w)
        {
            if (!OperatingSystem.IsWindows()) return;
            try
            {
                var h = w.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
                if (h == IntPtr.Zero) return;
                SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | ClickThrough);
                // a layered window stays invisible until its attributes are set; full alpha keeps Avalonia's own per-pixel transparency
                SetLayeredWindowAttributes(h, 0, 255, LWA_ALPHA);
            }
            catch { }
        }
    }
}
