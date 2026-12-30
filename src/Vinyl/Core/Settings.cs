using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vinyl.Core;

/// <summary>Per-computer settings, in %APPDATA%\Vinyl\settings.json.</summary>
public sealed class Settings
{
    public string LibraryPath { get; set; } = "";
    public string Layout { get; set; } = "side";
    public string FolderMode { get; set; } = "columns";
    public string AlbumMode { get; set; } = "grid";
    public Dictionary<string, bool> Cols { get; set; } = new() { ["artist"] = true, ["album"] = false, ["genre"] = true, ["format"] = false, ["fav"] = true, ["plays"] = true };
    public List<string> ColOrder { get; set; } = new() { "artist", "album", "genre", "format", "plays", "fav", "time" };
    public string SortKey { get; set; } = "artist";
    public int SortDir { get; set; } = 1;
    public bool ScanOnStart { get; set; } = true;
    public bool Watch { get; set; } = true;
    public bool AutoTag { get; set; } = true;
    public bool Banner { get; set; } = true;
    public int Volume { get; set; } = 70;
    public bool Muted { get; set; }
    public bool Shuffle { get; set; }
    public string Repeat { get; set; } = "all";
    public string Scope { get; set; } = "album";
    public bool EqAuto { get; set; } = true;
    /// <summary>"cover" (from the playing album), "system" or "#RRGGBB".</summary>
    public string Accent { get; set; } = "cover";
    /// <summary>The window takes its backdrop from the playing cover.</summary>
    public bool Ambient { get; set; } = true;
    /// <summary>Pages in the sidebar, in order. Pages missing here are hidden.</summary>
    public List<string> Nav { get; set; } = new(DefaultNav);
    public static readonly string[] DefaultNav = { "folders", "albums", "songs", "favs" };
    /// <summary>The page that was open last.</summary>
    public string? LastView { get; set; }
    /// <summary>Folder of the album in the middle of Cover Flow.</summary>
    public string? FlowAlbum { get; set; }
    /// <summary>The page at start: "last" or the key of a page.</summary>
    public string StartPage { get; set; } = "last";
    public bool NavPlaylists { get; set; } = true;
    public bool NavRescan { get; set; }
    /// <summary>Icons only, even in a wide window.</summary>
    public bool NavSlim { get; set; }
    /// <summary>Folders (relative to the library) pinned to the sidebar.</summary>
    public List<string> Pins { get; set; } = new();
    public bool KeepHistory { get; set; } = true;
    /// <summary>Play a song with one click; off = double click.</summary>
    public bool OneClick { get; set; } = true;
    public bool MediaKeys { get; set; } = true;
    /// <summary>Ask GitHub for a newer version at start and once a day.</summary>
    public bool CheckUpdates { get; set; } = true;
    public bool CloseToTray { get; set; }
    /// <summary>Album order: artist, title, year, added, plays.</summary>
    public string AlbumSort { get; set; } = "artist";
    /// <summary>2 = the redesign. Older files get their untouched defaults moved over.</summary>
    public int Version { get; set; }
    public bool MinimizeToTray { get; set; }
    /// <summary>What clicks on the tray icon do: show, play, next, prev, mini, none.</summary>
    public string TrayClick { get; set; } = "";
    public string TrayDouble { get; set; } = "next";
    public string TrayMiddle { get; set; } = "play";
    /// <summary>Folders that are not read (see FolderFilter). Replaced as a whole, never changed in place: a scan may be reading it.</summary>
    public List<string> SkipFolders { get; set; } = new();
    /// <summary>Order of each playlist: "added", "title", "artist", "time" or "own", with "-" in front for the other way round.</summary>
    public Dictionary<string, string> PlaylistSort { get; set; } = new();
    /// <summary>"full" (116 px) or "compact" (56 px).</summary>
    public string BannerStyle { get; set; } = "full";
    /// <summary>The tray icon in one colour: black on a light taskbar, white on a dark one.</summary>
    public bool TrayMono { get; set; }
    /// <summary>Order of the tag editor's list, with "-" in front for the other way round.</summary>
    public string TagSort { get; set; } = "own";
    public string RenamePattern { get; set; } = FileRenamer.Default;
    /// <summary>The tag editor also renames the files it saves.</summary>
    public bool RenameOnSave { get; set; }
    /// <summary>Text that doesn't belong in a title (see NameRules).</summary>
    public List<string> CleanRules { get; set; } = new(NameRules.Default);
    public double WinW { get; set; } = 1440;
    public double WinH { get; set; } = 900;
    public int WinX { get; set; } = int.MinValue;
    public int WinY { get; set; } = int.MinValue;
    public bool Maximized { get; set; }
    /// <summary>The mini player has a place of its own.</summary>
    public int MiniX { get; set; } = int.MinValue;
    public int MiniY { get; set; } = int.MinValue;
    /// <summary>"dark" or "light".</summary>
    public string Theme { get; set; } = "dark";
    /// <summary>Draw with the graphics card. Read once, at start.</summary>
    public bool Hardware { get; set; } = true;
    public bool Mini { get; set; }
    public bool MiniArt { get; set; } = true;
    public bool? QueueOpen { get; set; }
    // where playback was
    public string? CurKey { get; set; }
    public double CurPos { get; set; }
    public string? CtxName { get; set; }
    public string? CtxScope { get; set; }
    public List<string> CtxKeys { get; set; } = new();
    public List<string> UserQ { get; set; } = new();
    public List<HistEntry> History { get; set; } = new();

