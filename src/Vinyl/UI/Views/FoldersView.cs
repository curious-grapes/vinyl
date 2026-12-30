using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The Folders page: columns (folders · albums · pane) or a tree plus the pane.</summary>
public static class FoldersView
{
    static readonly Dictionary<string, string> Chip = new() { ["From file name"] = "Named from the file", ["No info"] = "No tags" };

    public static Control Build(AppState s)
    {
        var sel = s.Sel ?? s.Lib.Top.FirstOrDefault();
        if (sel == null)
            return Parts.Empty("folder", s.Scanning ? "Looking through your music" : "No music here yet", s.Scanning ? s.LibraryRoot : "Vinyl looks in " + s.LibraryRoot + ". Put music there, or pick another folder in Settings.",
                s.Scanning ? null : Ui.Primary("Open Settings", s.ToggleSettings));
        var tree = s.S.FolderMode == "tree";
        var g = new Grid();
        void Add(Control c, double width)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition(width > 0 ? new GridLength(width) : GridLength.Star));
            Grid.SetColumn(c, g.ColumnDefinitions.Count - 1); g.Children.Add(c);
        }
        var narrow = s.MainW < 860;
        Add(Column(tree ? TreeList(s, sel) : RootList(s, sel), "c1:" + s.S.FolderMode, 14), tree ? (narrow ? 280 : 320) : narrow ? 220 : 256);
        if (sel.Type == FolderType.Artist)
        {
            var art = s.Lib.Artists.FirstOrDefault(a => a.Folder == sel);
            var al = art?.Albums.FirstOrDefault(a => a == s.Album) ?? art?.Albums.LastOrDefault();
            if (!tree && art != null && !(art.Albums.Count == 1 && al?.Folder == sel)) Add(Column(AlbumList(s, art, al), "c2:" + sel.Path, 4), narrow ? 210 : 250);
            Add(al != null ? AlbumPane(s, al) : Ui.T("There are no songs in this folder.", 14, C.Dim, wrap: true).M(20, 20, 20, 20).VA(VerticalAlignment.Top), 0);
        }
        else if (sel.Type == FolderType.Playlist) Add(PlaylistPane(s, sel), 0);
        else Add(OtherPane(s, sel), 0);
        return g;
    }

    // ------------------------------------------------------------ side columns

    /// <summary>A side column. Its scroll offset is kept per key (not reset when the pane changes page).</summary>
    static Control Column(Control content, string key, double left)
    {
        content.Margin = new Thickness(left, 0, 10, 14);
        var sv = Ui.Scroll(content, "main");
        sv.Tag = "fv:" + key; // the window keeps the place of these per key
        return sv;
    }

    /// <summary>Picture, name and a second line; a play button shows on hover.</summary>
    static Control PickRow(Control pic, string name, string sub, bool on, Action pick, Action play, Action<Point> ctx, Control? lead = null, double indent = 0, string? label = null)
    {
        var text = Ui.Col(0, Ui.TI(name, 14, on ? FontWeight.SemiBold : FontWeight.Normal), Ui.T(sub, 12.5, C.Dim));
        var b = Ui.Btn(Ui.HGrid("Auto,Auto,*", 0, lead, pic, text.M(11, 0, 26, 0)), pick, on ? C.Sel : null, 6, new Thickness(7 + indent, 5, 4, 5), C.Text, on ? null : "row").Name(label ?? name);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        var go = Ui.Btn(Ui.Center(Ui.Icon("playfill", 15, null, 0, fill: true)), play, null, 6, null, C.Dim2, "ghost add", "Play").W(28).Hgt(28).HA(HorizontalAlignment.Right).VA(VerticalAlignment.Center).M(0, 0, 6, 0).Name("Play all of " + name);
        return new Border { CornerRadius = new CornerRadius(6), Child = new Panel { Children = { b, go } } }.Cls("trow").OnContext(ctx);
    }

    static Control Tile(FolderNode f, double size)
        => Ui.Box(Ui.Center(Ui.Icon(f.Type == FolderType.Playlist ? "mix" : "folder", size * 0.46, C.Dim, 1.6)), C.Btn, 4).W(size).Hgt(size);

    /// <summary>An artist folder shows its newest album; other folders an icon.</summary>
    static Control Picture(AppState s, FolderNode f, double size)
        => f.Type == FolderType.Artist && s.Lib.Artists.FirstOrDefault(a => a.Folder == f)?.Albums.LastOrDefault() is { } al ? Ui.Cover(al, size, 4) : Tile(f, size);

    static string RootSub(AppState s, FolderNode f) => f.Type switch
    {
        FolderType.Artist when s.Lib.Artists.FirstOrDefault(a => a.Folder == f) is { } a && a.Albums.All(x => x.Folder == f) => Menus.Songs(f.AllCount()),
        FolderType.Artist => Fmt.Plural(s.Lib.Artists.FirstOrDefault(a => a.Folder == f)?.Albums.Count ?? 0, "album", "albums"),
        FolderType.Playlist => "Playlist, " + Menus.Songs(f.AllCount()),
        _ => (f.Kids.Count > 0 ? Fmt.Plural(f.Kids.Count, "folder", "folders") + ", " : "") + Menus.Songs(f.AllCount()),
    };
    static Action PlayAll(AppState s, FolderNode f) => () => s.P.PlayCtx(f.Name, f.AllList(), 0);
    static string AlbumSub(Album al) => (al.Year > 0 ? al.Year + ", " : "") + Menus.Songs(al.Tracks.Count);

    static Control RootList(AppState s, FolderNode sel)
    {
        return new VirtualRows(s.Lib.Top.Count, 49, i =>
        {
            var f = s.Lib.Top[i];
            return PickRow(Picture(s, f, 38), f.Name, RootSub(s, f), f == sel, () => s.PickFolder(f), PlayAll(s, f), p => s.OpenMenu(Menus.Folder(s, f), p, 340)).M(0, 0, 0, 1);
        });
    }

    static Control AlbumList(AppState s, ArtistEntry art, Album? cur)
    {
        return new VirtualRows(art.Albums.Count, 59, i =>
        {
            var al = art.Albums[i];
            return PickRow(Ui.Cover(al, 48, 4), al.Name, AlbumSub(al), al == cur, () => { s.Album = al; s.Level = 2; s.Touch(); },
                () => s.P.PlayCtx(al.Name, al.Tracks.ToList(), 0, false, "album"), p => s.OpenMenu(Menus.Album(s, al), p, 360)).M(0, 0, 0, 1);
        });
    }

    // ------------------------------------------------------------ tree

    static Control TreeList(AppState s, FolderNode sel)
    {
        var list = new List<Func<Control>>();
        var fp = string.Join("/", s.FPath);
        foreach (var f in s.Lib.Top)
        {
            var art = f.Type == FolderType.Artist ? s.Lib.Artists.FirstOrDefault(a => a.Folder == f) : null;
            var other = f.Type == FolderType.Other;
            var kidCount = art != null ? (art.Albums.Any(a => a.Folder != f) ? art.Albums.Count : 0) : other ? f.Kids.Count : 0;
            var open = s.Open.Contains(f.Path);
            var on = f == sel && (other ? fp.Length == 0 : kidCount == 0 || !open);
            list.Add(() => TreeRow(f.Name, RootSub(s, f), 0, kidCount > 0, open, Picture(s, f, 32), on, () =>
            {
                s.Sel = f; s.FPath = new(); s.Level = 2;
                if (kidCount > 0) Toggle(s, f.Path, !open);
                if (art != null) s.Album = art.Albums.LastOrDefault();
                s.Touch();
            }, PlayAll(s, f), p => s.OpenMenu(Menus.Folder(s, f), p, 340)));
            if (!open) continue;
            if (art != null)
                foreach (var al in art.Albums)
                    list.Add(() => TreeRow(al.Name, AlbumSub(al), 20, false, false, Ui.Cover(al, 32, 4),
                        f == sel && s.Album == al, () => { s.Sel = f; s.FPath = new(); s.Album = al; s.Level = 2; s.Touch(); }, () => s.P.PlayCtx(al.Name, al.Tracks.ToList(), 0, false, "album"), p => s.OpenMenu(Menus.Album(s, al), p, 360)));
            if (other) AddNodes(s, list, f, f, 1, sel, fp);
        }
        return new VirtualRows(list.Count, 47, i => list[i]().M(0, 0, 0, 1));
    }

    static void AddNodes(AppState s, List<Func<Control>> list, FolderNode top, FolderNode node, int depth, FolderNode sel, string fp)
    {
        foreach (var kid in node.Kids)
        {
            var has = kid.Kids.Count > 0; var open = s.Open.Contains(kid.Path);
            var path = kid.IndexPath.ToList();
            list.Add(() => TreeRow(kid.Name, NodeSub(kid), depth * 20, has, open, Tile(kid, 32),
                top == sel && fp == string.Join("/", path),
                () => { s.Sel = top; s.FPath = path; s.Level = 2; if (has) Toggle(s, kid.Path, !open); s.Touch(); }, PlayAll(s, kid),
                p => s.OpenMenu(Menus.Node(s, kid), p, 300)));
            if (has && open) AddNodes(s, list, top, kid, depth + 1, sel, fp);
        }
    }

    static string NodeSub(FolderNode k) => (k.Kids.Count > 0 ? Fmt.Plural(k.Kids.Count, "folder", "folders") + ", " : "") + Menus.Songs(k.AllCount());

    static void Toggle(AppState s, string key, bool open) { if (open) s.Open.Add(key); else s.Open.Remove(key); }

    static Control TreeRow(string name, string sub, double pad, bool hasChev, bool open, Control tile, bool on, Action pick, Action play, Action<Point> ctx)
    {
        var chev = new Border { Width = 20 };
        if (hasChev)
        {
            var ic = Ui.Icon("chev", 12, C.Dim, 2.2).HA(HorizontalAlignment.Left).VA(VerticalAlignment.Center);
            if (open) ic.RenderTransform = new RotateTransform(90);
            chev.Child = ic;
        }
        return PickRow(tile, name, sub, on, pick, play, ctx, chev, pad, hasChev ? name + (open ? ", expanded" : ", collapsed") : name);
    }

    // ------------------------------------------------------------ panes

    static Control Pane(Control head, Control rows) => Ui.Scroll(Ui.Col(0, head, rows), "main");
    static StackPanel RowList() => new() { Margin = new Thickness(8, 0, 12, 24), Spacing = 1 };
    /// <summary>Song rows: only those near the screen exist.</summary>
    static Control Songs(int n, double height, Func<int, Control> row) => new VirtualRows(n, height + 1, i => row(i).M(0, 0, 0, 1));
    static Control[] Buttons(AppState s, string name, List<Track> refs, Func<MenuSpec> more, string? kind = null) => new Control[]
    {
        Ui.Primary("Play", () => { if (kind != null) s.P.PlayCtx(name, refs, 0, false, kind); else s.P.PlayCtx(name, refs, 0); }, "play").Name("Play"),
        s.MainW < 1000 ? Ui.IconBtn("shuffle", 34, 17, () => s.P.PlayCtx(name, refs, 0, true), C.Text, C.Btn, 6, "ghost", "Shuffle", 1.8).Name("Shuffle " + name) : Ui.Secondary("Shuffle", () => s.P.PlayCtx(name, refs, 0, true), "shuffle").Name("Shuffle " + name),
        Parts.More(s, more, "More for " + name),
    };

    static Control AlbumPane(AppState s, Album al)
    {
        var refs = al.Tracks.ToList();
        var meta = al.Artist + (al.Year > 0 ? ", " + al.Year : "") + "\n" + Menus.Songs(refs.Count) + ", " + (int)Math.Round(al.TotalSeconds / 60) + " min";
        var head = Parts.Head(s, Parts.Shadow(Ui.Cover(al, Parts.HeadArt(s), 6)), null, al.Name, meta, Buttons(s, al.Name, refs, () => Menus.Album(s, al), "album"));
        head.OnContext(p => s.OpenMenu(Menus.Album(s, al), p, 360));
        var list = RowList();
        string? Other(Track t) => string.Equals(t.Artist, al.Artist, StringComparison.OrdinalIgnoreCase) ? null : t.Artist;
        var heights = refs.Select(t => Parts.RowHeight(Other(t), false, 8) + 1).ToList();
        list.Children.Add(new VirtualRows(heights, i => Parts.SongRow(s, refs[i], i + 1, refs, Other(refs[i])).M(0, 0, 0, 1)));
        return Pane(head, list);
    }

    static Control IconArt(AppState s, FolderNode f)
    {
        // a playlist wears the first four covers its songs have
        var size = Parts.HeadArt(s);
        var arts = f.AllList().Where(t => t.HasEmbeddedArt || t.Album?.CoverFile != null).Take(4).ToList();
        if (f.Type == FolderType.Playlist && arts.Count == 4)
        {
            var g = new Avalonia.Controls.Primitives.UniformGrid { Rows = 2, Columns = 2, Width = size, Height = size };
            foreach (var t in arts) g.Children.Add(Ui.Cover(t, size / 2, 0));
            return Parts.Shadow(new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = g });
        }
        return Tile(f, size);
    }

    static Control PlaylistPane(AppState s, FolderNode f)
    {
        var refs = f.AllList();
        var bad = refs.Where(t => t.TagStatus != "Tagged").ToList();
        var btns = Buttons(s, f.Name, refs, () => Menus.Folder(s, f)).ToList();
        if (bad.Count > 0) btns.Insert(2, Ui.Secondary("Fix " + bad.Count + " tags", () => s.EditTags(bad, f.Name), "tag").Name("Fix tags"));
        var head = Parts.Head(s, IconArt(s, f), null, f.Name, "Playlist, " + Menus.Songs(refs.Count) + ", " + (int)Math.Round(refs.Sum(t => t.Seconds) / 60) + " min", btns.ToArray());
        head.OnContext(p => s.OpenMenu(Menus.Folder(s, f), p, 340));
        var list = RowList();
        if (refs.Count == 0)
        {
            list.Children.Add(Ui.T("Nothing here yet. Right-click a song, album or folder anywhere and choose Add to playlist, or put music files into this folder.", 14, C.Dim, wrap: true).M(10, 6, 10, 0));
            return Pane(head, list);
        }
        var (key, dir) = s.PlaylistSort(f);
        Button sort = null!;
        sort = Ui.Btn(Ui.Row(6, Ui.TI(AppState.PlaylistSorts.First(x => x.Key == key).Name, 13), Ui.Icon("chevdown", 12, C.Dim, 2.2)), () =>
        {
            var top = TopLevel.GetTopLevel(sort); var at = top == null ? null : sort.TranslatePoint(new Point(0, sort.Bounds.Height + 4), top);
            s.OpenMenu(Menus.PlaylistSort(s, f), at ?? new Point(400, 200), 240);
        }, null, 6, new Thickness(10, 6), C.Dim2, "ghost", "Sort this playlist").Name("Sort playlist").HA(HorizontalAlignment.Left);
        var turn = Ui.IconBtn("arrowdown", 30, 15, () => s.SortPlaylist(f, key), C.Dim2, null, 6, "ghost", dir > 0 ? "Going up. Click to turn round" : "Going down. Click to turn round", 2).Name("Turn the order round");
        if (dir > 0 && turn.Content is Control ic) { ic.RenderTransformOrigin = RelativePoint.Center; ic.RenderTransform = new ScaleTransform(1, -1); }
        list.Children.Add(Ui.Row(0, sort, key == "own" ? null : turn).M(0, 0, 0, 4));
        list.Children.Add(Songs(refs.Count, Parts.RowHeight("x", true, 5), i =>
        {
            var t = refs[i]; var at = i;
            var linked = t.Folder.Top != f;
            var sub = t.TagStatus == "Tagged" ? t.Artist : t.FileName;
            return Parts.SongRow(s, t, i + 1, refs, sub, true, Chip.TryGetValue(t.TagStatus, out var c) ? Ui.T(c, 12, C.Faint, trim: false) : null, 5,
                // a song from another folder would otherwise start its own album
                linked && s.P.Scope == "album" ? () => s.P.PlayCtx(f.Name, refs, at, false, "album") : null, linked ? f : null);
        }));
        return Pane(head, list);
    }

    static Control OtherPane(AppState s, FolderNode top)
    {
        var path = new List<FolderNode> { top };
        foreach (var k in s.FPath) { var n = path[^1]; if (k < 0 || k >= n.Kids.Count) break; path.Add(n.Kids[k]); }
        var node = path[^1];
        var all = node.AllList();

        Control? crumbs = null;
        if (path.Count > 1)
        {
            var wrap = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = 2, LineSpacing = 2, Margin = new Thickness(-5, 0, 0, 0) }.Name("Folder path");
            for (int k = 0; k < path.Count - 1; k++)
            {
                var kk = k;
                wrap.Children.Add(Ui.Btn(Ui.TI(path[k].Name, 13), () => { s.FPath = s.FPath.Take(kk).ToList(); s.Touch(); }, null, 4, new Thickness(5, 2), C.Dim, "ghost"));
                wrap.Children.Add(Ui.Icon("chev", 10, C.Faint, 2.2).VA(VerticalAlignment.Center));
            }
            crumbs = wrap;
        }
        MenuSpec Menu() => node == top ? Menus.Folder(s, top) : Menus.Node(s, node);
        var head = Parts.Head(s, IconArt(s, node), crumbs, node.Name, NodeSub(node), Buttons(s, node.Name, all, Menu));
        head.OnContext(p => s.OpenMenu(Menu(), p, 340));

        var list = RowList();
        list.Children.Add(Songs(node.Kids.Count, 48, i =>
        {
            var k = node.Kids[i];
            return PickRow(Tile(k, 38).M(4, 0, 0, 0), k.Name, NodeSub(k), false, () =>
            {
                s.FPath = k.IndexPath.ToList(); s.Level = 2;
                s.Open.Add(top.Path); s.Open.Add(k.Path);
                s.Touch();
            }, PlayAll(s, k), p => s.OpenMenu(Menus.Node(s, k), p, 300), label: "Open " + k.Name);
        }));
        var files = node.Files.OrderBy(t => t.FileName, StringComparer.CurrentCultureIgnoreCase).ToList();
        list.Children.Add(Songs(files.Count, Parts.RowHeight("x", false, 5), i => Parts.SongRow(s, files[i], i + 1, files, files[i].FileName, false, null, 5)));
        if (node.Kids.Count == 0 && files.Count == 0) list.Children.Add(Ui.T("This folder is empty.", 14, C.Dim).M(10, 12, 10, 12));
        return Pane(head, list);
    }
}
