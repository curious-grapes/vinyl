using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The right-click menus and the overlay that draws them.
/// Same order everywhere: play, favourite or pin, go to, edit and info, remove.</summary>
public static class Menus
{
    static Action Close(AppState s, Action a) => () => { s.Menu = null; a(); s.Touch(); };
    static MenuItemSpec It(AppState s, string text, string icon, Action a, string? hint = null) => MenuItemSpec.Item(text, icon, Close(s, a), hint);
    static MenuItemSpec Sep => MenuItemSpec.Sep();

    public static string Songs(int n) => n.ToString("N0") + (n == 1 ? " song" : " songs");
    static readonly string Explorer = "Show in " + AppState.FileManager;

    // ------------------------------------------------------------ songs

    static void PlayPart(AppState s, MenuSpec m, List<Track> refs, string label, Action play)
    {
        m.Items.Add(It(s, "Play", "play", play));
        if (refs.Count > 1) m.Items.Add(It(s, "Shuffle", "shuffle", () => s.P.PlayCtx(label, refs, 0, true)));
        var toast = refs.Count > 1 ? label + ", " + Songs(refs.Count) : label;
        m.Items.Add(It(s, "Play next", "next", () => s.P.Enqueue(refs, true, toast)));
        m.Items.Add(It(s, "Add to Up Next", "add", () => s.P.Enqueue(refs, false, toast)));
    }

    /// <summary>uq: index in "Added by you"; hist: index in History, when the menu comes from there.</summary>
    public static MenuSpec Song(AppState s, Track t, int? uq = null, int? hist = null, FolderNode? inList = null)
    {
        if (s.Picked.Count > 1 && s.Picked.Contains(t)) return Many(s);
        var m = new MenuSpec { Title = t.Title };
        PlayPart(s, m, new() { t }, t.Title, () => { if (uq != null) s.P.PlayUser(uq.Value); else s.P.PlayScoped(t); });
        m.Items.Add(Sep);
        m.Items.Add(It(s, s.P.IsFav(t) ? "Remove from Favourites" : "Add to Favourites", "heart", () => s.ToggleFav(t), s.P.Cur == t ? "L" : null));
        m.Items.Add(ToPlaylist(s, new() { t }));
        if (inList != null) m.Items.Add(It(s, "Remove from this playlist", "close", () => s.RemoveFromPlaylist(inList, t)));
        m.Items.Add(Sep);
        if (t.Album != null) m.Items.Add(It(s, "Go to album", "disc", () => s.GoAlbumInFolders(t.Album)));
        else m.Items.Add(It(s, "Go to folder", "folder", () => s.ShowTrackFolder(t)));
        var art = s.Lib.Artists.FirstOrDefault(a => string.Equals(a.Name, t.Artist, StringComparison.OrdinalIgnoreCase));
        if (art != null) m.Items.Add(It(s, "Go to artist", "person", () => { s.View = "folders"; s.Query = ""; s.PickFolder(art.Folder); }));
        m.Items.Add(Sep);
        m.Items.Add(It(s, "Edit tags", "tag", () => s.EditTags(new[] { t }, t.Title)));
        m.Items.Add(It(s, "Song info", "info", () => s.ShowInfo(t)));
        m.Items.Add(MenuItemSpec.Sub_("Copy", "copy",
            It(s, "Artist and title", "song", () => s.CopyText(t.Artist + " - " + t.Title, "Artist and title")),
            It(s, "File path", "file", () => s.CopyText(t.Path, "File path"))));
        m.Items.Add(It(s, Explorer, "open", () => s.ShowInFileManager(t.Path)));
        if (uq != null) { m.Items.Add(Sep); m.Items.Add(It(s, "Remove from Up Next", "close", () => s.P.RemoveUser(uq.Value))); }
        if (hist != null) { m.Items.Add(Sep); m.Items.Add(It(s, "Remove from History", "close", () => s.P.RemoveHistory(hist.Value))); m.Items.Add(It(s, "Clear History", "trash", s.ClearHistory)); }
        return m;
    }

