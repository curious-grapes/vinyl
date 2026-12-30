using System.Diagnostics;
using Avalonia;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

public sealed class MenuItemSpec
{
    public string Kind = "item"; // item, radio, check, sep, label
    public string Text = "";
    public string? Sub;
    public string? Icon;
    /// <summary>Shortcut, shown on the right.</summary>
    public string? Hint;
    /// <summary>Opens these beside the item.</summary>
    public List<MenuItemSpec>? Kids;
    /// <summary>The menu stays open after a click (check lists).</summary>
    public bool Stay;
    public bool On;
    public bool Disabled;
    public Action? Go;
    public static MenuItemSpec Item(string text, string icon, Action go, string? hint = null) => new() { Text = text, Icon = icon, Go = go, Hint = hint };
    public static MenuItemSpec Sub_(string text, string icon, params MenuItemSpec[] kids) => new() { Kind = "sub", Text = text, Icon = icon, Kids = kids.ToList() };
    public static MenuItemSpec Sep() => new() { Kind = "sep" };
    public static MenuItemSpec Label(string t) => new() { Kind = "label", Text = t };
}

public sealed class MenuSpec
{
    public string Title = "";
    public double X, Y;
    public List<MenuItemSpec> Items = new();
    /// <summary>Check lists stay open: this builds them again after each tick.</summary>
    public Func<MenuSpec>? Again;
}

/// <summary>Everything the window shows: what view is open, what is selected, overlays. Views read it and call its actions.</summary>
public sealed class AppState
{
    public Player P { get; }
    public Settings S { get; }
    public Library Lib => P.Lib;
    public string LibraryRoot { get; private set; }

    // ---- navigation
    public string View = "folders";
    public string PrevView = "folders";
    public FolderNode? Sel;
    public Album? Album;
    public List<int> FPath = new();
    public int Level;
    public string Query = "";
    public HashSet<string> Open = new();
    public Album? OpenAlbum;
    public int Cf;
    public bool CfFlip;

    // ---- panels and overlays
    public bool? QueueOpen;
    public string Tab = "next";
    public MenuSpec? Menu;
    public Notice? Toast;
    public Notice? Side;
    public bool Scanning;
    public bool Mini;
    public bool MiniArt = true;
    /// <summary>Null where Vinyl can't update itself.</summary>
    public UpdateService? Updates;
    public List<Track>? FavHold;
    int favHoldVisit = -1;
    public int Visit { get; private set; }
    string lastVkey = "", lastPageKey = "";

    // ---- window
    public double W = 1440, H = 900;

    public bool Wide => W >= 1200;
    public bool Compact => H < 700;
    public bool TopLayout => S.Layout == "top";
    /// <summary>Sidebar with labels.</summary>
    public bool WideSide => Wide && !S.NavSlim;
    public double SideW => !ShowSide ? 8 : WideSide ? 216 : 64;
    public const double QueueW = 324, TitleH = 48;
    public double FootH => Compact ? 72 : 88;
    public double HeadH => Compact ? 56 : 72;
    /// <summary>Width of the page panel.</summary>
    public double MainW => W - SideW - 8 - (Docked ? QueueW + 8 : 0);
    public bool ShowSide => !TopLayout;
    public bool ShowQueue => (QueueOpen ?? W >= 1300) && View is not ("eq" or "tags");
    public bool Docked => ShowQueue && W >= 1200;
    public string Q => Query.Trim().ToLowerInvariant();

    /// <summary>Anything on the page may have changed: the window draws itself again.</summary>
    public event Action? Changed;
    /// <summary>Only what floats above the page changed (menu, toast, cards): the page stays as it is.</summary>
    public event Action? OverChanged;
    /// <summary>Only the player bar changed (volume).</summary>
    public event Action? BarChanged;
    public event Action? ThemeChanged;
    public event Action? PosChanged;
    public event Action? TrackStarted;
    public event Action<bool, bool>? MiniChanged; // mini, art

    public AppState(Player p, Settings s, string root)
    {
        P = p; S = s; LibraryRoot = root;
        P.Changed += Touch;
        P.VolumeChanged += () => Touch(Part.Bar);
        P.Notify += OnNotice;
        P.TrackChanged += () => TrackStarted?.Invoke();
        P.AllSongs = () => SortRows(Lib.Tracks.ToList(), S.SortKey, S.SortDir);
        MiniArt = s.MiniArt;
        QueueOpen = s.QueueOpen;
        P.KeepHistory = s.KeepHistory;
        foreach (var f in Lib.Top) ApplySort(f);
        View = new[] { s.StartPage, s.LastView, s.Nav[0] }.First(v => v != null && Pages.Any(x => x.Key == v))!;
        if (s.FlowAlbum != null) FlowTo(s.FlowAlbum);
        PickDefaults();
    }

