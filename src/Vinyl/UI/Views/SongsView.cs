using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Songs, Favourites, Recently added and Most played: a sortable table with movable optional columns. The rows are virtualized.</summary>
public static class SongsView
{
    sealed record Row(int No, Track T);

    /// <summary>Everything a row or the header needs, computed once per build.</summary>
    sealed class Ctx
    {
        public required AppState S;
        public required bool Own;
        public required string SortKey;
        public required int SortDir;
        public required List<string> Shown;
        public required string Defs;
        public required Track? Cur;
        public required List<Track> Rows;
    }

    public static Control Build(AppState s)
    {
        var own = s.View != "songs"; // Favourites, Recently added and Most played have an order of their own
        var (sk, sd) = s.SortOf(s.View);
        var rows = own ? s.ListRows() : SortedLibrary(s, sk, sd);
        if (rows.Count == 0) return s.View switch
        {
            "favs" => Parts.Empty("heart", "No favourites yet", "Click the heart next to any song and it shows up here. Favourites are saved with your music folder, so they follow it to other computers."),
            "most" => Parts.Empty("chart", "Nothing played to the end yet", "Songs you play to the end are counted here."),
            _ => Parts.Empty("songs", "No songs yet", s.Scanning ? "Still looking through " + s.LibraryRoot : "Vinyl looks for music in " + s.LibraryRoot + ".", s.Scanning ? null : Ui.Primary("Open Settings", s.ToggleSettings)),
        };
        var shown = s.S.ColOrder.Where(k => Menus.ColDef.ContainsKey(k) && (k == "time" || (s.S.Cols.TryGetValue(k, out var on) && on))).ToList();
        var c = new Ctx
        {
            S = s, Own = own, SortKey = sk, SortDir = sd, Shown = shown, Cur = s.P.Cur, Rows = rows,
            Defs = "40,2.4*" + string.Concat(shown.Select(k => "," + Menus.ColDef[k].Width)),
        };

        var list = new VirtualRows(rows.Count, 46, i => RowView(c, new Row(i + 1, rows[i]))) { Margin = new Thickness(14, 2, 14, 24) };
        var sv = new ScrollViewer
        {
            Content = list, Tag = "sr:main",
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };

        var dock = new DockPanel { LastChildFill = true };
        dock.Children.Add(Head(c).M(14, 0, 14, 0).Dock(Avalonia.Controls.Dock.Top));
        dock.Children.Add(sv);
        Control root = dock;
        root.Styles.Add(RowStyles());
        return root;
    }

    // ------------------------------------------------------------ data

    static (object? lib, string key, List<Track> rows)? cache;

    /// <summary>The whole library sorted; cached because a real library can hold 20 000 songs and the window rebuilds often.</summary>
    static List<Track> SortedLibrary(AppState s, string sk, int sd)
    {
        var key = sk + "|" + sd + "|" + s.Lib.Tracks.Count + "|" + (sk == "fav" ? string.Join("\n", s.P.Data.Favs) : "") + "|" + (sk == "plays" ? s.P.Data.Plays.Values.Sum() : 0);
        if (cache is { } k && ReferenceEquals(k.lib, s.Lib) && k.key == key) return k.rows;
        var rows = s.SortRows(s.Lib.Tracks.ToList(), sk, sd);
        cache = (s.Lib, key, rows);
        return rows;
    }

    // ------------------------------------------------------------ styles

    /// <summary>Row backgrounds: transparent (so the whole row takes clicks), accent when playing, hover over both.</summary>
    static Styles RowStyles()
    {
        var st = new Styles();
        Style Sty(Func<Selector?, Selector> sel, string bg) => new(sel) { Setters = { new Setter(Border.BackgroundProperty, Ui.B(bg)) } };
        st.Add(Sty(x => x!.OfType<Border>().Class("srow"), "#00000000"));
        st.Add(Sty(x => x!.OfType<Border>().Class("srow").Class("on"), "#00000000"));
        st.Add(Sty(x => x!.OfType<Border>().Class("srow").Class(":pointerover"), C.Hover));
        st.Add(Sty(x => x!.OfType<Border>().Class("srow").Class("picked"), C.Sel));
        return st;
    }

