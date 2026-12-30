using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The queue panel: Up Next (added by you, then the play context) and History. Rows can be dragged to reorder.</summary>
public static class QueuePanel
{
    public static Control Build(AppState s)
    {
        var drag = new Drag(s);
        var more = Parts.More(s, () => Menus.UpNext(s), "More for this panel");
        var clear = s.Tab == "history" && s.P.Hist.Count > 0 ? Ui.Btn(Ui.TI("Clear", 13), s.ClearHistory, null, 6, new Thickness(9, 6), C.Dim2, "ghost", "Empty the history (can be undone)").Name("Clear history") : null;
        var close = Ui.IconBtn("close", 34, 14, s.ToggleQueue, C.Dim2, null, 6, "ghost", "Close  Q").Name("Close queue");
        var head = Ui.HGrid("Auto,*,Auto,Auto,Auto", 2, Tabs(s), null, clear, more, close).M(12, 0, 10, 0).Hgt(s.HeadH - 8);

        var body = s.Tab == "history" ? History(s) : UpNext(s, drag);
        body.Margin = new Thickness(8, 0, 10, 14);
        var scroll = Ui.Scroll(body, "q");
        drag.Scroller = scroll;

        var root = new DockPanel { LastChildFill = true };
        head.Dock(Avalonia.Controls.Dock.Top);
        root.Children.Add(head);
        root.Children.Add(scroll);
        root.Background = Brushes.Transparent;
        root.OnContext(pt => s.OpenMenu(Menus.UpNext(s), pt, 260));
        drag.Root = root;
        return root;
    }

    // ------------------------------------------------------------ header