    [Flags] enum Part { None = 0, Over = 1, Bar = 2, All = 4 }
    Part dirty; bool pending;
    /// <summary>Schedules one rebuild for everything changed since the last one.</summary>
    public void Touch() => Touch(Part.All);
    public void TouchOver() => Touch(Part.Over);
    void Touch(Part part)
    {
        dirty |= part;
        if (pending) return;
        pending = true;
        if (Dispatcher.UIThread.CheckAccess() && Immediate) { Flush(); return; }
        // before the next frame, but after everything that is already waiting to change something
        Dispatcher.UIThread.Post(Flush, DispatcherPriority.Background);
    }
    void Flush()
    {
        var d = dirty; dirty = Part.None; pending = false;
        if (d.HasFlag(Part.All)) { Changed?.Invoke(); return; }
        if (d.HasFlag(Part.Bar)) BarChanged?.Invoke();
        if (d.HasFlag(Part.Over)) OverChanged?.Invoke();
    }
    /// <summary>Draws what is waiting now: for a new window size, so no frame shows the old layout in it.</summary>
    public void FlushNow() { if (pending) Flush(); }
    /// <summary>Tests set this so a change rebuilds before the next line runs.</summary>
    public bool Immediate { get; set; }

    public void FirePos() => PosChanged?.Invoke();

    /// <summary>Counts "visits": a new view or a new search starts a new one (drops the favourites hold).</summary>
    public void NoteVisit()
    {
        var vkey = (Q.Length > 0 ? "q:" : "") + View;
        if (vkey != lastVkey) { Visit++; lastVkey = vkey; Picked.Clear(); }
        if (PageKey != lastPageKey) { lastPageKey = PageKey; Picked.Clear(); }
        NoteLocation();
    }

    // ------------------------------------------------------------ back and forward

    sealed record Loc(string View, string? Sel, string? Album, string Path);
    readonly List<Loc> trail = new(); int trailAt = -1;
    Loc Here() => View == "folders" ? new(View, Sel?.Path, Sel?.Type == FolderType.Artist ? Album?.Folder.Path : null, string.Join("/", FPath)) : new(View, null, null, "");

    void NoteLocation()
    {
        if (Q.Length > 0) return;
        var h = Here();
        if (trailAt >= 0 && trail[trailAt] == h) return;
        trail.RemoveRange(trailAt + 1, trail.Count - trailAt - 1);
        trail.Add(h);
        if (trail.Count > 100) trail.RemoveAt(0);
        trailAt = trail.Count - 1;
    }

    public bool CanBack => trailAt > 0 || Q.Length > 0;
    public bool CanForward => trailAt < trail.Count - 1;
    public void Back() { if (Q.Length > 0) { SetQuery(""); return; } if (trailAt > 0) GoLoc(trail[--trailAt]); }
    public void Forward() { if (CanForward) GoLoc(trail[++trailAt]); }

    void GoLoc(Loc l)
    {
        View = l.View; Query = ""; Menu = null;
        if (l.View == "folders" && Lib.Top.FirstOrDefault(f => f.Path == l.Sel) is { } top)
        {
            Sel = top; Level = 2;
            FPath = l.Path.Length == 0 ? new() : l.Path.Split('/').Select(int.Parse).ToList();
            if (l.Album != null) Album = Lib.Albums.FirstOrDefault(a => a.Folder.Path == l.Album) ?? Album;
        }
        trail[trailAt] = Here(); // the folder may be gone by now
        Touch();
    }

    // ------------------------------------------------------------ sidebar pages and pins

    public sealed record Page(string Key, string Name, string Icon, string About);
    public static readonly Page[] Pages =
    {
        new("albums", "Albums", "albums", "All albums as a grid or Cover Flow"),
        new("flow", "Cover Flow", "flow", "Cover Flow as its own page"),
        new("folders", "Folders", "folder", "Your music the way it is on disk"),
        new("songs", "Songs", "songs", "Every song in one table"),
        new("favs", "Favourites", "heart", "Songs you gave a heart, first among the playlists"),
        new("recent", "Recently added", "clock", "The newest 200 files"),
        new("most", "Most played", "chart", "Songs by play count"),
    };
    public IEnumerable<Page> NavPages => S.Nav.Select(k => Pages.FirstOrDefault(p => p.Key == k)).OfType<Page>();
    public bool IsListView => View is "songs" or "favs" or "recent" or "most";

    public void ToggleNav(string key)
    {
        if (!S.Nav.Remove(key))
        {
            // back to its usual place: after the nearest page that comes before it in the standard order
            var std = Pages.Select(p => p.Key).ToList(); var at = 0;
            for (int i = std.IndexOf(key) - 1; i >= 0; i--) { var j = S.Nav.IndexOf(std[i]); if (j >= 0) { at = j + 1; break; } }
            S.Nav.Insert(at, key); S.FavsLast();
        }
        else if (S.Nav.Count == 0) { S.Nav.Add(key); ShowToast(new Notice("info", "The sidebar needs at least one page", "Add another one first")); }
        S.Save(); Touch();
    }
    public void MoveNav(string key, int to)
    {
        var from = S.Nav.IndexOf(key); if (from < 0) return;
        S.Nav.RemoveAt(from); if (from < to) to--;
        S.Nav.Insert(Math.Clamp(to, 0, S.Nav.Count), key); S.FavsLast();
        S.Save(); Touch();
    }

