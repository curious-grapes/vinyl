using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The albums grid. Clicking a cover opens its songs under the row, in the cover's colour.</summary>
public static class AlbumsView
{
    /// <summary>Width available to a page inside its side padding.</summary>
    public static double ContentW(AppState s) => Math.Max(300, s.MainW - 48);

    const double Gap = 20, TextH = 50;
    static AppState? lastState; static Album? lastOpen;
    /// <summary>The row that was open and the height of what was under it.</summary>
    static (int Row, double H) lastDetail = (-1, 0);
    /// <summary>For tests: how far the running animation is, 0..1.</summary>
    public static Action<double>? OnFrame;
    /// <summary>For tests: animate although covers load at once.</summary>
    public static bool Animate;

    public static Control Build(AppState s)
    {
        var albums = s.AlbumList();
        if (albums.Count == 0) return Parts.Empty("albums", "No albums yet", "Albums show up when an artist folder has album folders in it.");

        var w = ContentW(s);
        var cols = Math.Clamp((int)Math.Floor((w + Gap) / (s.Compact ? 160 : 186)), 2, 12);
        var cw = Math.Floor((w - Gap * (cols - 1)) / cols); var rowH = cw + TextH + 14;
        var list = Ui.Col(0);
        list.Margin = new Thickness(24, 4, 24, 20);
        var fresh = s.OpenAlbum != null && (lastOpen != s.OpenAlbum || lastState != s) && (!Covers.Sync || Animate);
        if (lastState != s) lastDetail = (-1, 0);
        lastOpen = s.OpenAlbum; lastState = s;
        var rows = new List<LazyRow>();
        var below = Ui.Col(0); Control? detail = null; var open = -1;
        for (int i = 0; i < albums.Count; i += cols)
        {
            var chunk = albums.GetRange(i, Math.Min(cols, albums.Count - i));
            var line = new LazyRow(rowH, () =>
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gap, VerticalAlignment = VerticalAlignment.Top };
                foreach (var al in chunk) row.Children.Add(Card(s, al, cw));
                return row;
            });
            rows.Add(line);
            (detail == null ? list : below).Children.Add(line);
            var at = s.OpenAlbum == null ? -1 : chunk.IndexOf(s.OpenAlbum);
            if (at < 0) continue;
            open = rows.Count - 1;
            detail = Detail(s, s.OpenAlbum!, at * (cw + Gap) + cw / 2, w);
            list.Children.Add(detail);
        }
        if (detail != null) list.Children.Add(below);
        var root = Ui.Scroll(list, "main");
        root.Styles.Add(CardStyles());
        var before = lastDetail;
        MainWindow.AfterRestore = () =>
        {
            lastDetail = detail == null ? (-1, 0) : (open, detail.Bounds.Height + detail.Margin.Top + detail.Margin.Bottom);
            if (fresh) Open(root, list, detail!, below, rows, open, rowH, lastDetail.H, before);
        };
        return root;
    }

    /// <summary>Opens the album under its row. The page is already laid out as it will be in the end and scrolled to where it should
    /// be; the animation only slides finished parts from where they were before. No layout runs while it plays.</summary>
    static void Open(ScrollViewer sv, Control list, Control detail, Control below, List<LazyRow> rows, int open, double rowH, double h, (int Row, double H) before)
    {
        var view = sv.Viewport.Height; var o = sv.Offset.Y;
        // where the clicked row was on the screen: another album may have been open above it
        var from = o - (before.Row >= 0 && before.Row < open ? before.H : 0);
        var y = 4 + open * rowH; var to = from; var all = rowH + h;
        // the opened row and as much of its songs as fits
        if (y < from) to = y; else if (y + all > from + view) to = Math.Min(y, y + all - view);
        sv.Offset = sv.Offset.WithY(Math.Max(0, to)); to = sv.Offset.Y;
        // rows that are on screen when it starts, though not when it ends
        for (int i = Math.Max(0, (int)(from / rowH) - 1); i < rows.Count && i * rowH < from + view + rowH; i++) rows[i].Force();

        TranslateTransform page = new(), down = new();
        list.RenderTransform = page; below.RenderTransform = down;
        void At(double k) { page.Y = (to - from) * (1 - k); down.Y = -h * (1 - k); detail.Clip = new RectangleGeometry(new Rect(-40, -10, detail.Bounds.Width + 80, 10 + detail.Bounds.Height * k + (k < 1 ? 0 : 30))); } // a new one each time: a change inside it isn't drawn
        At(0);
        var t0 = DateTime.MinValue; var last = t0;
        void Step(TimeSpan _)
        {
            if (TopLevel.GetTopLevel(sv) is not { } top) return;
            if (t0 == DateTime.MinValue) t0 = DateTime.UtcNow; else Log.Frame("opening an album", (DateTime.UtcNow - last).TotalMilliseconds); // the first frame is the slow one: the clock starts with it
            last = DateTime.UtcNow;
            var t = Math.Min(1, (DateTime.UtcNow - t0).TotalSeconds / 0.3); var k = 1 - Math.Pow(1 - t, 3);
            At(k); OnFrame?.Invoke(k);
            if (t < 1) { top.RequestAnimationFrame(Step); return; }
            list.RenderTransform = null; below.RenderTransform = null; detail.Clip = null;
        }
        Dispatcher.UIThread.Post(() => { if (TopLevel.GetTopLevel(sv) is { } top) top.RequestAnimationFrame(Step); else { list.RenderTransform = null; below.RenderTransform = null; detail.Clip = null; } }, DispatcherPriority.Loaded);
    }

    // ------------------------------------------------------------ cards

    static Control Card(AppState s, Album al, double cw)
    {
        var open = s.OpenAlbum == al; var playing = s.P.Cur?.Album == al;
        var art = new ShadowBox(Ui.Cover(al, cw, 6), 18, 5, 0.42) { Width = cw, Height = cw }.Cls("art");
        art.Transitions = new Transitions { new TransformOperationsTransition { Property = Visual.RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(180), Easing = new CubicEaseOut() } };
        var name = Ui.Row(6, playing ? Parts.Bars(s.P.Playing) : null, Ui.T(al.Name, 14, playing ? C.Accent : C.Text, FontWeight.SemiBold));
        ((TextBlock)name.Children[^1]).MaxWidth = cw - (playing ? 20 : 0);
        var text = Ui.Col(0, name, Ui.T(al.Artist, 13, C.Dim)); text.Width = cw;
        var b = Ui.Btn(Ui.Col(8, art, text), () => { s.OpenAlbum = open ? null : al; s.Touch(); }, cls: "card", radius: 6);
        b.VerticalAlignment = VerticalAlignment.Top; b.ClipToBounds = false;
        b.TemplateApplied += (_, e) => { if (e.NameScope.Find<Avalonia.Controls.Presenters.ContentPresenter>("PART_ContentPresenter") is { } cp) cp.ClipToBounds = false; };
        b.Name(al.Name + " by " + al.Artist);
        var play = Ui.Btn(Ui.Center(Ui.Icon("playfill", 18, null, 0, fill: true)), () => s.P.PlayCtx(al.Name, al.Tracks.ToList(), 0, false, "album"), C.Accent, 20, null, C.AccentText, "primary add", "Play").W(40).Hgt(40).Name("Play album " + al.Name);
        play.HorizontalAlignment = HorizontalAlignment.Right; play.VerticalAlignment = VerticalAlignment.Top; play.Margin = new Thickness(0, cw - 50, 10, 0);
        play.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) } };
        return new Panel { Children = { b, play } }.Cls("trow").OnContext(p => s.OpenMenu(Menus.Album(s, al), p, 360));
    }

    static Styles CardStyles()
    {
        var st = new Styles();
        Style Sty(Func<Selector?, Selector> sel, params (AvaloniaProperty p, object v)[] set)
        {
            var x = new Style(sel);
            foreach (var (p, v) in set) x.Setters.Add(new Setter(p, v));
            return x;
        }
        st.Add(Sty(x => x!.OfType<ShadowBox>().Class("art"), (Visual.RenderTransformProperty, TransformOperations.Parse("scale(1)"))));
        st.Add(Sty(x => x!.OfType<ShadowBox>().Class("art").Class("hov"), (Visual.RenderTransformProperty, TransformOperations.Parse("scale(1.02)"))));
        st.Add(Sty(x => x!.OfType<Button>().Class("card").Class(":pressed"), (Visual.RenderTransformProperty, TransformOperations.Parse("scale(1)"))));
        return st;
    }

    // ------------------------------------------------------------ the opened album

    static Control Detail(AppState s, Album al, double caretX, double w)
    {
        var hsl = Ui.Col(Palette.Of(al.Tracks.FirstOrDefault())?.Accent ?? al.Color).ToHsl();
        var bg = new SolidColorBrush(HslColor.FromHsl(hsl.H, Math.Min(hsl.S * 0.6, 0.36), C.Light ? 0.86 : 0.21).ToRgb());
        var tracks = al.Tracks.ToList(); var artSz = s.Compact ? 130 : 200; double pad = s.Compact ? 16 : 24;

        var artist = Ui.Btn(Ui.TI(al.Artist + (al.Year > 0 ? ", " + al.Year : ""), 14), () => s.GoAlbumInFolders(al), fg: C.Dim2, radius: 0, tip: "Show in Folders").HA(HorizontalAlignment.Left);
        var titles = Ui.Col(1, Ui.H(al.Name, 24), artist);
        var bar = Ui.Row(6,
            Ui.Primary("Play", () => s.P.PlayCtx(al.Name, tracks, 0, false, "album"), "play").Name("Play"),
            Ui.Secondary("Shuffle", () => s.P.PlayCtx(al.Name, tracks, 0, true), "shuffle").Name("Shuffle " + al.Name),
            Parts.More(s, () => Menus.Album(s, al), "More for " + al.Name),
            Ui.IconBtn("close", 34, 15, () => { s.OpenAlbum = null; s.Touch(); }, C.Dim2, null, 6, "ghost", "Close").Name("Close"));
        var head = Ui.HGrid("*,Auto", 12, titles, bar); foreach (var k in head.Children) k.VerticalAlignment = VerticalAlignment.Top;

        // one or two columns, filled top to bottom
        var tcols = tracks.Count > 6 && w - artSz > 640 ? 2 : 1; var per = (int)Math.Ceiling(tracks.Count / (double)tcols);
        var grid = new Grid { ColumnSpacing = 16, Margin = new Thickness(-8, 0, -8, 0) };
        for (int c = 0; c < tcols; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            var part = tracks.Skip(c * per).Take(per).ToList(); var first = c * per;
            string? Other(Track t) => string.Equals(t.Artist, al.Artist, StringComparison.OrdinalIgnoreCase) ? null : t.Artist;
            var col = new VirtualRows(part.Select(t => Parts.RowHeight(Other(t), false, 6)).ToList(), k => Parts.SongRow(s, part[k], first + k + 1, tracks, Other(part[k]), vpad: 6)) { VerticalAlignment = VerticalAlignment.Top };
            Grid.SetColumn(col, c); grid.Children.Add(col);
        }
        var right = Ui.Col(12, head, grid, Ui.T(Menus.Songs(tracks.Count) + ", " + Math.Round(al.TotalSeconds / 60) + " min", 13, C.Dim));
        Control inner = w > 620 ? Ui.HGrid("Auto,*", pad, Parts.Shadow(Ui.Cover(al, artSz, 6)), right) : right;
        if (inner is Grid g) foreach (var k in g.Children) k.VerticalAlignment = VerticalAlignment.Top;
        var caret = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("M0 9L10 0L20 9z"), Fill = bg, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(caretX - 10, 0, 0, 0) };
        return Ui.Col(0, caret, new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(pad), Background = bg, Child = inner }).M(0, -9, 0, 22);
    }
}