    static Control Tabs(AppState s)
    {
        Control Tab(string key, string name)
        {
            var on = s.Tab == key;
            var line = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = on ? Ui.B(C.Accent) : Brushes.Transparent, Margin = new Thickness(0, 3, 0, 0) };
            return Ui.Btn(Ui.Col(0, Ui.TI(name, 15, FontWeight.SemiBold), line), () => { s.Tab = key; s.Touch(); }, null, 6, new Thickness(8, 5, 8, 3), on ? C.Text : C.Dim, "ghost").Name(name);
        }
        return Ui.Row(2, Tab("next", "Up Next"), Tab("history", "History"));
    }

    static Control SectionHead(string left, Control? right, double top)
    {
        var g = Ui.HGrid("*,Auto", 8, Ui.Eyebrow(left, 12.5, C.Dim), right);
        g.Margin = new Thickness(10, top, 10, 4);
        return g;
    }

    // ------------------------------------------------------------ up next

    static Control UpNext(AppState s, Drag drag)
    {
        var p = s.P;
        var col = new StackPanel();

        if (p.UserQ.Count > 0)
        {
            var clear = Ui.Btn(Ui.TI("Clear", 13), s.ClearUpNext, null, 6, new Thickness(8, 3), C.Dim2, "ghost").Name("Clear the songs you added");
            col.Children.Add(SectionHead("Added by you", clear, 8));
            for (int i = 0; i < p.UserQ.Count; i++)
            {
                var t = p.UserQ[i]; var ui = i;
                var remove = Ui.IconBtn("close", 28, 12, () => p.RemoveUser(ui), C.Dim2, null, 6, "ghost add", "Remove").Name("Remove " + t.Title + " from Up Next");
                remove.Margin = new Thickness(0, 0, 4, 0);
                col.Children.Add(drag.Row("u", i, SongRow(t, Fmt.Time(t.Seconds), ", ", () => p.PlayUser(ui), new Thickness(8, 5, 4, 5), "Play " + t.Title), remove));
            }
        }

        if (p.Cur == null && p.Ctx.Refs.Count == 0)
        {
            if (p.UserQ.Count == 0)
                col.Children.Add(Ui.Col(4,
                    Ui.T("Up Next is empty", 14, C.Text, FontWeight.SemiBold),
                    Ui.T("Play a song, album or folder and what comes after it shows up here. Right-click any song and choose Add to Up Next to line it up yourself.", 13, C.Dim, wrap: true)).M(10, 10, 10, 10));
            return col;
        }

        var shuf = p.Shuffle ? Ui.Icon("shuffle", 14, C.Accent, 1.8).Tip("Shuffle is on") : null;
        col.Children.Add(SectionHead("Next from " + p.Ctx.Name, shuf, 14));
        col.Children.Add(drag.Zone = DropZone());

        var after = p.After();
        for (int j = 0; j < Math.Min(14, after.Count); j++)
        {
            var ci = after[j]; var t = p.Ctx.Refs[ci];
            col.Children.Add(drag.Row("c", j, SongRow(t, Fmt.Time(t.Seconds), ", ", () => p.PlayCtxIndex(ci), new Thickness(8, 5), "Play " + t.Title), null));
        }

        var cont = p.Repeat == "off" ? p.NextAlbum() : null;
        if (cont != null) col.Children.Add(ContinuationCard(s, cont));
        else if (p.Repeat == "off" && after.Count == 0)
            col.Children.Add(Ui.T("End of the queue. Repeat is off, so playback stops here.", 13, C.Dim, wrap: true).M(10, 10, 10, 10));
        return col;
    }

    /// <summary>"Drop here to play it next": shown only while a context song is dragged and nothing was added by you.</summary>
    static Zone DropZone()
    {
        var z = new Zone { Margin = new Thickness(4, 6, 4, 6), MinHeight = 46, IsVisible = false };
        z.Edge = new Rectangle { RadiusX = 8, RadiusY = 8, StrokeThickness = 1.5, StrokeDashArray = new AvaloniaList<double> { 3, 2 } };
        z.Label = new TextBlock { Text = "Drop here to play it next", FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14) };
        z.Fill = new Border { CornerRadius = new CornerRadius(8) };
        z.Children.Add(z.Fill); z.Children.Add(z.Edge); z.Children.Add(z.Label);
        z.SetActive(false);
        return z;
    }

    sealed class Zone : Panel
    {
        public Rectangle Edge = null!; public TextBlock Label = null!; public Border Fill = null!;
        public void SetActive(bool on)
        {
            Edge.Stroke = Ui.B(on ? C.Accent : C.Off);
            Label.Foreground = Ui.B(on ? C.AccentLite : C.Dim);
            Fill.Background = on ? Ui.B(C.AccentSoft) : null;
        }
    }

    static Control ContinuationCard(AppState s, Album al)
    {
        var first = s.P.Ctx.Refs.FirstOrDefault();
        var why = first?.Album?.Artist == al.Artist ? "Then the next album" : "Then the next artist";
        var text = Ui.Col(0,
            Ui.T(why, 12, C.Dim),
            Ui.T(al.Name, 14),
            Ui.T(al.Artist + (al.Year > 0 ? ", " + al.Year : ""), 12.5, C.Dim));
        var row = Ui.HGrid("Auto,*", 10, Ui.Cover(al, 36, 4), text);
        var card = new Border { Margin = new Thickness(4, 10, 0, 0), Padding = new Thickness(8), CornerRadius = new CornerRadius(8), Background = Ui.B(C.Card), Child = row };
        return card;
    }

    // ------------------------------------------------------------ history

    static Control History(AppState s)
    {
        var col = new StackPanel();
        if (!s.S.KeepHistory)
            col.Children.Add(Ui.Col(6, Ui.T("History is off", 14, C.Text, FontWeight.SemiBold), Ui.T("Songs you play are not listed here.", 13, C.Dim, wrap: true),
                Ui.Secondary("Turn on", () => Menus.SetKeep(s, true), null, 13).HA(HorizontalAlignment.Left).M(0, 6, 0, 0)).M(10, 6, 10, 10));
        else if (s.P.Hist.Count == 0)
            col.Children.Add(Ui.Col(4, Ui.T("Nothing played yet", 14, C.Text, FontWeight.SemiBold), Ui.T("Songs you play are listed here, newest first.", 13, C.Dim, wrap: true)).M(10, 6, 10, 10));
        var rows = new List<(double H, Func<Control> Make)>();
        string? day = null; int i = 0;
        foreach (var (t, at) in s.P.Hist)
        {
            var tt = t; var idx = i++;
            var d = Day(at);
            if (d != day) { var gap = day == null ? 4 : 14; rows.Add((gap + 22, () => SectionHead(d, null, gap))); day = d; }
            rows.Add((50, () =>
            {
            var b = SongRow(t, at.ToString("HH:mm"), ", ", () => s.P.SetTrack(tt), new Thickness(8, 5, 4, 5), "Play " + t.Title + " again");
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            var remove = Ui.IconBtn("close", 28, 12, () => { s.P.RemoveHistory(idx); s.Touch(); }, C.Dim2, null, 6, "ghost add", "Remove from History").Name("Remove " + t.Title + " from History");
            remove.Margin = new Thickness(0, 0, 4, 0);
            return new Border { CornerRadius = new CornerRadius(6), Child = Ui.HGrid("*,Auto", 0, b, remove) }.Cls("row trow").OnContext(pt => s.OpenMenu(Menus.Song(s, tt, null, idx), pt, 460));
            }));
        }
        if (rows.Count > 0) col.Children.Add(new VirtualRows(rows.Select(r => r.H).ToList(), k => rows[k].Make()));
        return col;
    }

    static string Day(DateTime at)
    {
        var d = at.Date; var today = DateTime.Today;
        if (d == today) return "Today";
        if (d == today.AddDays(-1)) return "Yesterday";
        return at.ToString(d.Year == today.Year ? "d MMMM" : "d MMMM yyyy");
    }

    // ------------------------------------------------------------ rows

    /// <summary>Cover, title, "artist — album", and a time on the right. The whole thing is a button that plays.</summary>
    static Button SongRow(Track t, string right, string sep, Action play, Thickness pad, string label)
    {
        var info = Ui.Col(0,
            Ui.TI(t.Title, 14),
            Ui.T(t.Artist + sep + (t.Album?.Name ?? t.Folder.Name), 12.5, C.Dim));
        var time = Ui.T(right, 12.5, C.Dim, trim: false);
        time.FontFeatures = new FontFeatureCollection { FontFeature.Parse("tnum") };
        var g = Ui.HGrid("Auto,*,Auto", 10, Ui.Cover(t, 40, 4), info, time);
        var b = Ui.Btn(g, play, null, 6, pad, null).Name(label);
        if (t.Missing) b.Opacity = 0.45;
        return b;
    }

    // ------------------------------------------------------------ drag and drop

    /// <summary>Pointer drag between and within the two sections. A press without movement is a click (the row's button plays).</summary>
    sealed class Drag
    {
        readonly AppState s;
        public Control Root = null!;
        public ScrollViewer Scroller = null!;
        public Zone? Zone;
        readonly List<Item> items = new();

        sealed record Item(string Sec, int I, Border Row, Border Top, Border Bottom);

        Item? pressed, src;
        Point start;
        (Item? it, bool after, bool zone)? over;

        public Drag(AppState s) { this.s = s; }

        public Control Row(string sec, int i, Button content, Control? extra)
        {
            var grid = Ui.HGrid("*,Auto", 0, content, extra);
            content.VerticalAlignment = VerticalAlignment.Stretch;
            var top = Line(VerticalAlignment.Top); var bottom = Line(VerticalAlignment.Bottom);
            var row = new Border { CornerRadius = new CornerRadius(6), Background = Brushes.Transparent, Child = new Panel { Children = { grid, top, bottom } } }.Cls("row trow");
            if (content.Opacity < 1) { grid.Opacity = content.Opacity; content.Opacity = 1; }
            var it = new Item(sec, i, row, top, bottom);
            items.Add(it);
            var t = sec == "u" ? s.P.UserQ[i] : s.P.Ctx.Refs[s.P.After()[i]];
            int? uq = sec == "u" ? i : null;
            row.OnContext(pt => s.OpenMenu(Menus.Song(s, t, uq), pt, 400));

            row.AddHandler(InputElement.PointerPressedEvent, (_, e) => Press(it, e), RoutingStrategies.Tunnel, true);
            row.AddHandler(InputElement.PointerMovedEvent, (_, e) => Move(e), RoutingStrategies.Bubble, true);
            row.AddHandler(InputElement.PointerReleasedEvent, (_, e) => Release(e), RoutingStrategies.Tunnel, true);
            row.AddHandler(InputElement.PointerCaptureLostEvent, (_, _) => { if (src != null) End(); }, RoutingStrategies.Bubble, true);
            return row;
        }

        static Border Line(VerticalAlignment va) => new() { Height = 2, Background = Ui.B(C.Accent), VerticalAlignment = va, IsVisible = false, IsHitTestVisible = false };

        void Press(Item it, PointerPressedEventArgs e)
        {
            if (!e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed) return;
            pressed = it; start = e.GetPosition(Root);
        }

        void Move(PointerEventArgs e)
        {
            if (pressed == null) return;
            var pt = e.GetPosition(Root);
            if (src == null)
            {
                if (Math.Abs(pt.Y - start.Y) < 4 && Math.Abs(pt.X - start.X) < 4) return;
                src = pressed;
                src.Row.Opacity = 0.35;
                // taking the capture from the row's button cancels its click
                e.Pointer.Capture(src.Row);
                if (Zone != null && src.Sec == "c" && s.P.UserQ.Count == 0) Zone.IsVisible = true;
            }
            AutoScroll(e);
            Target(pt);
        }

        void AutoScroll(PointerEventArgs e)
        {
            var y = e.GetPosition(Scroller).Y; var h = Scroller.Bounds.Height;
            if (y < 30) Scroller.Offset = Scroller.Offset.WithY(Math.Max(0, Scroller.Offset.Y - 10));
            else if (y > h - 30) Scroller.Offset = Scroller.Offset.WithY(Scroller.Offset.Y + 10);
        }

        Rect BoundsOf(Control c) => c.TranslatePoint(new Point(0, 0), Root) is { } o ? new Rect(o, c.Bounds.Size) : default;

        void Target(Point pt)
        {
            (Item?, bool, bool)? next = null;
            if (Zone is { IsVisible: true } && BoundsOf(Zone).Contains(pt)) next = (null, false, true);
            else
                foreach (var it in items)
                {
                    var r = BoundsOf(it.Row);
                    if (pt.Y < r.Top || pt.Y >= r.Bottom) continue;
                    // context rows don't take songs from "Added by you"
                    if (it.Sec == "c" && src!.Sec == "u") break;
                    next = (it, pt.Y > r.Top + r.Height / 2, false);
                    break;
                }
            Show(false);
            over = next;
            Show(true);
        }

        void Show(bool on)
        {
            if (over is not { } o) return;
            if (o.zone) Zone?.SetActive(on);
            else if (o.it != null) { (o.after ? o.it.Bottom : o.it.Top).IsVisible = on; }
        }

        void Release(PointerReleasedEventArgs e)
        {
            if (src == null) { pressed = null; return; }
            var from = src; var o = over;
            End();
            e.Pointer.Capture(null);
            if (o is not { } t) return;
            if (t.zone) s.P.DropQ(from.Sec, from.I, "u", 0, false);
            else if (t.it != null) s.P.DropQ(from.Sec, from.I, t.it.Sec, t.it.I, t.after);
        }

        void End()
        {
            Show(false);
            if (src != null) src.Row.Opacity = 1;
            if (Zone != null) { Zone.IsVisible = false; Zone.SetActive(false); }
            src = null; pressed = null; over = null;
        }
    }
}