    string PinKey(FolderNode f) => Path.GetRelativePath(LibraryRoot, f.Path).Replace('\\', '/');
    public bool IsPinned(FolderNode f) => S.Pins.Contains(PinKey(f));
    public void TogglePin(FolderNode f)
    {
        var k = PinKey(f);
        if (!S.Pins.Remove(k)) S.Pins.Add(k);
        S.Save(); Touch();
    }
    public List<FolderNode> Pinned()
    {
        FolderNode? Find(string key)
        {
            FolderNode? n = Lib.RootNode;
            foreach (var part in key.Split('/')) { n = n.Kids.FirstOrDefault(k => string.Equals(k.Name, part, StringComparison.OrdinalIgnoreCase)); if (n == null) return null; }
            return n;
        }
        return S.Pins.Select(Find).OfType<FolderNode>().ToList();
    }
    /// <summary>Opens any folder on the Folders page.</summary>
    public void OpenFolder(FolderNode f)
    {
        if (f.Album != null) { GoAlbumInFolders(f.Album); return; }
        View = "folders"; Sel = f.Top; FPath = f == f.Top ? new() : f.IndexPath.ToList(); Level = 2; Query = "";
        if (Sel.Type == FolderType.Artist) Album = Lib.Artists.FirstOrDefault(a => a.Folder == Sel)?.Albums.LastOrDefault();
        Touch();
    }

    // ------------------------------------------------------------ albums in the chosen order

    (Library lib, string key, List<Album> list)? albumCache;
    public List<Album> AlbumList()
    {
        var key = S.AlbumSort + (S.AlbumSort == "plays" ? P.Data.Plays.Values.Sum() : 0);
        if (albumCache is { } c && c.lib == Lib && c.key == key) return c.list;
        var cc = StringComparer.CurrentCultureIgnoreCase;
        IEnumerable<Album> q = Lib.Albums;
        q = S.AlbumSort switch
        {
            "title" => q.OrderBy(a => a.Name, cc),
            "year" => q.OrderByDescending(a => a.Year),
            "added" => q.OrderByDescending(a => a.Tracks.Count > 0 ? a.Tracks.Max(t => t.Added) : default),
            "plays" => q.OrderByDescending(a => a.Tracks.Sum(P.PlaysOf)),
            _ => q,
        };
        var list = q.ToList();
        albumCache = (Lib, key, list);
        return list;
    }
    /// <summary>The album in the middle of Cover Flow, by its folder: album numbers change when the library or the order does.</summary>
    public string? FlowAlbum => AlbumList().ElementAtOrDefault(Cf) is { } a ? PinKey(a.Folder) : null;
    void FlowTo(string? folder)
    {
        var i = folder == null ? -1 : AlbumList().FindIndex(a => PinKey(a.Folder) == folder);
        Cf = i >= 0 ? i : Math.Clamp(Cf, 0, Math.Max(0, Lib.Albums.Count - 1));
    }
    public void SortAlbums(string key)
    {
        var cur = AlbumList().ElementAtOrDefault(Cf);
        S.AlbumSort = key; S.Save();
        if (cur != null) Cf = Math.Max(0, AlbumList().IndexOf(cur));
        Touch();
    }

    // ------------------------------------------------------------ song lists

    /// <summary>Sort of the Favourites, Recently added and Most played pages: their own order until a column is clicked.</summary>
    public readonly Dictionary<string, (string Key, int Dir)> ListSort = new();
    public (string Key, int Dir) SortOf(string view) => view == "songs" ? (S.SortKey, S.SortDir) : ListSort.TryGetValue(view, out var v) ? v : ("order", 1);

    public List<Track> ListRows()
    {
        var rows = View switch
        {
            "favs" => FavList(),
            "recent" => Lib.Tracks.OrderByDescending(t => t.Added).Take(200).ToList(),
            "most" => Lib.Tracks.Where(t => P.PlaysOf(t) > 0).OrderByDescending(P.PlaysOf).Take(200).ToList(),
            _ => Lib.Tracks.ToList(),
        };
        var (k, d) = SortOf(View);
        return k == "order" && d == 1 ? rows : SortRows(rows, k, d);
    }

    // ---- selecting several songs with Ctrl and Shift
    public readonly HashSet<Track> Picked = new();
    /// <summary>Ctrl and Shift as they were at the last press (set by the window).</summary>
    public Avalonia.Input.KeyModifiers Mods;
    Track? anchor, lastClick; DateTime lastClickAt;

    /// <summary>A click on a song row anywhere: plays it, or selects it when songs play on a double click.</summary>
    public void ClickSong(Track t, List<Track>? list = null, Action? play = null)
    {
        bool ctrl = Mods.HasFlag(Avalonia.Input.KeyModifiers.Control), shift = Mods.HasFlag(Avalonia.Input.KeyModifiers.Shift);
        play ??= () => P.PlayScoped(t);
        if (shift && list != null && anchor != null && list.IndexOf(anchor) is var a and >= 0)
        {
            var b = list.IndexOf(t); if (!ctrl) Picked.Clear();
            for (int i = Math.Min(a, b); i <= Math.Max(a, b); i++) Picked.Add(list[i]);
            Touch(); return;
        }
        if (ctrl && list != null) { if (!Picked.Remove(t)) Picked.Add(t); anchor = t; Touch(); return; }
        anchor = t;
        var twice = lastClick == t && (DateTime.UtcNow - lastClickAt).TotalMilliseconds < 500;
        lastClick = t; lastClickAt = DateTime.UtcNow;
        if (S.OneClick) { Picked.Clear(); play(); }
        else if (twice) { lastClick = null; Picked.Clear(); play(); }
        else { Picked.Clear(); Picked.Add(t); Touch(); }
    }

    /// <summary>The song whose details are shown.</summary>
    public Track? Info;
    public void ShowInfo(Track t) { Info = t; Menu = null; TouchOver(); }