    /// <summary>"Add to playlist" with all playlists beside it.</summary>
    static MenuItemSpec ToPlaylist(AppState s, List<Track> refs)
    {
        var kids = new List<MenuItemSpec> { MenuItemSpec.Item("New playlist", "plus", () => s.AskNewPlaylist(refs)) };
        if (s.Playlists.Count > 0) kids.Add(Sep);
        foreach (var f in s.Playlists) kids.Add(It(s, f.Name, "mix", () => s.AddToPlaylist(f, refs)));
        return MenuItemSpec.Sub_("Add to playlist", "mix", kids.ToArray());
    }

    public static MenuSpec PlaylistSort(AppState s, FolderNode f)
    {
        var m = new MenuSpec { Title = "Sort by" };
        foreach (var (k, n) in AppState.PlaylistSorts) m.Items.Add(new() { Kind = "radio", Text = n, On = s.PlaylistSort(f).Key == k, Go = () => { s.Menu = null; if (s.PlaylistSort(f).Key == k) s.Touch(); else s.SortPlaylist(f, k); } });
        return m;
    }

    /// <summary>Several songs selected with Ctrl or Shift.</summary>
    static MenuSpec Many(AppState s)
    {
        var refs = s.ListRows().Where(s.Picked.Contains).ToList();
        var m = new MenuSpec { Title = refs.Count + " songs selected" };
        PlayPart(s, m, refs, "Selected songs", () => s.P.PlayCtx("Selected songs", refs, 0));
        m.Items.Add(Sep);
        var all = refs.All(s.P.IsFav);
        m.Items.Add(It(s, all ? "Remove from Favourites" : "Add to Favourites", "heart", () => { foreach (var t in refs) if (s.P.IsFav(t) == all) s.ToggleFav(t); }));
        m.Items.Add(ToPlaylist(s, refs));
        m.Items.Add(It(s, "Edit tags", "tag", () => s.EditTags(refs, Songs(refs.Count))));
        m.Items.Add(Sep);
        m.Items.Add(It(s, "Clear selection", "close", s.Picked.Clear));
        return m;
    }

    // ------------------------------------------------------------ albums and folders

    static MenuItemSpec Pin(AppState s, FolderNode f) => It(s, s.IsPinned(f) ? "Unpin from sidebar" : "Pin to sidebar", "pin", () => s.TogglePin(f));

    public static MenuSpec Album(AppState s, Album al)
    {
        var refs = al.Tracks.ToList();
        var m = new MenuSpec { Title = al.Name };
        PlayPart(s, m, refs, al.Name, () => s.P.PlayCtx(al.Name, refs, 0, false, "album"));
        m.Items.Add(Sep);
        m.Items.Add(Pin(s, al.Folder));
        m.Items.Add(ToPlaylist(s, refs));
        m.Items.Add(Sep);
        if (s.View is "albums" or "flow") m.Items.Add(It(s, "Show in Folders", "folder", () => s.GoAlbumInFolders(al)));
        else m.Items.Add(It(s, "Show in Albums", "albums", () => { s.View = "albums"; s.OpenAlbum = al; s.Query = ""; s.Cf = Math.Max(0, s.AlbumList().IndexOf(al)); }));
        m.Items.Add(It(s, "Edit tags", "tag", () => s.EditTags(refs, al.Name)));
        m.Items.Add(It(s, Explorer, "open", () => s.ShowInFileManager(al.Folder.Path)));
        return m;
    }

    /// <summary>A folder inside a plain folder.</summary>
    public static MenuSpec Node(AppState s, FolderNode nd)
    {
        var refs = nd.AllList();
        var m = new MenuSpec { Title = nd.Name };
        PlayPart(s, m, refs, nd.Name, () => s.P.PlayCtx(nd.Name, refs, 0));
        m.Items.Add(Sep);
        m.Items.Add(Pin(s, nd));
        if (nd.Type != FolderType.Playlist) m.Items.Add(ToPlaylist(s, refs));
        m.Items.Add(Sep);
        m.Items.Add(It(s, "Edit tags", "tag", () => s.EditTags(refs, nd.Name)));
        m.Items.Add(It(s, Explorer, "open", () => s.ShowInFileManager(nd.Path)));
        return m;
    }