    public sealed class HistEntry { public string Key { get; set; } = ""; public DateTime At { get; set; } }

    [JsonIgnore] public string FilePath { get; private set; } = "";

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static string DefaultDir => Environment.GetEnvironmentVariable("VINYL_HOME") is { Length: > 0 } h ? h
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vinyl");


    public static Settings Load(string? dir = null)
    {
        dir ??= DefaultDir;
        var p = Path.Combine(dir, "settings.json");
        Settings s;
        try { s = File.Exists(p) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(p)) ?? new() : new(); }
        catch { s = new(); }
        s.FilePath = p;
        if (s.Version < 2)
        {
            if (s.Accent == "#F2A93B") s.Accent = "cover";
            if (string.Join(",", s.ColOrder) == "time,artist,album,genre,format,fav,plays") s.ColOrder = new Settings().ColOrder;
            s.Version = 2;
        }
        // the click used to follow "Minimize to tray"
        if (s.TrayClick.Length == 0) s.TrayClick = s.Version < 3 && File.Exists(p) && !s.MinimizeToTray ? "play" : "show";
        s.Version = 3;
        s.Nav = s.Nav.Distinct().ToList();
        if (s.Nav.Count == 0) s.Nav = new(DefaultNav);
        s.FavsLast();
        foreach (var k in new Settings().ColOrder) if (!s.ColOrder.Contains(k)) s.ColOrder.Add(k);
        return s;
    }

    /// <summary>Favourites heads the playlists, so it comes after the other pages.</summary>
    public void FavsLast() { if (Nav.Remove("favs")) Nav.Add("favs"); }

    public void Save()
    {
        if (FilePath == "") return;
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Opt)); }
        catch (Exception e) { Log.Error("save settings", e); }
    }
}

/// <summary>Things that follow the music to other devices: favourites, play counts and EQ per output device.
/// Stored inside the library folder (.vinyl/library.json) so a sync tool carries it along.</summary>
public sealed class LibraryData
{
    public List<string> Favs { get; set; } = new();
    public Dictionary<string, int> Plays { get; set; } = new();
    public Dictionary<string, DeviceEq> Eq { get; set; } = new();

    public sealed class DeviceEq
    {
        public string Preset { get; set; } = "Flat";
        public bool On { get; set; } = true;
        public double Preamp { get; set; }
        public double[] Bands { get; set; } = new double[10];
        public DateTime LastSeen { get; set; }
    }

    [JsonIgnore] public string FilePath { get; private set; } = "";
    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };

    public static LibraryData Load(string libraryRoot)
    {
        var p = Path.Combine(libraryRoot, ".vinyl", "library.json");
        LibraryData d;
        try { d = File.Exists(p) ? JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(p)) ?? new() : new(); }
        catch { d = new(); }
        d.FilePath = p;
        return d;
    }

    public void Save()
    {
        if (FilePath == "") return;
        try
        {
            var dir = Path.GetDirectoryName(FilePath)!;
            if (!Directory.Exists(dir)) { var di = Directory.CreateDirectory(dir); di.Attributes |= FileAttributes.Hidden; }
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opt));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) { Log.Error("save favourites", e); }
    }
}

public static class Presets
{
    public static readonly string[] Bands = { "31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
    public static readonly Dictionary<string, double[]> All = new()
    {
        ["Flat"] = new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        ["Warm"] = new double[] { 3, 3, 2, 1, 0, 0, -1, -1, -2, -2 },
        ["Bass boost"] = new double[] { 6, 5, 4, 2, 0, 0, 0, 0, 0, 0 },
        ["Vocal"] = new double[] { -2, -2, -1, 1, 3, 4, 3, 1, 0, -1 },
        ["Treble"] = new double[] { 0, 0, 0, 0, 0, 1, 2, 4, 5, 6 },
    };
}