    public void ClearHistory()
    {
        var was = P.ClearHistory(); if (was.Count == 0) return;
        void Keep() { P.SaveTo(S); S.Save(); }
        Keep();
        ShowToast(new Notice("ok", "History cleared", was.Count == 1 ? "1 song" : was.Count + " songs", "Undo", () => { P.RestoreHistory(was); Keep(); }, Ms: 7000));
    }
    public void ClearUpNext()
    {
        var was = P.UserQ.ToList(); if (was.Count == 0) return;
        P.ClearUser();
        ShowToast(new Notice("ok", "Up Next cleared", was.Count == 1 ? "1 song" : was.Count + " songs", "Undo", () => P.RestoreUser(was), Ms: 7000));
    }
    public void CopyText(string text, string what)
    {
        Copy?.Invoke(text);
        ShowToast(new Notice("ok", what + " copied", text));
    }
    public Action<string>? Copy;
    /// <summary>Open topic of the Settings page.</summary>
    public string SettingsTab = "general";
    /// <summary>The media keys switch was used.</summary>
    public Action? MediaKeysChanged;

    public void ResetPlays()
    {
        var was = new Dictionary<string, int>(P.Data.Plays); if (was.Count == 0) return;
        P.ResetPlays();
        ShowToast(new Notice("ok", "Play counts reset", was.Values.Sum().ToString("N0") + " plays", "Undo", () => P.RestorePlays(was), Ms: 7000));
    }

    /// <summary>Changes the page key: views scroll back to the top when it changes.</summary>
    public string PageKey => string.Join("|", (Q.Length > 0 ? "q:" : "") + View, Sel?.Path, Album?.Folder.Path, string.Join("/", FPath));

    void PickDefaults()
    {
        Sel ??= Lib.Top.FirstOrDefault();
        if (Sel != null && Sel.Type == FolderType.Artist && Album == null)
            Album = Lib.Artists.FirstOrDefault(a => a.Folder == Sel)?.Albums.LastOrDefault();
    }

    // ------------------------------------------------------------ folders

    public void SetFolderType(FolderNode top, FolderType type)
    {
        try { Library.WriteFolderType(top.Path, type); }
        catch (Exception e) { ShowToast(new Notice("miss", "Couldn't save the folder type", e.Message)); return; }
        var word = type == FolderType.Artist ? "an artist folder" : type == FolderType.Playlist ? "a playlist" : "a plain folder";
        var name = top.Name;
        Rescan(quiet: true, after: () =>
        {
            Sel = Lib.Top.FirstOrDefault(t => t.Path == top.Path) ?? Sel; FPath = new(); Level = 1;
            if (Sel?.Type == FolderType.Artist) Album = Lib.Artists.FirstOrDefault(a => a.Folder == Sel)?.Albums.LastOrDefault();
            ShowToast(new Notice("ok", name + " is now " + word, "Saved with the folder, so it syncs to your other devices"));
        });
    }

    public void PickFolder(FolderNode top)
    {
        Sel = top; FPath = new(); Level = 1;
        if (top.Type == FolderType.Artist) Album = Lib.Artists.FirstOrDefault(a => a.Folder == top)?.Albums.LastOrDefault();
        Touch();
    }

    public FolderNode Node => Sel?.At(FPath) ?? Lib.RootNode;

    // ------------------------------------------------------------ views

    public void GoView(string v)
    {
        Log.Note("page " + v);
        if (v == "albums" && S.AlbumMode == "flow") v = "flow";
        PrevView = View == "settings" ? PrevView : View;
        View = v; Query = ""; Menu = null;
        Touch();
    }

    public void ToggleSettings()
    {
        if (View == "settings" && Q.Length == 0) View = PrevView;
        else { PrevView = View == "settings" ? PrevView : View; View = "settings"; Query = ""; }
        Touch();
    }

    public void SetQuery(string q) { if (q == Query) return; Query = q; SearchPick = 0; SearchNav = false; Touch(); }
    /// <summary>The highlighted search result; SearchNav: the arrow keys picked it, so Space plays it instead of typing.</summary>
    public int SearchPick;
    public bool SearchNav;

    public void GoAlbumInFolders(Album al)
    {
        var art = Lib.ArtistOf(al);
        if (art == null) return;
        View = "folders"; Sel = art.Folder; Album = al; FPath = new(); Level = 2; Query = ""; Mini = false;
        Touch();
    }

    /// <summary>Footer: shows where the playing song lives.</summary>
    public void GoPlaying()
    {
        var t = P.Cur; if (t == null) return;
        if (Mini) ExitMini();
        if (t.Album != null) { GoAlbumInFolders(t.Album); return; }
        var top = t.Folder.Top;
        View = "folders"; Sel = top; FPath = t.Folder == top ? new() : t.Folder.IndexPath.ToList(); Level = 2; Query = "";
        Touch();
    }

    // ------------------------------------------------------------ favourites

    public void ToggleFav(Track t)
    {
        var on = P.IsFav(t);
        // in Favourites an un-hearted song stays listed until the page is drawn again
        if (on && View == "favs" && Q.Length == 0 && !(FavHold != null && favHoldVisit == Visit)) { FavHold = P.Favs(); favHoldVisit = Visit; }
        P.ToggleFav(t);
    }

