using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Title bar, sidebar, page header, toast: the frame around the pages.</summary>
public static class Shell
{
    public static bool IsOn(AppState s, string v) => s.Q.Length == 0 && (s.View == v || (v == "albums" && s.View == "flow" && !s.S.Nav.Contains("flow")));

    public static void Spin(Control c)
    {
        // turn a RotateTransform with a frame timer (Avalonia's Animation only animates visuals' own properties)
        c.RenderTransformOrigin = RelativePoint.Center;
        var rot = new RotateTransform();
        c.RenderTransform = rot;
        var timer = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(16), Avalonia.Threading.DispatcherPriority.Render, (_, _) => rot.Angle = (rot.Angle + 6) % 360);
        c.AttachedToVisualTree += (_, _) => timer.Start();
        c.DetachedFromVisualTree += (_, _) => timer.Stop();
    }

    // ------------------------------------------------------------ title bar

    public static Control TitleBar(AppState s, TextBox search, Window win)
    {
        search.Watermark = "Search your music";
        if (search.Parent is Panel old) old.Children.Remove(search);
        if (search.Text != s.Query) search.Text = s.Query;
        var q = s.Q.Length > 0;
        var clear = q ? Ui.IconBtn("close", 26, 13, () => s.SetQuery(""), C.Dim2, null, 5).Name("Clear search") : null;
        var field = new Border
        {
            CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(11, 0, 4, 0), Height = 34, Cursor = new Cursor(StandardCursorType.Ibeam),
            Child = Ui.HGrid("Auto,*,Auto", 9, Ui.Icon("search", 15, C.Dim, 2), search, clear),
        };
        field.Classes.Add("field");
        field.PointerPressed += (_, e) => { if (e.Source is Visual v && v.FindAncestorOfType<Button>(true) == null && v.FindAncestorOfType<TextBox>(true) == null) { search.Focus(); e.Handled = true; } };

        Button Nav(string icon, string name, bool on, Action go)
        {
            var b = Ui.IconBtn(icon, 32, 17, go, C.Dim2, null, 6, "ghost", name).Name(name);
            b.IsEnabled = on; if (!on) b.Opacity = 0.3;
            return b;
        }
        var arrows = Ui.Row(2, Nav("back", "Back", s.CanBack, s.Back), Nav("forward", "Forward", s.CanForward, s.Forward));

        Control left;
        if (s.TopLayout)
        {
            var tabs = Ui.Row(2);
            foreach (var p in s.NavPages)
            {
                var on = IsOn(s, p.Key);
                var under = new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = Ui.B(on ? C.Accent : "#00FFFFFF"), Margin = new Thickness(0, 3, 0, 0) };
                var tab = Ui.Btn(Ui.Col(0, Ui.TI(p.Name, 14, on ? FontWeight.SemiBold : FontWeight.Normal), under), () => s.GoView(p.Key), null, 6, new Thickness(10, 5, 10, 2), on ? C.Text : C.Dim2, "ghost").Name(p.Name);
                tabs.Children.Add(tab.OnContext(pt => s.OpenMenu(Menus.Sidebar(s, p), pt, 520)));
            }
            left = Ui.Row(10, arrows, tabs);
        }
        else if (s.WideSide)
        {
            var name = Ui.T("Vinyl", 14, C.Text, FontWeight.SemiBold);
            left = Ui.HGrid("Auto,*,Auto", 9, new Logo(22).M(6, 0, 0, 0), name, arrows).W(s.SideW - 16);
        }
        else left = arrows;
        left.Margin = new Thickness(8, 0, 0, 0);

        var gear = Ui.IconBtn("gear", 36, 17, s.ToggleSettings, s.View == "settings" ? C.Accent : C.Dim2, s.View == "settings" ? C.Ghost : null, 6, "ghost", "Settings  Ctrl+,", 1.7).Name("Settings");
        Button Win(string icon, string name, Action go, string cls)
        {
            var b = Ui.IconBtn(icon, 44, 24, go, C.Dim2, null, 0, cls, null, 1.2).Name(name);
            b.Height = AppState.TitleH; b.Focusable = false;
            return b;
        }
        var max = win.WindowState == WindowState.Maximized;
        var buttons = Ui.Row(0,
            Win("winmin", "Minimize window", () => win.WindowState = WindowState.Minimized, "ghost"),
            Win(max ? "winrestore" : "winmax", max ? "Restore window" : "Maximize window", () => win.WindowState = max ? WindowState.Normal : WindowState.Maximized, "ghost"),
            Win("close", "Close window", win.Close, "winclose"));
        ((Viewbox)((Button)buttons.Children[2]).Content!).Width = ((Viewbox)((Button)buttons.Children[2]).Content!).Height = 15;

        // search sits in the middle of the window when there is room, else between the two groups
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 14, Height = AppState.TitleH, Background = Brushes.Transparent };
        var right = Ui.Row(8, s.Updates is { Shown: true } u ? Ui.Row(2, u.Button(), gear) : gear, buttons);
        right.VerticalAlignment = VerticalAlignment.Stretch;
        field.MaxWidth = 460; field.VerticalAlignment = VerticalAlignment.Center; field.HorizontalAlignment = HorizontalAlignment.Stretch;
        left.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(field, 1); Grid.SetColumn(right, 2);
        g.Children.Add(left); g.Children.Add(field); g.Children.Add(right);

        g.PointerPressed += (_, e) =>
        {
            if (e.Handled || !e.GetCurrentPoint(g).Properties.IsLeftButtonPressed || e.Source is Visual v && v.FindAncestorOfType<TextBox>(true) != null) return;
            if (e.ClickCount == 2) win.WindowState = win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else if (OperatingSystem.IsLinux()) Linux.MoveLater(win, g, e);
            else win.BeginMoveDrag(e);
        };
        return g;
    }

    // ------------------------------------------------------------ sidebar

    public static Control Sidebar(AppState s)
    {
        var wide = s.WideSide;
        var pages = new StackPanel { Spacing = 2 };
        foreach (var p in s.NavPages.Where(p => p.Key != "favs"))
        {
            var on = IsOn(s, p.Key);
            var b = Item(wide, Ui.Icon(p.Icon, 18, on ? C.Accent : null, 1.7), p.Name, on, () => s.GoView(p.Key));
            b.OnContext(pt => s.OpenMenu(Menus.Sidebar(s, p), pt, 520));
            DragPage(s, pages, b, p.Key);
            pages.Children.Add(b);
        }

        var list = new StackPanel { Spacing = 2 };
        list.Children.Add(pages);
        void Title(string name)
        {
            if (wide) list.Children.Add(Ui.Eyebrow(name, 12.5, C.Faint).M(10, 18, 10, 5));
            else list.Children.Add(new Border { Height = 1, Background = Ui.B(C.Line), Margin = new Thickness(10, 10) });
        }
        void Folders(List<FolderNode> folders, bool pinned)
        {
            foreach (var f in folders)
            {
                var open = s.Q.Length == 0 && s.View == "folders" && (f.Album != null ? s.Album == f.Album && s.Sel == f.Top : s.Node == f && (s.Sel?.Type != FolderType.Artist || pinned && f.Type == FolderType.Artist));
                var al = f.Album ?? s.Lib.Artists.FirstOrDefault(a => a.Folder == f)?.Albums.LastOrDefault();
                var cover = al != null ? Ui.Cover(al, 26, 4) : Ui.Cover(f.AllList().FirstOrDefault(t => t.HasEmbeddedArt), 26, 4);
                var b = Item(wide, cover, f.Name, open, () => s.OpenFolder(f), 5, 7);
                list.Children.Add(b.OnContext(pt => s.OpenMenu(f.Album != null ? Menus.Album(s, f.Album) : f.IsTop ? Menus.Folder(s, f) : Menus.Node(s, f), pt, 420)));
            }
        }
        var pins = s.Pinned();
        if (pins.Count > 0) { Title("Pinned"); Folders(pins, true); }
        var favs = s.NavPages.FirstOrDefault(p => p.Key == "favs");
        if (favs != null || s.S.NavPlaylists) Title("Playlists");
        static Control Tile(string icon, string fg) => Ui.Box(Ui.Center(Ui.Icon(icon, 14, fg, 2)), C.Btn, 4).W(26).Hgt(26);
        if (favs != null)
            list.Children.Add(Item(wide, Tile("heart", C.Heart), favs.Name, IsOn(s, "favs"), () => s.GoView("favs"), 5, 7).OnContext(pt => s.OpenMenu(Menus.Sidebar(s, favs), pt, 520)));
        if (s.S.NavPlaylists)
        {
            Folders(s.Playlists.Where(f => !pins.Contains(f)).ToList(), false);
            list.Children.Add(Item(wide, Tile("plus", C.Dim), "New playlist", false, () => s.AskNewPlaylist(), 5, 7));
        }

        var bottom = new StackPanel { Spacing = 2 };
        if (s.Side != null) bottom.Children.Add(Status(s, s.Side, wide));
        if (s.S.NavRescan)
        {
            var ic = Ui.Icon("rescan", 16, null, 1.8);
            if (s.Scanning) Spin(ic);
            bottom.Children.Add(Item(wide, ic, "Rescan library", false, () => s.Rescan()));
        }

        var scroll = Ui.Scroll(list, "side");
        var dock = new DockPanel { LastChildFill = true, Background = Brushes.Transparent };
        dock.Children.Add(bottom.Dock(Dock.Bottom));
        dock.Children.Add(scroll);
        dock.OnContext(pt => s.OpenMenu(Menus.Sidebar(s, null), pt, 480));
        return new Border { Padding = new Thickness(8, 4, 8, 8), Child = dock, Background = Brushes.Transparent }.Name("Sidebar");
    }

    static Button Item(bool wide, Control icon, string label, bool on, Action go, double vpad = 8, double hpad = 10)
    {
        Control content = wide ? Ui.HGrid("Auto,*", 11, icon, Ui.TI(label, 14, on ? FontWeight.SemiBold : FontWeight.Normal)) : Ui.Center(icon);
        var b = Ui.Btn(content, go, on ? C.Ghost : null, 6, new Thickness(wide ? hpad : 6, vpad), on ? C.Text : C.Dim2, on ? null : "row").Name(label);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (!wide) ToolTip.SetTip(b, label);
        return b;
    }

    /// <summary>Drag a page up or down to reorder the sidebar.</summary>
    static void DragPage(AppState s, StackPanel host, Button b, string key)
    {
        Point? from = null; var moving = false;
        b.AddHandler(InputElement.PointerPressedEvent, (_, e) => { if (e.GetCurrentPoint(host).Properties.IsLeftButtonPressed) from = e.GetPosition(host); }, RoutingStrategies.Tunnel, true);
        b.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (from == null) return;
            var y = e.GetPosition(host).Y;
            if (!moving && Math.Abs(y - from.Value.Y) < 6) return;
            if (!moving) { moving = true; b.ZIndex = 5; b.Opacity = 0.75; e.Pointer.Capture(host); }
        }, RoutingStrategies.Tunnel, true);
        host.AddHandler(InputElement.PointerMovedEvent, (_, e) => { if (moving && from != null) b.RenderTransform = new TranslateTransform(0, e.GetPosition(host).Y - from.Value.Y); }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
        void Up(object? _, PointerReleasedEventArgs e)
        {
            var was = moving; moving = false; from = null;
            if (!was) return;
            var y = e.GetPosition(host).Y; e.Pointer.Capture(null); e.Handled = true;
            var h = b.Bounds.Height + 2;
            s.MoveNav(key, (int)Math.Round(y / h));
        }
        b.AddHandler(InputElement.PointerReleasedEvent, Up, RoutingStrategies.Tunnel, true);
        host.AddHandler(InputElement.PointerReleasedEvent, Up, RoutingStrategies.Bubble, true);
    }

    static (string Icon, string Fg) Look(string kind) => kind switch { "ok" => ("check", C.Green), "miss" => ("warn", C.Red), "heart" => ("heart", C.Heart), "scan" => ("rescan", C.Dim), "dev" => ("speakers", C.Dim2), _ => ("check", C.Dim2) };

    static Control Status(AppState s, Notice n, bool wide)
    {
        var (icon, fg) = Look(n.Kind);
        var ic = Ui.Icon(icon, 16, fg, 2); if (n.Kind == "scan") Spin(ic);
        if (!wide) return Ui.Btn(Ui.Center(ic), n.Act ?? s.HideStatus, C.Card, 6, new Thickness(6, 10), null, "row", n.Title + " — " + n.Body).Name(n.Title);
        var text = Ui.Col(1, Ui.T(n.Title, 13, C.Text, FontWeight.SemiBold, wrap: true), Ui.T(n.Body, 12.5, C.Dim, wrap: true));
        if (n.ActLabel != null && n.Act != null) text.Children.Add(Ui.Btn(Ui.TI(n.ActLabel, 13, FontWeight.SemiBold), n.Act, null, 4, new Thickness(0, 4), C.Accent).HA(HorizontalAlignment.Left));
        var close = n.Kind == "scan" ? null : Ui.IconBtn("close", 22, 11, s.HideStatus, C.Dim, null, 4).Name("Dismiss status");
        var g = Ui.HGrid("Auto,*,Auto", 9, ic, text, close);
        foreach (var k in g.Children) k.VerticalAlignment = VerticalAlignment.Top;
        return new Border { Padding = new Thickness(10, 9, 6, 9), Margin = new Thickness(0, 6, 0, 2), CornerRadius = new CornerRadius(8), Background = Ui.B(C.Card), Child = g };
    }

    /// <summary>Status as a strip above the page, for when there is no sidebar.</summary>
    public static Control? StatusStrip(AppState s)
    {
        if (s.ShowSide || s.Side == null) return null;
        var n = s.Side; var (icon, fg) = Look(n.Kind);
        return Ui.HGrid("Auto,Auto,*,Auto,Auto", 10, Ui.Icon(icon, 15, fg, 2), Ui.T(n.Title, 13, C.Text, FontWeight.SemiBold), Ui.T(n.Body, 13, C.Dim),
            n.ActLabel != null && n.Act != null ? Ui.Btn(Ui.TI(n.ActLabel, 13, FontWeight.SemiBold), n.Act, null, 4, new Thickness(6, 3), C.Accent, "ghost") : null,
            n.Kind != "scan" ? Ui.IconBtn("close", 24, 12, s.HideStatus, C.Dim, null, 5).Name("Dismiss status") : null).M(24, 12, 16, 0);
    }

    // ------------------------------------------------------------ page header

    public static string Heading(AppState s) => s.Q.Length > 0 ? "Search" : s.View switch
    {
        "settings" => "Settings", "eq" => "Equalizer", "tags" => "Tag editor · " + s.TagTitle, "flow" => s.S.Nav.Contains("flow") ? "Cover Flow" : "Albums",
        _ => AppState.Pages.FirstOrDefault(p => p.Key == s.View)?.Name ?? "Vinyl",
    };

    static string? Count(AppState s)
    {
        if (s.Q.Length > 0) return null;
        static string Span(IEnumerable<Track> l) { var m = (int)Math.Round(l.Sum(t => t.Seconds) / 60); return m < 60 ? m + " min" : m / 60 + " h " + m % 60 + " min"; }
        switch (s.View)
        {
            case "folders": return s.Lib.Top.Count + " in " + (s.Lib.RootNode.Name.Length > 0 ? s.Lib.RootNode.Name : "Music");
            case "albums": case "flow": return s.Lib.Albums.Count.ToString("N0");
            case "songs": return s.Lib.Tracks.Count.ToString("N0");
            case "favs": case "recent": case "most": var l = s.ListRows(); return l.Count == 0 ? null : Menus.Songs(l.Count) + ", " + Span(l);
            case "eq": return "Every output device keeps its own";
            default: return null;
        }
    }

    /// <summary>One line: title, a count, and this page's few controls on the right.</summary>
    public static Control? Header(AppState s)
    {
        if (s.View == "tags" && s.Q.Length == 0) return null; // draws its own
        var tools = Ui.Row(6);
        if (s.Q.Length == 0)
        {
            Button Mode(string icon, string name, bool on, Action go) => Ui.IconBtn(icon, 34, 17, go, on ? C.Text : C.Dim, on ? C.Ghost : null, 6, on ? "" : "ghost", name, 1.6).Name(name);
            if (s.View == "folders")
            {
                void Set(string m) { s.S.FolderMode = m; s.S.Save(); s.Touch(); }
                tools.Children.Add(Ui.Row(2, Mode("columns", "Columns", s.S.FolderMode == "columns", () => Set("columns")), Mode("tree", "Tree", s.S.FolderMode == "tree", () => Set("tree"))));
            }
            if (s.View is "albums" or "flow")
            {
                var names = new[] { ("artist", "Artist"), ("title", "Title"), ("year", "Year"), ("added", "Recently added"), ("plays", "Most played") };
                Button? sort = null;
                sort = Ui.Btn(Ui.Row(6, Ui.TI(names.First(n => n.Item1 == s.S.AlbumSort || n.Item1 == "artist" && names.All(x => x.Item1 != s.S.AlbumSort)).Item2, 13), Ui.Icon("chevdown", 12, C.Dim, 2.2)), () =>
                {
                    var m = new MenuSpec { Title = "Sort albums by" };
                    foreach (var (k, n) in names) m.Items.Add(new() { Kind = "radio", Text = n, On = s.S.AlbumSort == k, Go = () => { s.Menu = null; s.SortAlbums(k); } });
                    var top = TopLevel.GetTopLevel(sort!); var at = top == null ? null : sort!.TranslatePoint(new Point(0, sort!.Bounds.Height + 4), top);
                    s.OpenMenu(m, at ?? new Point(400, 100), 240);
                }, null, 6, new Thickness(10, 7), C.Dim2, "ghost", "Sort albums").Name("Sort albums");
                tools.Children.Add(sort);
                void Set(string v) { s.View = v; s.S.AlbumMode = v == "flow" ? "flow" : "grid"; s.S.Save(); s.Touch(); }
                tools.Children.Add(Ui.Row(2, Mode("albums", "Grid", s.View == "albums", () => Set("albums")), Mode("flow", "Cover Flow view", s.View == "flow", () => Set("flow"))));
            }
            if (s.IsListView)
            {
                var name = Heading(s);
                if (s.Picked.Count > 1) tools.Children.Add(Ui.Btn(Ui.TI(s.Picked.Count + " selected", 13), () => { s.Picked.Clear(); s.Touch(); }, C.Card, 6, new Thickness(10, 7), C.Dim2, "ghost", "Clear the selection").Name("Clear selection"));
                if (s.View != "songs" || s.Lib.Tracks.Count > 0)
                {
                    tools.Children.Add(Ui.Secondary("Shuffle", () => { var l = s.ListRows(); s.P.PlayCtx(s.View == "songs" ? "All music" : name, l, 0, true); }, "shuffle", 13).Name("Shuffle " + name.ToLowerInvariant()));
                    tools.Children.Add(Ui.Primary("Play", () => { var l = s.ListRows(); s.P.PlayCtx(s.View == "songs" ? "All music" : name, l, 0); }, "play", 13).Name("Play " + name.ToLowerInvariant()));
                }
            }
        }
        var count = Count(s) is { } c ? Ui.T(c, 13, C.Dim, trim: false) : null;
        if (count != null) { count.VerticalAlignment = VerticalAlignment.Bottom; count.Margin = new Thickness(0, 0, 0, s.Compact ? 3 : 5); }
        var h1 = Ui.H(Heading(s), s.Compact ? 20 : 26);
        var title = Ui.Row(12, h1, count);
        return Ui.HGrid("*,Auto", 16, title, tools).M(24, 0, 20, 0).Hgt(s.HeadH);
    }

    public static TextBox MakeSearchBox(AppState s)
    {
        var tb = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 14, Foreground = Ui.B(C.Text),
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(0), MinHeight = 0, Height = 26,
        };
        Plain(tb);
        tb.Classes.Add("search");
        tb.TextChanged += (_, _) => s.SetQuery(tb.Text ?? "");
        tb.KeyDown += (_, e) => { if (e.Key == Key.Escape) { s.SetQuery(""); tb.Text = ""; e.Handled = true; } };
        return tb.Name("Search");
    }

    // ------------------------------------------------------------ asking for a name

    public static TextBox NameBox(string hint)
    {
        var tb = Plain(new TextBox { Watermark = hint, MaxLength = 100, FontSize = 14, Foreground = Ui.B(C.Text), VerticalContentAlignment = VerticalAlignment.Center, Height = 36 });
        return tb.Name(hint);
    }

    public static Control NameCard(AppState s)
    {
        var a = s.Ask!;
        if (a.Box.Parent is Decorator old) old.Child = null;
        void Close() => s.CloseCard();
        var back = new Border { Background = Ui.B("#80000000") };
        back.PointerPressed += (_, e) => { e.Handled = true; Close(); };
        var field = new Border { CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), Padding = new Thickness(11, 0), Child = a.Box };
        field.Classes.Add("field");
        var card = new Border
        {
            Width = 380, Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(20),
            BoxShadow = Ui.Sh("0 20 60 0 #99000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Child = Ui.Col(16, Ui.T(a.Title, 17, C.Text, FontWeight.SemiBold), field, Ui.Row(8, Ui.Primary(a.Ok, () => a.Done(a.Box.Text ?? "")).Name(a.Ok), Ui.Secondary("Cancel", Close)).HA(HorizontalAlignment.Right)),
        };
        return new Panel { Children = { back, card } }.Name(a.Title + " card");
    }

    /// <summary>Text only: the frame around it shows the focus, not Fluent's own box.</summary>
    static TextBox Plain(TextBox tb)
    {
        foreach (var k in new[] { "", "PointerOver", "Focused", "Disabled" })
        {
            tb.Resources["TextControlBackground" + k] = Brushes.Transparent;
            tb.Resources["TextControlBorderBrush" + k] = Brushes.Transparent;
        }
        tb.Resources["TextControlBorderThemeThickness"] = tb.Resources["TextControlBorderThemeThicknessFocused"] = new Thickness(0);
        tb.Background = Brushes.Transparent; tb.BorderThickness = new Thickness(0); tb.Padding = new Thickness(0); tb.MinHeight = 0;
        return tb;
    }

    // ------------------------------------------------------------ toast

    public static Control Toast(AppState s)
    {
        var t = s.Toast!; var (icon, fg) = Look(t.Kind);
        var act = t.ActLabel != null && t.Act != null ? Ui.Btn(Ui.TI(t.ActLabel, 13, FontWeight.SemiBold), () => { var a = t.Act!; s.HideToast(); a(); }, null, 5, new Thickness(10, 6), C.Accent, "ghost").Name(t.ActLabel) : null;
        var close = Ui.IconBtn("close", 28, 12, s.HideToast, C.Dim, null, 5).Name("Dismiss");
        var text = Ui.Row(8, Ui.T(t.Title, 13.5, C.Text, FontWeight.SemiBold, trim: false), Ui.T(t.Body, 13.5, C.Dim));
        ((TextBlock)text.Children[1]).MaxWidth = 300;
        return new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(12, 0, 12, s.FootH + 12),
            Padding = new Thickness(14, 6, 6, 6), CornerRadius = new CornerRadius(9), MinHeight = 42,
            Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1), BoxShadow = Ui.Sh("0 10 30 0 #66000000"),
            Child = Ui.HGrid("Auto,*,Auto,Auto", 10, Ui.Icon(icon, 16, fg, 2), text, act, close),
        };
    }

    // ------------------------------------------------------------ song info

    public static Control InfoCard(AppState s)
    {
        var t = s.Info!;
        void Close() => s.CloseCard();
        var back = new Border { Background = Ui.B("#80000000") };
        back.PointerPressed += (_, e) => { e.Handled = true; Close(); };
        var rows = new Grid { ColumnDefinitions = new ColumnDefinitions("110,*"), RowSpacing = 9, ColumnSpacing = 12 };
        void Add(string k, string v)
        {
            if (v.Length == 0) return;
            rows.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var a = Ui.T(k, 13, C.Dim); a.VerticalAlignment = VerticalAlignment.Top; Grid.SetRow(a, rows.RowDefinitions.Count - 1);
            var b = new SelectableTextBlock { Text = v, FontSize = 13, Foreground = Ui.B(C.Text), TextWrapping = TextWrapping.Wrap }; Grid.SetRow(b, rows.RowDefinitions.Count - 1); Grid.SetColumn(b, 1);
            rows.Children.Add(a); rows.Children.Add(b);
        }
        Add("Album", t.AlbumName + (t.Year > 0 ? " (" + t.Year + ")" : ""));
        if (t.TrackNo > 0) Add("Track", t.TrackNo.ToString());
        Add("Genre", t.Genre == "—" ? "" : t.Genre);
        Add("Length", Fmt.Time(t.Seconds));
        var kbps = t.Seconds > 1 ? (int)(t.Size * 8 / t.Seconds / 1000) : 0;
        Add("Format", t.Format + (t.BitDepth > 0 ? ", " + t.BitDepth + "-bit" : "") + (t.SampleRate > 0 ? ", " + (t.SampleRate / 1000.0).ToString("0.#") + " kHz" : "") + (kbps > 0 ? ", about " + kbps + " kbps" : ""));
        Add("Size", (t.Size / 1048576.0).ToString("0.0") + " MB");
        Add("Added", t.Added == default ? "" : t.Added.ToString("d MMMM yyyy"));
        Add("Played", s.P.PlaysOf(t) switch { 0 => "Never to the end", 1 => "Once", var n => n + " times" });
        Add("File", t.Path);
        var head = Ui.HGrid("Auto,*,Auto", 16, Ui.Cover(t, 84, 6), Ui.Col(2, Ui.T(t.Title, 18, C.Text, FontWeight.SemiBold, wrap: true), Ui.T(t.Artist, 14, C.Dim)), Ui.IconBtn("close", 30, 14, Close, C.Dim2).Name("Close song info").VA(VerticalAlignment.Top));
        var btns = Ui.Row(8, Ui.Secondary("Edit tags", () => { s.Info = null; s.EditTags(new[] { t }, t.Title); }, null, 13), Ui.Secondary("Show in " + AppState.FileManager, () => { s.Info = null; s.ShowInFileManager(t.Path); }, null, 13));
        var card = new Border
        {
            Width = 480, MaxHeight = s.H - 40, Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(20),
            BoxShadow = Ui.Sh("0 20 60 0 #99000000"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = Ui.Col(18, head, rows, btns),
        };
        return new Panel { Children = { back, card } }.Name("Song info");
    }
}