    // ------------------------------------------------------------ header

    static TextBlock Num(string text, string color, FontWeight w, double size = 13)
    {
        var t = Ui.T(text, size, color, w);
        t.TextAlignment = TextAlignment.Right;
        t.FontFeatures = new FontFeatureCollection { FontFeature.Parse("tnum") };
        return t;
    }

    /// <summary>The column header: click to sort, drag a column to move it, right-click for the column menu.</summary>
    static Control Head(Ctx c)
    {
        var s = c.S;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(c.Defs), ColumnSpacing = 12 };
        var heads = new List<(string Name, string? Key)> { ("#", c.Own ? "order" : null), ("Name", "title") };
        heads.AddRange(c.Shown.Select(k => (Menus.ColDef[k].Name, (string?)k)));
        var cells = new List<(string Key, Panel Cell, Border L, Border R)>();

        for (int i = 0; i < heads.Count; i++)
        {
            var (name, key) = heads[i];
            var on = key != null && key == c.SortKey;
            var movable = key != null && Menus.ColDef.ContainsKey(key);
            var tb = new TextBlock
            {
                FontSize = 12.5, Foreground = Ui.B(on ? C.Text : C.Dim),
                VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = name is "#" or "Time" or "Plays" ? TextAlignment.Right : name == "Favourite" ? TextAlignment.Center : TextAlignment.Left,
            };
            tb.Inlines!.Add(new Run(name == "Favourite" ? "" : name));
            Control label = name == "Favourite" ? Ui.Center(Ui.Icon("heart", 14, on ? C.Text : C.Dim, 1.8)) : tb;
            if (on) tb.Inlines.Add(new Run(c.SortDir > 0 ? " ↑" : " ↓") { Foreground = Ui.B(C.Accent) });
            var markL = new Border { Width = 3, Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-3, -2, 0, -2), IsVisible = false };
            var markR = new Border { Width = 3, Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, -2, -3, -2), IsVisible = false };
            var cell = new Panel { Background = Brushes.Transparent, Children = { label, markL, markR } };
            if (key != null) cell.Cursor = new Cursor(movable ? StandardCursorType.SizeWestEast : StandardCursorType.Hand);
            ToolTip.SetTip(cell, movable ? "Click to sort, drag to move the column" : "Click to sort");
            if (key != null) Avalonia.Automation.AutomationProperties.SetName(cell, "Sort by " + name);
            Grid.SetColumn(cell, i);
            g.Children.Add(cell);
            if (movable) cells.Add((key!, cell, markL, markR));
            if (key != null) Drag(c, g, cell, key, movable, cells);
        }

        var bar = new Border
        {
            Child = g, Background = Brushes.Transparent, BorderBrush = Ui.B(C.Line), BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(10, 8),
        };
        bar.OnContext(p => s.OpenMenu(Menus.Columns(s), p, 360));
        return bar;
    }

    /// <summary>Press, move (with capture) and release on a header cell: a click sorts, a drag moves the column and shows the amber drop marker.</summary>
    static void Drag(Ctx c, Grid g, Panel cell, string key, bool movable, List<(string Key, Panel Cell, Border L, Border R)> cells)
    {
        Point? start = null; var dragging = false; (string Key, bool After)? over = null;
        void Clear()
        {
            foreach (var x in cells) { x.L.IsVisible = false; x.R.IsVisible = false; }
            cell.Opacity = 1; start = null; dragging = false; over = null;
        }
        cell.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
            start = e.GetPosition(g); e.Pointer.Capture(cell); e.Handled = true;
        };
        cell.PointerMoved += (_, e) =>
        {
            if (start == null || !movable) return;
            var p = e.GetPosition(g);
            if (!dragging && Math.Abs(p.X - start.Value.X) > 4) { dragging = true; cell.Opacity = 0.4; }
            if (!dragging) return;
            over = null;
            foreach (var x in cells)
            {
                x.L.IsVisible = false; x.R.IsVisible = false;
                if (x.Key == key) continue;
                var b = x.Cell.Bounds;
                // the 12 px gap belongs to the nearer cell
                if (p.X < b.Left - 6 || p.X >= b.Right + 6) continue;
                var after = p.X > b.Left + b.Width / 2;
                over = (x.Key, after);
                (after ? x.R : x.L).IsVisible = true;
            }
        };
        cell.PointerReleased += (_, e) =>
        {
            if (start == null) return;
            var wasDrag = dragging; var target = over;
            e.Pointer.Capture(null);
            Clear();
            e.Handled = true;
            var s = c.S;
            if (!wasDrag) { s.SortBy(key); return; }
            if (target == null) return;
            var arr = s.S.ColOrder.Where(k => k != key).ToList();
            arr.Insert(arr.IndexOf(target.Value.Key) + (target.Value.After ? 1 : 0), key);
            s.S.ColOrder.Clear(); s.S.ColOrder.AddRange(arr);
            s.S.Save(); s.Touch();
        };
        cell.PointerCaptureLost += (_, _) => { if (start != null) Clear(); };
    }

    // ------------------------------------------------------------ rows

    static Control RowView(Ctx c, Row r)
    {
        var s = c.S; var t = r.T;
        var on = ReferenceEquals(t, c.Cur);
        var w = on ? FontWeight.SemiBold : FontWeight.Normal;
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(c.Defs), ColumnSpacing = 12 };
        void Put(Control x, int col) { Grid.SetColumn(x, col); if (x.VerticalAlignment == VerticalAlignment.Stretch) x.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(x); }

        Put(on ? Parts.Bars(s.P.Playing) : Num(r.No.ToString(), C.Dim, w), 0);

        var showArtist = c.Shown.Contains("artist"); var showAlbum = c.Shown.Contains("album");
        var sub = showAlbum ? (showArtist ? "" : t.Artist) : t.AlbumName;
        var name = Ui.Col(0, Ui.TI(t.Title, 14, w), sub.Length > 0 ? Ui.T(sub, 12.5, C.Dim) : null);
        name.VerticalAlignment = VerticalAlignment.Center;
        var nameCell = Ui.HGrid("36,*", 10, Ui.Cover(t, 36, 4), name);
        Put(nameCell, 1);

        for (int i = 0; i < c.Shown.Count; i++)
        {
            var col = i + 2;
            switch (c.Shown[i])
            {
                case "time": Put(Num(Fmt.Time(t.Seconds), C.Dim, w), col); break;
                case "artist": Put(Ui.T(t.Artist, 13.5, C.Dim2), col); break;
                case "album": Put(Ui.T(t.AlbumName, 13.5, C.Dim2), col); break;
                case "genre": Put(Ui.T(t.Genre, 13.5, C.Dim), col); break;
                case "format": Put(Ui.T(t.Format, 13, C.Dim), col); break;
                case "fav":
                    var fv = s.P.IsFav(t);
                    var hb = Ui.Btn(Ui.Center(Ui.Heart(fv, 17)), () => s.ToggleFav(t), null, 17, null, null, fv ? "heart on" : "heart")
                        .Name((fv ? "Remove " : "Add ") + t.Title + (fv ? " from" : " to") + " Favourites");
                    hb.Width = 34; hb.Height = 34; hb.HorizontalAlignment = HorizontalAlignment.Center;
                    Put(hb, col); break;
                case "plays":
                    var pl = s.P.PlaysOf(t);
                    Put(Num(pl == 0 ? "" : pl.ToString(), C.Dim, w), col); break;
            }
        }

        var row = new Border { Child = g, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5), Cursor = new Cursor(StandardCursorType.Hand) }.Cls("srow");
        if (on) row.Classes.Add("on");
        if (s.Picked.Contains(t)) row.Classes.Add("picked");
        TextElement.SetForeground(row, Ui.B(on ? C.Accent : C.Text));
        if (t.Missing) row.Opacity = 0.45;
        row.Tapped += (_, e) =>
        {
            if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) != null) return;
            e.Handled = true;
            s.ClickSong(t, c.Rows);
        };
        row.OnContext(p => s.OpenMenu(Menus.Song(s, t), p, 400));
        Avalonia.Automation.AutomationProperties.SetName(row, "Play " + t.Title);
        return row;
    }
}