    public List<Track> FavList()
    {
        var favs = P.Favs();
        if (View == "favs" && FavHold != null && favHoldVisit == Visit)
            return FavHold.Concat(favs.Where(f => !FavHold.Contains(f))).ToList();
        return favs;
    }

    // ------------------------------------------------------------ sorting

    public List<Track> SortRows(List<Track> rows, string key, int dir)
    {
        var order = rows.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i);
        var favs = new HashSet<string>(P.Data.Favs);
        var cc = StringComparer.CurrentCultureIgnoreCase;
        Comparison<Track> cmp = key switch
        {
            "order" => (a, b) => order[a].CompareTo(order[b]),
            "title" => (a, b) => cc.Compare(a.Title, b.Title),
            "time" => (a, b) => a.Seconds.CompareTo(b.Seconds),
            "artist" => (a, b) => Chain(cc.Compare(a.Artist, b.Artist), cc.Compare(a.AlbumName, b.AlbumName), order[a].CompareTo(order[b])),
            "genre" => (a, b) => Chain(cc.Compare(a.Genre, b.Genre), cc.Compare(a.Artist, b.Artist)),
            "album" => (a, b) => Chain(cc.Compare(a.AlbumName, b.AlbumName), order[a].CompareTo(order[b])),
            "format" => (a, b) => Chain(cc.Compare(a.Format, b.Format), cc.Compare(a.Artist, b.Artist)),
            "fav" => (a, b) => Chain((favs.Contains(b.Key) ? 1 : 0) - (favs.Contains(a.Key) ? 1 : 0), cc.Compare(a.Artist, b.Artist)),
            "plays" => (a, b) => P.PlaysOf(b).CompareTo(P.PlaysOf(a)),
            _ => (a, b) => 0,
        };
        var list = rows.ToList();
        // stable sort
        var idx = list.Select((t, i) => (t, i)).ToList();
        idx.Sort((x, y) => { var c = cmp(x.t, y.t) * dir; return c != 0 ? c : x.i.CompareTo(y.i); });
        return idx.Select(x => x.t).ToList();
    }
    static int Chain(params int[] c) { foreach (var x in c) if (x != 0) return x; return 0; }

    public void SortBy(string k)
    {
        if (View is "favs" or "recent" or "most") { var (key, dir) = SortOf(View); ListSort[View] = (k, key == k ? -dir : 1); Touch(); return; }
        S.SortDir = S.SortKey == k ? -S.SortDir : 1;
        S.SortKey = k; S.Save(); Touch();
    }

    public void SetTheme(string theme) { if (S.Theme == theme) return; S.Theme = theme; S.Save(); ThemeChanged?.Invoke(); }

    // ------------------------------------------------------------ toasts and side status

    CancellationTokenSource? toastCts, sideCts;

    void OnNotice(Notice n)
    {
        if (n.Kind == "miss") Log.Note("notice: " + (n.Title.StartsWith("Can't play") ? "can't play a song" : "problem") + ", " + n.Body);
        if (n.Side) Status(n.Kind == "miss" && n.ActLabel == "Rescan" ? n with { Act = () => Rescan() } : n, n.Ms);
        else ShowToast(n);
    }

    public void ShowToast(Notice n)
    {
        toastCts?.Cancel(); toastCts = new();
        Toast = n; TouchOver();
        var tok = toastCts.Token;
        DispatcherTimer.RunOnce(() => { if (!tok.IsCancellationRequested) HideToast(); }, TimeSpan.FromMilliseconds(n.Ms > 0 ? n.Ms : 3200));
    }
    public void HideToast() { toastCts?.Cancel(); if (Toast == null) return; Toast = null; TouchOver(); }

    public void Status(Notice n, int ms)
    {
        sideCts?.Cancel(); sideCts = new();
        Side = n; Touch();
        if (ms > 0) { var tok = sideCts.Token; DispatcherTimer.RunOnce(() => { if (!tok.IsCancellationRequested) HideStatus(); }, TimeSpan.FromMilliseconds(ms)); }
    }
    public void HideStatus() { sideCts?.Cancel(); if (Side == null) return; Side = null; Touch(); }

    // ------------------------------------------------------------ menus

    /// <summary>Opens a menu at a window point, kept inside the window (250 px wide, about h tall).</summary>
    public void OpenMenu(MenuSpec m, Point at, double h = 400)
    {
        Log.Note("menu");
        m.X = Math.Max(8, Math.Min(at.X, W - 262));
        m.Y = Math.Max(8, Math.Min(at.Y, H - h));
        Menu = m; TouchOver();
    }
    public void CloseMenu() { if (Menu == null) return; Menu = null; TouchOver(); }
    public void CloseCard() { Info = null; Ask = null; TouchOver(); }

    // ------------------------------------------------------------ queue panel

    public void ToggleQueue()
    {
        QueueOpen = !ShowQueue;
        S.QueueOpen = QueueOpen; S.Save();
        Touch();
    }

    // ------------------------------------------------------------ mini player

    public void ToMini() { Log.Note("mini player"); Mini = true; Menu = null; S.Mini = true; Touch(); MiniChanged?.Invoke(true, MiniArt); FlushNow(); }
    public void ExitMini() { Log.Note("full window"); Mini = false; S.Mini = false; Touch(); MiniChanged?.Invoke(false, MiniArt); FlushNow(); }
    public void ToggleArt() { MiniArt = !MiniArt; S.MiniArt = MiniArt; S.Save(); Touch(); MiniChanged?.Invoke(true, MiniArt); }

    // ------------------------------------------------------------ files

    /// <summary>What the program for files is called here.</summary>
    public static readonly string FileManager = OperatingSystem.IsWindows() ? "File Explorer" : "the file manager";

    public async void ShowInFileManager(string path)
    {
        try
        {
            if (OperatingSystem.IsLinux()) await Linux.ShowFile(path);
            else if (File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true });
            else if (Directory.Exists(path)) Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            ShowToast(new Notice("ok", "Opened in " + FileManager, path));
        }
        catch (Exception e) { ShowToast(new Notice("miss", "Couldn't open " + FileManager, e.Message)); }
    }

    // ---- tag editor page
    public List<Track> TagTracks = new();
    public string TagTitle = "";
    public int TagPick;
    /// <summary>Files on the page that are not ticked (paths): the big button and Next leave them alone.</summary>
    public readonly HashSet<string> TagSkip = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Where each file (key) stood when the page was opened, for "List order".</summary>
    public Dictionary<string, int> TagOrder = new();
    public bool TagSorted;
    /// <summary>Counts renamed files: a scan that began before has the old names and is done again.</summary>
    public int FilesMoved;

    public void SetCleanRules(List<string> rules)
    {
        S.CleanRules = rules; S.Save(); NameRules.Set(rules);
        Views.TagEditorView.Forget();
        Touch(); Rescan(quiet: true);
    }

    /// <summary>Opens the tag editor page for these files.</summary>
    public void EditTags(IEnumerable<Track> tracks, string title)
    {
        TagTracks = tracks.ToList(); TagTitle = title; TagPick = 0; TagSkip.Clear(); TagSorted = false;
        TagOrder = TagTracks.Select((t, i) => (t.Key, i)).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.First().i);
        PrevView = View == "settings" || View == "tags" || View == "eq" ? PrevView : View;
        View = "tags"; Query = ""; Menu = null;
        Touch();
    }

    /// <summary>Opens the full equalizer page.</summary>
    public void OpenEq()
    {
        PrevView = View == "settings" || View == "tags" || View == "eq" ? PrevView : View;
        View = "eq"; Query = ""; Menu = null;
        Touch();
    }

    // ------------------------------------------------------------ scanning

    Task? scanTask;
    public Func<string, Library> Scanner { get; set; } = root => Library.Scan(root);

    /// <summary>Scans in the background, then swaps the library in and says what changed.</summary>
    public void Rescan(bool quiet = false, Action? after = null)
    {
        // one at a time; a scan asked for meanwhile still runs after, since folders may have changed in between
        if (scanTask != null && !scanTask.IsCompleted)
        {
            if (after != null || !quiet) scanTask.ContinueWith(_ => Dispatcher.UIThread.Post(() => Rescan(quiet, after)));
            return;
        }
        Scanning = true;
        // a quiet look for changes says nothing, unless the page is waiting for its first songs
        if (!quiet) Status(new Notice("scan", "Scanning library…", LibraryRoot), 0);
        else if (Lib.Tracks.Count == 0 || S.NavRescan) Touch();
        var before = Lib.Tracks.Select(t => t.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var root = LibraryRoot; var began = DateTime.UtcNow; var moved = FilesMoved;
        scanTask = Task.Run(() => Scanner(root)).ContinueWith(t =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                Scanning = false;
                if (t.Exception != null) { Log.Error("scan", t.Exception); Status(new Notice("miss", "Scan failed", t.Exception.InnerException?.Message ?? "Unknown error"), 9000); return; }
                Log.Time("scan", (DateTime.UtcNow - began).TotalMilliseconds);
                if (moved != FilesMoved) { scanTask = null; Rescan(quiet, after); return; }
                var lib = t.Result;
                // nothing is different: the page doesn't have to be drawn again
                if (quiet && after == null && lib.Fingerprint == Lib.Fingerprint) { if (S.NavRescan) Touch(); return; }
                Swap(lib, draw: false); // drawn once, at the end
                var now = lib.Tracks.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var added = lib.Tracks.Where(x => !before.Contains(x.Key)).ToList();
                var removed = before.Count(k => !now.Contains(k));
                after?.Invoke();
                if (added.Count == 0 && removed == 0)
                {
                    if (!quiet) Status(new Notice("ok", "Library is up to date", "No changes found"), 3000);
                    else HideStatusIfScan();
                }
                else
                {
                    var where = added.GroupBy(x => x.Folder).OrderByDescending(g => g.Count()).FirstOrDefault();
                    var parts = new List<string>();
                    if (added.Count > 0) parts.Add(added.Count + " new" + (where != null ? " in " + RelFolder(where.Key) : ""));
                    if (removed > 0) parts.Add(removed + " removed");
                    var firstNew = added.FirstOrDefault();
                    Status(new Notice("ok", "Library updated", string.Join(", ", parts), firstNew != null ? "Show" : null,
                        firstNew != null ? () => { ShowTrackFolder(firstNew); HideStatus(); } : null), 7000);
                }
                Touch();
            });
        });
    }

    void HideStatusIfScan() { if (Side?.Kind == "scan") HideStatus(); }

    string RelFolder(FolderNode f) => Path.GetRelativePath(LibraryRoot, f.Path).Replace("\\", " / ");

    public void ShowTrackFolder(Track t)
    {
        if (t.Album != null) { GoAlbumInFolders(t.Album); return; }
        var top = t.Folder.Top;
        View = "folders"; Sel = top; FPath = t.Folder == top ? new() : t.Folder.IndexPath.ToList(); Level = 2; Query = "";
        Touch();
    }

    /// <summary>Puts a freshly scanned library in place and keeps selections pointing at the same folders.</summary>
    public void Swap(Library lib, bool draw = true)
    {
        var selPath = Sel?.Path; var alPath = Album?.Folder.Path; var openPath = OpenAlbum?.Folder.Path; var flowAt = FlowAlbum;
        Info = null; Picked.Clear();
        P.Rebind(lib);
        foreach (var f in lib.Top) ApplySort(f);
        Sel = lib.Top.FirstOrDefault(t => t.Path == selPath) ?? lib.Top.FirstOrDefault();
        Album = lib.Albums.FirstOrDefault(a => a.Folder.Path == alPath);
        OpenAlbum = lib.Albums.FirstOrDefault(a => a.Folder.Path == openPath);
        if (Sel != null && Sel.At(FPath) == Sel && FPath.Count > 0) FPath = new();
        FlowTo(flowAt);
        PickDefaults();
        if (draw) Touch();
    }

    // ------------------------------------------------------------ playlists

    public static readonly (string Key, string Name)[] PlaylistSorts = { ("added", "Date added"), ("title", "Title"), ("artist", "Artist"), ("time", "Length"), ("own", "Saved order") };
    /// <summary>Order of a playlist and its direction: newest first until changed.</summary>
    public (string Key, int Dir) PlaylistSort(FolderNode f)
    {
        var v = S.PlaylistSort.TryGetValue(PinKey(f), out var x) ? x : "-added";
        return v.StartsWith('-') ? (v[1..], -1) : (v, 1);
    }
    /// <summary>Sorts a playlist; choosing the same order again turns it round.</summary>
    public void SortPlaylist(FolderNode f, string key)
    {
        var (k, d) = PlaylistSort(f);
        var dir = k == key && key != "own" ? -d : key == "added" ? -1 : 1;
        S.PlaylistSort[PinKey(f)] = (dir < 0 ? "-" : "") + key; S.Save();
        ApplySort(f); Touch();
    }
    void ApplySort(FolderNode f)
    {
        f.Sorted = null;
        if (f.Type != FolderType.Playlist) return;
        var (k, d) = PlaylistSort(f); var all = f.AllList();
        if (k == "added")
        {
            var linked = f.Links.Where(l => l.Track != null).GroupBy(l => l.Track!).ToDictionary(g => g.Key, g => g.First().Added);
            DateTime At(Track t) => linked.TryGetValue(t, out var a) ? a : t.Added;
            all = (d < 0 ? all.OrderByDescending(At) : all.OrderBy(At)).ToList();
        }
        else if (k != "own") all = SortRows(all, k, d);
        f.Sorted = all;
    }

    public List<FolderNode> Playlists => Lib.Top.Where(f => f.Type == FolderType.Playlist).ToList();

    /// <summary>A small card that asks for a name.</summary>
    public sealed class NameCard { public required string Title; public required Avalonia.Controls.TextBox Box; public required Action<string> Done; public string Ok = "Create"; }
    public NameCard? Ask;

    public void AskNewPlaylist(List<Track>? songs = null)
    {
        Menu = null;
        Ask = new NameCard { Title = "New playlist", Box = Shell.NameBox("Name"), Done = n => NewPlaylist(n, songs) };
        TouchOver();
    }

    /// <summary>A playlist is a folder in the library. songs are linked from where they are, not copied.</summary>
    public void NewPlaylist(string name, List<Track>? songs = null)
    {
        name = string.Concat(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).TrimEnd('.', ' ').TrimStart('.');
        if (name.Length == 0) return;
        var dir = Path.Combine(LibraryRoot, name);
        if (Directory.Exists(dir)) { ShowToast(new Notice("miss", "There is already a folder called " + name, "Pick another name")); return; }
        try
        {
            Directory.CreateDirectory(dir);
            Library.WriteFolderType(dir, FolderType.Playlist);
            if (songs is { Count: > 0 }) PlaylistFile.Write(dir, songs.Distinct().Select(t => new PlaylistLink { Rel = PlaylistFile.RelOf(dir, t), Added = DateTime.Now, Track = t }));
        }
        catch (Exception e) { ShowToast(new Notice("miss", "Couldn't make the playlist", e.Message)); return; }
        CloseCard();
        Rescan(quiet: true, after: () =>
        {
            if (Lib.Top.FirstOrDefault(t => t.Path == dir) is not { } f) return;
            if (songs == null) { View = "folders"; Query = ""; PickFolder(f); }
            else ShowToast(new Notice("ok", "Added to " + f.Name, Menus.Songs(f.AllCount())));
        });
    }

    public void AddToPlaylist(FolderNode f, List<Track> songs)
    {
        var have = f.All().ToHashSet();
        var add = songs.Distinct().Where(t => !have.Contains(t)).ToList();
        if (add.Count == 0) { ShowToast(new Notice("info", "Already in " + f.Name, songs.Count == 1 ? songs[0].Title : Menus.Songs(songs.Count))); return; }
        var links = add.Select(t => new PlaylistLink { Rel = PlaylistFile.RelOf(f.Path, t), Added = DateTime.Now, Track = t }).ToList();
        if (ChangeLinks(f, l => l.AddRange(links))) ShowToast(new Notice("ok", "Added to " + f.Name, add.Count == 1 ? add[0].Title : Menus.Songs(add.Count)));
    }
    public void RemoveFromPlaylist(FolderNode f, Track t)
    {
        var was = f.Links.ToList();
        if (ChangeLinks(f, l => l.RemoveAll(x => x.Track == t)))
            ShowToast(new Notice("ok", "Removed from " + f.Name, t.Title, "Undo", () => { if (Lib.Top.FirstOrDefault(x => x.Path == f.Path) is { } now) ChangeLinks(now, l => { l.Clear(); l.AddRange(was); }); }, Ms: 7000));
    }
    bool ChangeLinks(FolderNode f, Action<List<PlaylistLink>> change)
    {
        var next = f.Links.ToList(); change(next);
        foreach (var l in next) if (l.Track != null) l.Track = Lib.Find(l.Track.Key); // the library may have been read again since
        try { PlaylistFile.Write(f.Path, next); }
        catch (Exception e) { ShowToast(new Notice("miss", "Couldn't save the playlist", e.Message)); return false; }
        f.Links.Clear(); f.Links.AddRange(next); ApplySort(f); Touch();
        return true;
    }

    // ------------------------------------------------------------ which folders are read

    /// <summary>Folders opened in the list of folders to read (Settings).</summary>
    public readonly HashSet<string> IndexOpen = new(StringComparer.OrdinalIgnoreCase);
    DispatcherTimer? indexTimer;
    public void SetIndexed(string dir, bool on)
    {
        var f = new FolderFilter(S.SkipFolders);
        f.Set(dir, on, Library.SafeDirs);
        S.SkipFolders = f.Skipped; S.Save(); Touch();
        // several ticks in a row make one scan
        indexTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(700), DispatcherPriority.Normal, (_, _) => { indexTimer!.Stop(); Rescan(); });
        indexTimer.Stop(); indexTimer.Start();
    }

    // ------------------------------------------------------------ the tray icon

    public static readonly (string Key, string Name)[] TrayActions = { ("show", "Open Vinyl"), ("play", "Play or pause"), ("next", "Next song"), ("prev", "Previous song"), ("mini", "Mini player"), ("none", "Nothing") };

    // ------------------------------------------------------------ watching

    FileSystemWatcher? watcher;
    DispatcherTimer? watchDebounce;

    public void Watch(bool on)
    {
        watcher?.Dispose(); watcher = null;
        if (!on || !Directory.Exists(LibraryRoot)) return;
        watcher = new FileSystemWatcher(LibraryRoot) { IncludeSubdirectories = true, EnableRaisingEvents = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
        void Kick(object? _, FileSystemEventArgs e)
        {
            if (e.FullPath.Contains(Path.DirectorySeparatorChar + ".vinyl")) return;
            // a folder "changes" whenever something in it does, Vinyl's own notes included; the file itself is reported too
            if (e.ChangeType == WatcherChangeTypes.Changed && Directory.Exists(e.FullPath)) return;
            Dispatcher.UIThread.Post(() =>
            {
                watchDebounce ??= new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => { watchDebounce!.Stop(); Rescan(quiet: true); });
                watchDebounce.Stop(); watchDebounce.Start();
            });
        }
        watcher.Created += Kick; watcher.Deleted += Kick; watcher.Renamed += (s, e) => Kick(s, e); watcher.Changed += Kick;
    }

    // ------------------------------------------------------------ switching the library folder (settings)

    /// <summary>Fires after the library folder changed (its LibraryData is loaded; the scan follows).</summary>
    public event Action? LibraryChanged;

    /// <summary>Points Vinyl at another music folder: loads that folder's favourites/plays/EQ, re-points the watcher and scans it.</summary>
    public void SwitchLibrary(string root)
    {
        root = Path.GetFullPath(root);
        if (string.Equals(root.TrimEnd('\\', '/'), LibraryRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return;
        P.Data.Save();
        LibraryRoot = root;
        S.LibraryPath = root; S.Save();
        P.SetData(LibraryData.Load(root));
        Sel = null; Album = null; OpenAlbum = null; FPath = new(); Level = 0; Cf = 0; FavHold = null;
        Watch(S.Watch);
        LibraryChanged?.Invoke();
        void Go()
        {
            Scanning = true;
            Status(new Notice("scan", "Scanning library…", root), 0);
            scanTask = Task.Run(() => Scanner(root)).ContinueWith(t => Dispatcher.UIThread.Post(() =>
            {
                Scanning = false;
                if (t.Exception != null) { Status(new Notice("miss", "Scan failed", t.Exception.InnerException?.Message ?? "Unknown error"), 9000); return; }
                if (LibraryRoot != root) return; // switched again meanwhile
                Swap(t.Result);
                Status(new Notice("ok", "Library loaded", t.Result.Tracks.Count.ToString("N0") + " songs in " + root), 5000);
                Touch();
            }));
        }
        // a scan of the old folder may still be running: scan the new one after it
        if (scanTask != null && !scanTask.IsCompleted) scanTask.ContinueWith(_ => Dispatcher.UIThread.Post(Go));
        else Go();
        Touch();
    }
}
