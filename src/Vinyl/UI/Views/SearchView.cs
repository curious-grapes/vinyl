using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Search results (shown whenever the query is not empty): artists, albums, songs and folders/files.</summary>
public static class SearchView
{
    /// <summary>One result row. The picture comes from Song or Album when set, else it is the icon.</summary>
    sealed record Hit(string Name, string Sub, string Act, Action Go, string Icon = "folder", Album? Album = null, Track? Song = null, Func<MenuSpec>? Menu = null, Action? Play = null);

    const int MaxSongs = 12, MaxFiles = 40;

    public static Control Build(AppState s)
    {
        var q = s.Q;
        var groups = Find(s, q);
        hits = groups.SelectMany(g => g.Items).ToList();
        var count = hits.Count;
        s.SearchPick = Math.Clamp(s.SearchPick, 0, Math.Max(0, count - 1));

        var col = new StackPanel { Spacing = 20, Margin = new Thickness(16, 0, 16, 28) };
        col.Children.Add(Ui.T((count == 1 ? "1 result" : count + " results") + " for “" + s.Query.Trim() + "”", 13.5, C.Dim, wrap: true).M(8, 0, 8, 0));
        var no = 0;
        foreach (var (name, items) in groups)
        {
            var sec = new StackPanel { Spacing = 1 };
            sec.Children.Add(Ui.Eyebrow(name, 13).M(8, 0, 0, 4));
            foreach (var h in items) sec.Children.Add(HitRow(s, h, no++));
            col.Children.Add(sec);
        }
        if (count == 0) col.Children.Add(Ui.T("Nothing matches. Search looks at titles, artists, albums, folder names and file names.", 14, C.Dim, wrap: true).M(8, 0, 8, 0));
        return Ui.Scroll(col, "main");
    }

    static List<Hit> hits = new();

    /// <summary>Up and Down: moves the highlight.</summary>
    public static void Move(AppState s, int by)
    {
        if (hits.Count == 0) return;
        s.SearchPick = Math.Clamp(s.SearchPick + by, 0, hits.Count - 1); s.SearchNav = true;
        s.Touch();
    }
    /// <summary>Enter: what a click on the highlighted row does. Space: plays it, whatever it is; a song that plays already pauses.</summary>
    public static void Enter(AppState s) { if (hits.ElementAtOrDefault(s.SearchPick) is { } h) { s.SearchNav = true; h.Go(); } }
    public static void Space(AppState s)
    {
        if (hits.ElementAtOrDefault(s.SearchPick) is not { } h || h.Song != null && h.Song == s.P.Cur) s.P.TogglePlay();
        else (h.Play ?? h.Go)();
    }

    static Control HitRow(AppState s, Hit h, int no)
    {
        var sel = no == s.SearchPick; var playing = h.Song != null && h.Song == s.P.Cur;
        Control cover = h.Song != null ? Ui.Cover(h.Song, 40, 4) : h.Album != null ? Ui.Cover(h.Album, 40, 4) : Ui.Box(Ui.Center(Ui.Icon(h.Icon, 18, C.Dim, 1.6)), C.Btn, 4).W(40).Hgt(40);
        var text = Ui.Col(0, Ui.T(h.Name, 14, playing ? C.Accent : C.Text), Ui.T(h.Sub, 12.5, C.Dim));
        var act = Ui.T(h.Act, 13, C.Dim).Cls("add");
        var content = Ui.HGrid("40,*,Auto", 12, cover, text, act);
        var b = Ui.Btn(content, () => { s.SearchPick = no; s.SearchNav = true; h.Go(); }, sel ? C.Sel : null, 6, new Thickness(8, 5, 12, 5), C.Text, sel ? "trow" : "row trow").Name(h.Act + " " + h.Name);
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (sel) b.AttachedToVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (s.SearchNav) b.BringIntoView(); }, Avalonia.Threading.DispatcherPriority.Background);
        if (h.Menu != null) b.OnContext(p => s.OpenMenu(h.Menu(), p, 400));
        return b;
    }

    static List<(string Name, List<Hit> Items)> Find(AppState s, string q)
    {
        var lib = s.Lib;
        bool Has(string? x) => x != null && x.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        void Done() => s.SetQuery("");

        var artists = lib.Artists.Where(a => Has(a.Name)).Select(a => new Hit(a.Name, "Artist, " + Fmt.Plural(a.Albums.Count, "album", "albums"), "Open",
            () => { s.View = "folders"; s.Query = ""; s.PickFolder(a.Folder); }, "person", a.Albums.LastOrDefault(), null, () => Menus.Folder(s, a.Folder), () => s.P.PlayCtx(a.Name, a.Folder.AllList(), 0))).ToList();

        var albums = lib.Albums.Where(al => Has(al.Name)).Select(al => new Hit(al.Name, al.Artist + (al.Year > 0 ? ", " + al.Year : ""), "Open",
            () => { s.View = "albums"; s.OpenAlbum = al; s.Cf = Math.Max(0, s.AlbumList().IndexOf(al)); Done(); s.Touch(); }, "albums", al, null, () => Menus.Album(s, al), () => s.P.PlayCtx(al.Name, al.Tracks.ToList(), 0, false, "album"))).ToList();

        // Folders and files: playlist folders by name, their files by file name; files in plain folders by file or folder name.
        var files = new List<Hit>();
        var listed = new HashSet<Track>();
        foreach (var top in lib.Top)
        {
            if (top.Type == FolderType.Playlist)
            {
                if (Has(top.Name)) files.Add(new Hit(top.Name, "Playlist folder", "Open", () => { s.View = "folders"; s.Query = ""; s.PickFolder(top); }, "mix", null, null, () => Menus.Folder(s, top), () => s.P.PlayCtx(top.Name, top.AllList(), 0)));
                var refs = top.AllList();
                for (int i = 0; i < refs.Count; i++)
                {
                    var t = refs[i]; var at = i;
                    if (t.Folder.Top != top || !Has(t.FileName)) continue;
                    listed.Add(t);
                    files.Add(new Hit(t.FileName, "File in " + top.Name, "Play", () => s.P.PlayCtx(top.Name, refs, at), "file", null, t, () => Menus.Song(s, t)));
                }
            }
            else if (top.Type == FolderType.Other)
            {
                foreach (var t in top.All())
                {
                    var folder = Rel(lib, t.Folder);
                    if (!Has(t.FileName) && !Has(folder)) continue;
                    listed.Add(t);
                    files.Add(new Hit(t.FileName, "File in " + folder, "Play", () => s.P.PlayScoped(t), "file", null, t, () => Menus.Song(s, t)));
                }
            }
        }
        if (files.Count > MaxFiles) files = files.Take(MaxFiles).ToList();

        var songs = new List<Hit>();
        foreach (var t in lib.Tracks)
        {
            if (songs.Count >= MaxSongs) break;
            if (!Has(t.Title) || listed.Contains(t)) continue;
            var where = t.AlbumName.Length > 0 ? ", " + t.AlbumName : "";
            songs.Add(new Hit(t.Title, t.Artist + where, "Play", () => s.P.PlayScoped(t), "song", t.Album, t, () => Menus.Song(s, t)));
        }

        var groups = new List<(string, List<Hit>)>();
        foreach (var g in new[] { ("Artists", artists), ("Albums", albums), ("Songs", songs), ("Folders and files", files) })
            if (g.Item2.Count > 0) groups.Add(g);
        return groups;
    }

    static string Rel(Library lib, FolderNode f)
    {
        try { return Path.GetRelativePath(lib.Root, f.Path); }
        catch { return f.Name; }
    }
}