    /// <summary>A top-level folder: also says what kind of folder it is.</summary>
    public static MenuSpec Folder(AppState s, FolderNode f)
    {
        var m = Node(s, f);
        MenuItemSpec Radio(FolderType v, string n, string sub) => new() { Kind = "radio", Text = n, Sub = sub, On = f.Type == v, Go = () => { s.Menu = null; s.Touch(); if (f.Type != v) s.SetFolderType(f, v); } };
        m.Items.Insert(m.Items.Count - 1, MenuItemSpec.Sub_("Folder type", "folder",
            Radio(FolderType.Artist, "Artist", "Subfolders are albums, loose files are songs"), Radio(FolderType.Playlist, "Playlist", "One list of songs"), Radio(FolderType.Other, "Plain folder", "Subfolders and files")));
        return m;
    }

    // ------------------------------------------------------------ sidebar, player bar, up next, columns

    /// <summary>The checklist of sidebar pages. page: the one that was right-clicked.</summary>
    public static MenuSpec Sidebar(AppState s, AppState.Page? page)
    {
        var m = new MenuSpec { Title = s.TopLayout ? "Tabs" : "Sidebar", Again = () => Sidebar(s, page) };
        if (page != null)
        {
            if (s.S.Nav.Contains(page.Key)) { m.Items.Add(It(s, "Hide " + page.Name, "eyeoff", () => s.ToggleNav(page.Key))); m.Items.Add(Sep); }
        }
        MenuItemSpec Chk(string n, string? sub, bool on, Action go) => new() { Kind = "check", Text = n, Sub = sub, On = on, Go = go, Stay = true };
        foreach (var p in AppState.Pages) m.Items.Add(Chk(p.Name, null, s.S.Nav.Contains(p.Key), () => s.ToggleNav(p.Key)));
        if (!s.TopLayout)
        {
            void Flip(Action a) { a(); s.S.Save(); s.Touch(); }
            m.Items.Add(Sep);
            m.Items.Add(Chk("Playlists", null, s.S.NavPlaylists, () => Flip(() => s.S.NavPlaylists = !s.S.NavPlaylists)));
            m.Items.Add(Chk("Rescan button", null, s.S.NavRescan, () => Flip(() => s.S.NavRescan = !s.S.NavRescan)));
            if (s.Wide) m.Items.Add(Chk("Icons only", null, s.S.NavSlim, () => Flip(() => s.S.NavSlim = !s.S.NavSlim)));
        }
        return m;
    }

    /// <summary>The player bar: the playing song's menu plus the playback modes.</summary>
    public static MenuSpec Player(AppState s)
    {
        var p = s.P;
        MenuItemSpec Rad(string n, bool on, Action go) => new() { Kind = "radio", Text = n, On = on, Go = Close(s, go) };
        var scope = MenuItemSpec.Sub_("A click plays", "play", Scopes.All.Select(x => Rad(x.Name, p.Scope == x.Key, () => p.SetScope(x.Key))).ToArray());
        var repeat = MenuItemSpec.Sub_("Repeat", "repeat", Rad("Off", p.Repeat == "off", () => To("off")), Rad("All", p.Repeat == "all", () => To("all")), Rad("One song", p.Repeat == "one", () => To("one")));
        void To(string r) { for (int i = 0; i < 3 && p.Repeat != r; i++) p.CycleRepeat(); }
        var m = p.Cur is { } t ? Song(s, t) : new MenuSpec { Title = "Player" };
        if (p.Cur != null) { m.Items.RemoveRange(0, 4); m.Title = p.Cur.Title; m.Items.Add(Sep); }
        m.Items.Add(scope); m.Items.Add(repeat);
        m.Items.Add(It(s, "Equalizer", "sliders", s.OpenEq));
        m.Items.Add(It(s, "Mini player", "mini", s.ToMini, "M"));
        return m;
    }

    public static MenuSpec UpNext(AppState s)
    {
        var m = new MenuSpec { Title = s.Tab == "history" ? "History" : "Up Next", Again = () => UpNext(s) };
        if (s.Tab == "history")
        {
            m.Items.Add(new() { Text = "Clear History", Icon = "trash", Disabled = s.P.Hist.Count == 0, Go = Close(s, s.ClearHistory) });
            m.Items.Add(new() { Kind = "check", Text = "Remember what I play", On = s.S.KeepHistory, Stay = true, Go = () => SetKeep(s, !s.S.KeepHistory) });
        }
        else
        {
            m.Items.Add(new() { Text = "Clear songs I added", Icon = "trash", Disabled = s.P.UserQ.Count == 0, Go = Close(s, s.ClearUpNext) });
            m.Items.Add(new() { Kind = "check", Text = "Shuffle", On = s.P.Shuffle, Stay = true, Go = () => { s.P.ToggleShuffle(); s.Touch(); } });
        }
        m.Items.Add(Sep);
        m.Items.Add(It(s, "Close panel", "close", s.ToggleQueue, "Q"));
        return m;
    }
    public static void SetKeep(AppState s, bool on) { s.S.KeepHistory = s.P.KeepHistory = on; s.S.Save(); s.Touch(); }

