using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Pieces shared by the pages: song rows, the page head with a big cover, the ⋯ button, reveal animation.</summary>
public static class Parts
{
    /// <summary>Three bouncing bars for the playing row (they settle low while paused).</summary>
    public static Control Bars(bool playing, string? color = null) => new BarsView(playing, Ui.B(color ?? C.Accent)) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };

    /// <summary>Height of a song row, for lists that must know it before the row exists.</summary>
    public static double RowHeight(string? sub, bool cover, double vpad) => Math.Max(Math.Max(sub is { Length: > 0 } ? 36 : 20, cover ? 36 : 0) + 2 * vpad, 31);

    /// <summary>A song row: number (bars while playing), title with an optional second line, heart and add on hover, time.</summary>
    public static Control SongRow(AppState s, Track t, int no, List<Track>? list, string? sub = null, bool cover = false, Control? chip = null, double vpad = 8, Action? play_ = null, FolderNode? inList = null)
    {
        var on = s.P.Cur == t; var picked = s.Picked.Contains(t);
        Control n = on ? Bars(s.P.Playing) : Ui.T(no.ToString(), 13, C.Dim).Tnum();
        n.HorizontalAlignment = HorizontalAlignment.Right; n.VerticalAlignment = VerticalAlignment.Center;
        var title = Ui.TI(t.Title, 14, on ? FontWeight.SemiBold : FontWeight.Normal);
        Control text = sub is { Length: > 0 } ? Ui.Col(0, title, Ui.T(sub, 12.5, C.Dim)) : title;
        var time = Ui.T(Fmt.Time(t.Seconds), 13, C.Dim, trim: false).Tnum(); time.TextAlignment = TextAlignment.Right; time.Width = 40;
        var inner = Ui.HGrid("24,Auto,*,Auto,72,Auto", 0, n, cover ? Ui.Cover(t, 36, 4).M(14, 0, 0, 0) : Ui.Gap(0), text.M(14, 0, 12, 0), chip, null, time);
        var play = Ui.Btn(inner, () => s.ClickSong(t, list, play_), null, 6, new Thickness(8, vpad, 12, vpad), on ? C.Accent : C.Text).Name(t.Missing ? t.Title + " (file missing)" : "Play " + t.Title);
        play.HorizontalAlignment = HorizontalAlignment.Stretch;

        var fv = s.P.IsFav(t);
        var heart = Ui.Btn(Ui.Center(Ui.Heart(fv, 16, C.Dim)), () => s.ToggleFav(t), null, 6, null, null, fv ? "heart" : "heart add").W(30).Hgt(30).Name((fv ? "Remove " : "Add ") + t.Title + (fv ? " from" : " to") + " Favourites");
        var add = Ui.IconBtn("add", 30, 16, () => s.P.Enqueue(new[] { t }, false, t.Title), C.Dim, null, 6, "ghost add", "Add to Up Next", 1.8).Name("Add " + t.Title + " to Up Next");
        var tools = Ui.Row(2, add, heart).HA(HorizontalAlignment.Right).VA(VerticalAlignment.Center).M(0, 0, 58, 0);
        var row = new Border { CornerRadius = new CornerRadius(6), Child = new Panel { Children = { play, tools } } }.Cls("trow row");
        if (picked) row.Background = Ui.B(C.Sel);
        if (t.Missing) row.Opacity = 0.45;
        return row.OnContext(p => s.OpenMenu(Menus.Song(s, t, inList: inList), p, 400));
    }

    /// <summary>Opens a menu under the button.</summary>
    public static Button More(AppState s, Func<MenuSpec> menu, string name, double size = 34)
    {
        Button? b = null;
        b = Ui.IconBtn("dots", size, 18, () =>
        {
            var top = TopLevel.GetTopLevel(b!); var at = top == null ? null : b!.TranslatePoint(new Point(0, b!.Bounds.Height + 4), top);
            s.OpenMenu(menu(), at ?? new Point(300, 200), 360);
        }, C.Dim2, null, 6, "ghost", "More", 2.6).Name(name);
        return b;
    }

    /// <summary>Big cover, title and the play buttons.</summary>
    public static Control Head(AppState s, Control art, Control? crumbs, string title, string meta, params Control?[] buttons)
    {
        var cmp = s.Compact;
        var h = new TextBlock { Text = title, FontSize = cmp ? 20 : 26, FontWeight = FontWeight.Bold, Foreground = Ui.B(C.Text), TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis };
        var row = Ui.Wrap(8, 8, buttons);
        var info = Ui.Col(3, crumbs, h, Ui.T(meta, 13.5, C.Dim, wrap: true), row.M(0, cmp ? 6 : 12, 0, 0));
        info.VerticalAlignment = VerticalAlignment.Bottom;
        art.VerticalAlignment = VerticalAlignment.Bottom;
        return Ui.HGrid("Auto,*", cmp ? 14 : 20, art, info).M(16, cmp ? 4 : 8, 16, cmp ? 10 : 18);
    }
    public static double HeadArt(AppState s) => s.Compact ? 96 : 148;

    public static Control Shadow(Control c) => new ShadowBox(c, 26, 8, 0.42) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };

    public static Control Empty(string icon, string title, string text, Control? act = null)
        => Ui.Center(Ui.Col(6, Ui.Icon(icon, 34, C.Faint, 1.3).M(0, 0, 0, 8), Ui.T(title, 17, C.Text, FontWeight.SemiBold).HA(HorizontalAlignment.Center), Wrapped(text), act?.HA(HorizontalAlignment.Center).M(0, 10, 0, 0)));
    static TextBlock Wrapped(string t) { var x = Ui.T(t, 13.5, C.Dim, wrap: true); x.MaxWidth = 380; x.TextAlignment = TextAlignment.Center; return x; }
}

/// <summary>The bouncing bars. All of them share one slow clock: they are tiny, and drawing them at full speed kept the graphics card awake for as long as music played.</summary>
public sealed class BarsView : Control
{
    static readonly HashSet<BarsView> live = new();
    static DispatcherTimer? clock;
    static readonly System.Diagnostics.Stopwatch time = System.Diagnostics.Stopwatch.StartNew();
    readonly bool playing; readonly IBrush brush;

    public BarsView(bool playing, IBrush brush) { this.playing = playing; this.brush = brush; Width = 13; Height = 13; IsHitTestVisible = false; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!playing) return;
        live.Add(this);
        clock ??= new DispatcherTimer(TimeSpan.FromMilliseconds(70), DispatcherPriority.Background, (_, _) =>
        {
            foreach (var b in live) if (b.IsEffectivelyVisible && TopLevel.GetTopLevel(b) is Window { IsVisible: true } w && w.WindowState != WindowState.Minimized) b.InvalidateVisual();
        });
        clock.Start();
    }
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        live.Remove(this); if (live.Count == 0) clock?.Stop();
    }

    public override void Render(DrawingContext c)
    {
        var i = 0;
        foreach (var (dur, rest) in new[] { (0.9, 0.55), (0.7, 1.0), (1.1, 0.4) })
        {
            var h = 0.25;
            if (playing && Covers.Sync) h = rest;
            else if (playing)
            {
                var u = time.Elapsed.TotalSeconds / dur % 2; if (u > 1) u = 2 - u;
                double E(double x) => 0.5 - 0.5 * Math.Cos(Math.PI * x);
                h = u < 0.5 ? 0.2 + 0.8 * E(u * 2) : 1 - 0.55 * E((u - 0.5) * 2);
            }
            c.DrawRectangle(brush, null, new RoundedRect(new Rect(i++ * 5, 13 * (1 - h), 3, 13 * h), 1));
        }
    }
}