    public static readonly Dictionary<string, (string Name, string Width)> ColDef = new()
    {
        ["time"] = ("Time", "56"), ["artist"] = ("Artist", "1.4*"), ["album"] = ("Album", "1.4*"), ["genre"] = ("Genre", "*"),
        ["format"] = ("Format", "60"), ["fav"] = ("Favourite", "44"), ["plays"] = ("Plays", "50"),
    };

    /// <summary>The song table's "Show columns" menu (Name and Time always on).</summary>
    public static MenuSpec Columns(AppState s)
    {
        var m = new MenuSpec { Title = "Show columns", Again = () => Columns(s) };
        foreach (var k in s.S.ColOrder.Where(k => k != "time"))
            m.Items.Add(new()
            {
                Kind = "check", Text = ColDef[k].Name, Stay = true, On = s.S.Cols.TryGetValue(k, out var v) && v,
                Go = () => { s.S.Cols[k] = !(s.S.Cols.TryGetValue(k, out var v2) && v2); s.S.Save(); s.Touch(); },
            });
        return m;
    }

    // ------------------------------------------------------------ overlay

    const double Width = 250;
    static MenuSpec? shown;

    /// <summary>The menu as drawn: a full-window click catcher plus the card. Submenus open beside their item.</summary>
    public static Control Overlay(AppState s)
    {
        var m = s.Menu!;
        if (m.Again != null) m.Items = m.Again().Items;
        var catcher = new Border { Background = Brushes.Transparent };
        var root = new Panel { Children = { catcher } };
        // a right click opens the menu of what is under it, so it takes one click and not two
        catcher.PointerPressed += (_, e) => { e.Handled = true; if (!e.GetCurrentPoint(catcher).Properties.IsRightButtonPressed) s.CloseMenu(); };
        catcher.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Right) return;
            e.Handled = true;
            if (TopLevel.GetTopLevel(catcher) is not { } top) return;
            var at = e.GetPosition(top);
            root.IsHitTestVisible = false;
            s.CloseMenu();
            (top.InputHitTest(at) as Interactive)?.RaiseEvent(new ContextRequestedEventArgs(e));
        };
        Border? open = null; Button? openFor = null;

        void CloseSub() { if (open != null) root.Children.Remove(open); open = null; openFor = null; }
        void OpenSub(Button from, List<MenuItemSpec> kids)
        {
            if (openFor == from) return;
            CloseSub();
            var at = from.TranslatePoint(new Point(0, 0), root) ?? default;
            var card = Card(kids, null, false);
            card.Measure(Size.Infinity);
            var x = at.X + from.Bounds.Width + 4; if (x + Width > s.W - 8) x = at.X - Width - 4;
            card.Margin = new Thickness(Math.Max(8, x), Math.Max(8, Math.Min(at.Y - 5, s.H - card.DesiredSize.Height - 8)), 0, 0);
            root.Children.Add(card); open = card; openFor = from;
        }

        Border Card(List<MenuItemSpec> items, string? title, bool main)
        {
            var list = new StackPanel { Spacing = 0 };
            if (title != null) list.Children.Add(Ui.T(title, 12.5, C.Dim).M(10, 5, 10, 6));
            foreach (var it in items)
            {
                var v = ItemView(it);
                if (v is Button b)
                {
                    if (it.Kids is { } kids)
                    {
                        b.Click += (_, e) => { e.Handled = true; OpenSub(b, kids); };
                        b.PointerEntered += (_, _) => DispatcherTimer.RunOnce(() => { if (b.IsPointerOver) OpenSub(b, kids); }, TimeSpan.FromMilliseconds(120));
                        b.Tag = (Action)(() => { OpenSub(b, kids); (open?.GetVisualDescendants().OfType<Button>().FirstOrDefault())?.Focus(NavigationMethod.Directional); });
                    }
                    else if (main) b.PointerEntered += (_, _) => CloseSub();
                }
                list.Children.Add(v);
            }
            var card = new Border
            {
                Width = Width, CornerRadius = new CornerRadius(8), Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1),
                Padding = new Thickness(5), Child = new ScrollViewer { Content = list, MaxHeight = Math.Max(100, s.H - 28) }, BoxShadow = Ui.Sh("0 12 36 0 #80000000"),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            };
            card.PointerPressed += (_, e) => e.Handled = true;
            return card;
        }

        var menu = Card(m.Items, m.Title, true);
        menu.Measure(Size.Infinity);
        m.Y = Math.Max(8, Math.Min(m.Y, s.H - menu.DesiredSize.Height - 8));
        menu.Margin = new Thickness(m.X, m.Y, 0, 0);
        root.Children.Add(menu);
        if (m != shown && !Covers.Sync)
        {
            menu.Opacity = 0;
            menu.Transitions = new() { new Avalonia.Animation.DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(90) } };
            menu.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => menu.Opacity = 1, DispatcherPriority.Render);
        }
        shown = m;

        // Up, Down, Right, Left, Enter
        root.AddHandler(InputElement.KeyDownEvent, (_, e) => MenuKey(s, root, menu, () => open, CloseSub, e), RoutingStrategies.Tunnel);
        root.Focusable = true;
        root.AttachedToVisualTree += (_, _) => root.Focus();
        return root;
    }

    static void MenuKey(AppState s, Panel root, Border menu, Func<Border?> sub, Action closeSub, KeyEventArgs e)
    {
        var focused = root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsFocused);
        var card = sub() is { } o && (focused == null || o.IsVisualAncestorOf(focused)) && focused != null ? o : menu;
        var items = card.GetVisualDescendants().OfType<Button>().Where(b => b.IsEnabled).ToList();
        if (items.Count == 0) return;
        var i = focused == null ? -1 : items.IndexOf(focused);
        switch (e.Key)
        {
            case Key.Down: items[(i + 1) % items.Count].Focus(NavigationMethod.Directional); break;
            case Key.Up: items[(i <= 0 ? items.Count : i) - 1].Focus(NavigationMethod.Directional); break;
            case Key.Right when focused?.Tag is Action open: open(); break;
            case Key.Left when card != menu: closeSub(); menu.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Tag is Action)?.Focus(NavigationMethod.Directional); break;
            case Key.Escape: s.CloseMenu(); break;
            case Key.Enter or Key.Space: return; // the focused button takes it
            default: return;
        }
        e.Handled = true;
    }

    static Control ItemView(MenuItemSpec it)
    {
        var fg = it.Disabled ? C.Faint : C.Text;
        Button Make(Control mark, Control text, Control? right)
        {
            var b = Ui.Btn(Ui.HGrid("16,*,Auto", 11, mark, text, right), it.Go, null, 5, new Thickness(10, 7), fg, "ghost mi");
            b.HorizontalAlignment = HorizontalAlignment.Stretch; b.IsEnabled = !it.Disabled;
            return b.Name(it.Text);
        }
        switch (it.Kind)
        {
            case "sep": return new Border { Height = 1, Background = Ui.B(C.Line), Margin = new Thickness(8, 4) };
            case "label": return Ui.Eyebrow(it.Text, 12.5).M(10, 6, 10, 2);
            case "radio":
            case "check":
            {
                Control mark = it.On ? Ui.Icon("tick", 15, C.Accent, 2.6) : new Border();
                return Make(mark, it.Sub != null ? Ui.Col(0, Ui.TI(it.Text, 13.5), Ui.T(it.Sub, 12, C.Dim)) : Ui.TI(it.Text, 13.5), null);
            }
            default:
                return Make(Ui.Icon(it.Icon ?? "play", 16, C.Dim, 1.7), Ui.TI(it.Text, 13.5),
                    it.Kind == "sub" ? Ui.Icon("chev", 12, C.Faint, 2.2) : it.Hint != null ? Ui.T(it.Hint, 12, C.Faint, trim: false) : null);
        }
    }
}
