using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>A scanned music folder: top-level folders, artist folders with their albums, and every track.</summary>
public sealed class Library
{
    public static readonly HashSet<string> AudioExt = new(StringComparer.OrdinalIgnoreCase)
        { ".flac", ".mp3", ".m4a", ".aac", ".ogg", ".oga", ".opus", ".wav", ".wma", ".aiff", ".aif", ".ape", ".wv", ".mka" };

    public const string FolderFile = ".vinyl-folder.json";
    public const string OrderFile = ".player-order";

    public string Root { get; }
    public FolderNode RootNode { get; }
    public List<FolderNode> Top => RootNode.Kids;
    public List<Album> Albums { get; } = new();
    public List<ArtistEntry> Artists { get; } = new();
    public List<Track> Tracks { get; } = new();
    public Dictionary<string, Track> ByKey { get; } = new(StringComparer.OrdinalIgnoreCase);

    FolderFilter filter = new();

    Library(string root)
    {
        Root = root;
        RootNode = new FolderNode { Name = System.IO.Path.GetFileName(root.TrimEnd('\\', '/')), Path = root };
    }

    public static Library Empty(string root) => new(root);

    /// <summary>A file got a new name: the same song under its new path.</summary>
    internal void Renamed(Track t, string path)
    {
        ByKey.Remove(t.Key);
        t.Path = path; t.FileName = System.IO.Path.GetFileName(path);
        t.Key = System.IO.Path.GetRelativePath(Root, path).Replace('\\', '/');
        ByKey[t.Key] = t;
    }

    public Track? Find(string key) => ByKey.TryGetValue(key, out var t) ? t : null;

    public ArtistEntry? ArtistOf(Album al) => Artists.FirstOrDefault(a => a.Albums.Contains(al));

    // ---------------------------------------------------------------- scan

    public static Library Scan(string root, TagCache? cache = null, IEnumerable<string>? skip = null)
    {
        var lib = new Library(root) { filter = new FolderFilter(skip) };
        if (!Directory.Exists(root) || lib.filter.Skips(root)) return lib;
        var tops = SafeDirs(root);
        int ti = 0;
        foreach (var dir in tops)
        {
            if (lib.filter.Skips(dir)) continue;
            var node = lib.Build(dir, lib.RootNode, cache);
            if (node.AllCount() == 0 && ReadFolderType(dir) != FolderType.Playlist) continue; // a new playlist starts empty
            node.IndexPath.Clear();
            lib.RootNode.Kids.Add(node);
            ti++;
        }
        // loose files right in the root: shown as an "other" folder named after the root
        var loose = lib.filter.SkipsOwnFiles(root) ? new() : SafeFiles(root);
        if (loose.Count > 0)
        {
            var n = new FolderNode { Name = "Loose files", Path = root, Parent = lib.RootNode, Type = FolderType.Other };
            foreach (var f in loose) n.Files.Add(lib.ReadTrack(f, n, cache));
            SortFiles(n, false);
            lib.RootNode.Kids.Add(n);
        }
        foreach (var top in lib.Top) lib.Classify(top);
        lib.BuildAlbums();
        lib.Finish();
        cache?.Save();
        return lib;
    }

    public static List<string> SafeDirs(string d)
    {
        try
        {
            return Directory.GetDirectories(d)
                .Where(x => !System.IO.Path.GetFileName(x).StartsWith('.'))
                .Where(x => (File.GetAttributes(x) & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                .OrderBy(x => System.IO.Path.GetFileName(x), StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        catch { return new(); }
    }

    static List<string> SafeFiles(string d)
    {
        try { return Directory.GetFiles(d).Where(f => AudioExt.Contains(System.IO.Path.GetExtension(f))).ToList(); }
        catch { return new(); }
    }

    FolderNode Build(string dir, FolderNode parent, TagCache? cache)
    {
        var node = new FolderNode { Name = System.IO.Path.GetFileName(dir), Path = dir, Parent = parent };
        if (!filter.SkipsOwnFiles(dir)) foreach (var f in SafeFiles(dir)) node.Files.Add(ReadTrack(f, node, cache));
        foreach (var sub in SafeDirs(dir))
        {
            if (filter.Skips(sub)) continue;
            var kid = Build(sub, node, cache);
            if (kid.AllCount() > 0) node.Kids.Add(kid);
        }
        return node;
    }

    static void SetPaths(FolderNode n)
    {
        for (int k = 0; k < n.Kids.Count; k++)
        {
            n.Kids[k].IndexPath.Clear();
            n.Kids[k].IndexPath.AddRange(n.IndexPath);
            n.Kids[k].IndexPath.Add(k);
            SetPaths(n.Kids[k]);
        }
    }

    void Classify(FolderNode top)
    {
        SetPaths(top);
        var type = ReadFolderType(top.Path);
        if (type != null) { top.Type = type.Value; top.TypeIsExplicit = true; }
        else if (File.Exists(System.IO.Path.Combine(top.Path, OrderFile))) top.Type = FolderType.Playlist;
        else if (top.Files.Count == 0 && top.Kids.Count > 0 && top.Kids.All(k => k.Files.Count > 0 || k.Kids.All(kk => kk.Kids.Count == 0))) top.Type = FolderType.Artist;
        else top.Type = FolderType.Other;
        ApplyOrder(top, top.Type);
    }

    static void ApplyOrder(FolderNode n, FolderType type)
    {
        SortFiles(n, type == FolderType.Artist);
        if (type == FolderType.Playlist)
        {
            var order = System.IO.Path.Combine(n.Path, OrderFile);
            if (File.Exists(order))
            {
                var names = File.ReadAllLines(order).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
                // .player-order may name files by their original name; match by stem so a re-encoded file keeps its place
                int Rank(Track t)
                {
                    var i = names.FindIndex(x => string.Equals(x, t.FileName, StringComparison.OrdinalIgnoreCase));
                    if (i < 0) i = names.FindIndex(x => string.Equals(System.IO.Path.GetFileNameWithoutExtension(x), System.IO.Path.GetFileNameWithoutExtension(t.FileName), StringComparison.OrdinalIgnoreCase));
                    return i < 0 ? int.MaxValue : i;
                }
                var sorted = n.Files.OrderBy(Rank).ThenBy(t => t.FileName, StringComparer.CurrentCultureIgnoreCase).ToList();
                n.Files.Clear(); n.Files.AddRange(sorted);
            }
        }
        foreach (var k in n.Kids) ApplyOrder(k, type);
    }

    static void SortFiles(FolderNode n, bool byTrackNo)
    {
        var sorted = (byTrackNo
            ? n.Files.OrderBy(t => t.TrackNo == 0 ? int.MaxValue : t.TrackNo).ThenBy(t => t.FileName, StringComparer.CurrentCultureIgnoreCase)
            : n.Files.OrderBy(t => t.FileName, StringComparer.CurrentCultureIgnoreCase)).ToList();
        n.Files.Clear(); n.Files.AddRange(sorted);
    }

    void BuildAlbums()
    {
        foreach (var top in Top.Where(t => t.Type == FolderType.Artist))
        {
            var art = new ArtistEntry { Name = top.Name, Folder = top };
            if (top.Files.Count > 0) art.Albums.Add(LooseAlbum(top));
            foreach (var kid in top.Kids)
            {
                var tracks = kid.AllList();
                if (tracks.Count == 0) continue;
                var name = tracks.GroupBy(t => t.AlbumName).Where(g => g.Key.Length > 0).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? kid.Name;
                var al = new Album
                {
                    Name = name, Artist = top.Name, Folder = kid,
                    Year = tracks.Max(t => t.Year),
                    Format = tracks.GroupBy(t => t.Format).OrderByDescending(g => g.Count()).First().Key,
                };
                al.Tracks.AddRange(tracks);
                al.CoverFile = FindCover(kid.Path); Stamp(al);
                kid.Album = al;
                foreach (var t in tracks) t.Album = al;
                art.Albums.Add(al);
            }
            art.Albums.Sort((a, b) => a.Year != b.Year ? a.Year.CompareTo(b.Year) : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            if (art.Albums.Count > 0) Artists.Add(art);
        }
        Artists.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        foreach (var a in Artists) Albums.AddRange(a.Albums);
        for (int i = 0; i < Albums.Count; i++)
        {
            var al = Albums[i];
            al.Id = i;
            al.Color = Fmt.Palette[i % Fmt.Palette.Length];
            al.Ini = Fmt.Ini(al.Name);
        }
    }

    /// <summary>Songs lying directly in an artist folder: their album when they all name the same one, else "Songs".</summary>
    static Album LooseAlbum(FolderNode top)
    {
        var names = top.Files.Select(t => t.AlbumName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var one = names.Count == 1 && names[0].Length > 0;
        if (!one) SortFiles(top, false); // track numbers of different albums say nothing here
        var al = new Album
        {
            Name = one ? names[0] : "Songs", Artist = top.Name, Folder = top, Year = one ? top.Files.Max(t => t.Year) : 0,
            Format = top.Files.GroupBy(t => t.Format).OrderByDescending(g => g.Count()).First().Key, CoverFile = FindCover(top.Path), Loose = !one,
        };
        al.Tracks.AddRange(top.Files); Stamp(al);
        foreach (var t in top.Files) t.Album = al;
        return al;
    }

    /// <summary>Which picture the album wears, and which version of it: a changed one is loaded again, the others stay in memory.</summary>
    static void Stamp(Album al)
    {
        var src = al.CoverFile ?? al.Tracks.FirstOrDefault(t => t.HasEmbeddedArt)?.Path;
        long at = 0; try { if (src != null) at = File.GetLastWriteTimeUtc(src).Ticks; } catch { }
        al.CoverStamp = src == null ? "" : src + "|" + at;
    }

    static string? FindCover(string dir)
    {
        foreach (var n in new[] { "cover", "folder", "front", "album", "Cover", "Folder" })
            foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".webp" })
            {
                var p = System.IO.Path.Combine(dir, n + ext);
                if (File.Exists(p)) return p;
            }
        return null;
    }

    void Finish()
    {
        void Walk(FolderNode n)
        {
            foreach (var t in n.Files) Tracks.Add(t);
            foreach (var k in n.Kids) Walk(k);
        }
        foreach (var top in Top) Walk(top);
        foreach (var t in Tracks)
        {
            t.Key = System.IO.Path.GetRelativePath(Root, t.Path).Replace('\\', '/');
            ByKey[t.Key] = t;
            if (t.Album != null) { t.Color = t.Album.Color; t.Ini = t.Album.Ini; }
            else
            {
                var top = t.Folder.Top;
                t.Color = top.Type == FolderType.Playlist ? "#4A3A22" : "#2E4038";
                t.Ini = Fmt.Ini(top.Name);
            }
        }
        foreach (var top in Top.Where(t => t.Type == FolderType.Playlist))
        {
            var have = top.All().ToHashSet();
            foreach (var l in PlaylistFile.Read(top.Path))
            {
                try { l.Track = Find(System.IO.Path.GetRelativePath(Root, System.IO.Path.GetFullPath(System.IO.Path.Combine(top.Path, l.Rel))).Replace('\\', '/')); } catch { }
                if (l.Track == null || have.Add(l.Track)) top.Links.Add(l);
            }
        }
        Fingerprint = Print();
    }

    /// <summary>Changes when anything a page shows did: two scans with the same one look the same.</summary>
    public string Fingerprint { get; private set; } = "";
    string Print()
    {
        var h = new HashCode(); var n = 0;
        void Walk(FolderNode f)
        {
            h.Add(f.Path); h.Add(f.Type); h.Add(f.Album?.CoverStamp);
            foreach (var t in f.Files) { h.Add(t.Path); h.Add(t.Size); h.Add(t.Modified); h.Add(t.Title); n++; }
            foreach (var l in f.Links) { h.Add(l.Rel); h.Add(l.Track != null); }
            foreach (var k in f.Kids) Walk(k);
        }
        foreach (var t in Top) Walk(t);
        return Root + "|" + n + "|" + h.ToHashCode();
    }

    // ---------------------------------------------------------------- folder type

    public static FolderType? ReadFolderType(string dir)
    {
        try
        {
            var p = System.IO.Path.Combine(dir, FolderFile);
            if (!File.Exists(p)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(p));
            if (doc.RootElement.TryGetProperty("type", out var t))
                return t.GetString() switch { "artist" => FolderType.Artist, "playlist" => FolderType.Playlist, "other" => FolderType.Other, _ => null };
        }
        catch { }
        return null;
    }

    /// <summary>Saves the type in the folder itself so it syncs with the files.</summary>
    public static void WriteFolderType(string dir, FolderType type)
    {
        var p = System.IO.Path.Combine(dir, FolderFile);
        Dictionary<string, object?> data = new();
        try { if (File.Exists(p)) data = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllText(p)) ?? new(); } catch { }
        data["type"] = type.ToString().ToLowerInvariant();
        File.WriteAllText(p, JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
    }

    // ---------------------------------------------------------------- tags

    static readonly Regex Dash = new(@"^(.+?)\s+[-–—]\s+(.+)$");
    static readonly Regex LeadNo = new(@"^(\d{1,3})[\s._-]+(.+)$");

    /// <summary>Guesses artist and title from a file name like "Artist - Title (Official Video).m4a".</summary>
    public static (string? artist, string? title, int no) ParseName(string fileName)
    {
        var stem = System.IO.Path.GetFileNameWithoutExtension(fileName).Trim();
        int no = 0;
        var m0 = LeadNo.Match(stem);
        if (m0.Success) { no = int.Parse(m0.Groups[1].Value); stem = m0.Groups[2].Value.Trim(); stem = Regex.Replace(stem, @"^[-–—]\s*", ""); }
        stem = NameRules.Clean(stem).Trim();
        var m = Dash.Match(stem);
        if (m.Success) return (m.Groups[1].Value.Trim(), m.Groups[2].Value.Trim(), no);
        if (no > 0 && stem.Length > 0 && !stem.Equals("unknown", StringComparison.OrdinalIgnoreCase)) return (null, stem, no);
        return (null, null, no);
    }

    Track ReadTrack(string path, FolderNode folder, TagCache? cache)
    {
        var fi = new FileInfo(path);
        var t = new Track { Path = path, FileName = fi.Name, Folder = folder, Size = fi.Exists ? fi.Length : 0, Modified = fi.Exists ? fi.LastWriteTimeUtc.Ticks : 0, Added = fi.Exists ? fi.CreationTime : default };
        t.Format = fi.Extension.TrimStart('.').ToUpperInvariant();
        var info = cache?.Get(path, fi) ?? TagInfo.Read(path);
        if (cache != null && info != null) cache.Put(path, fi, info);
        string? title = info?.Title, artist = info?.Artist;
        t.Seconds = info?.Seconds ?? 0;
        t.AlbumName = info?.Album ?? "";
        t.Year = info?.Year ?? 0;
        t.TrackNo = info?.TrackNo ?? 0;
        t.Genre = string.IsNullOrWhiteSpace(info?.Genre) ? "—" : info!.Genre!;
        t.BitDepth = info?.BitDepth ?? 0;
        t.SampleRate = info?.SampleRate ?? 0;
        t.HasEmbeddedArt = info?.HasArt ?? false;
        if (!string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(artist))
        {
            t.Title = title!; t.Artist = artist!; t.TagStatus = "Tagged";
        }
        else
        {
            var (pa, pt, no) = ParseName(fi.Name);
            if (t.TrackNo == 0) t.TrackNo = no;
            if (!string.IsNullOrWhiteSpace(title)) t.Title = title!;
            else if (pt != null) t.Title = pt;
            if (!string.IsNullOrWhiteSpace(artist)) t.Artist = artist!;
            else if (pa != null) t.Artist = pa;
            t.TagStatus = pa != null && pt != null ? "From file name" : "No info";
            if (string.IsNullOrEmpty(t.Title)) t.Title = "Unknown title";
            // files in an artist's folder tree belong to that artist even when untagged
            if (t.Artist == "Unknown artist" && pa == null) t.TagStatus = pt != null ? "From file name" : "No info";
        }
        return t;
    }
}

public sealed class TagInfo
{
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Genre { get; set; }
    public int Year { get; set; }
    public int TrackNo { get; set; }
    public double Seconds { get; set; }
    public int BitDepth { get; set; }
    public int SampleRate { get; set; }
    public bool HasArt { get; set; }

    public static TagInfo? Read(string path)
    {
        try
        {
            using var f = TagLib.File.Create(path);
            var tag = f.Tag;
            return new TagInfo
            {
                Title = NullIfEmpty(tag.Title),
                Artist = NullIfEmpty(tag.FirstPerformer) ?? NullIfEmpty(tag.FirstAlbumArtist),
                Album = NullIfEmpty(tag.Album),
                Genre = NullIfEmpty(tag.FirstGenre),
                Year = (int)tag.Year,
                TrackNo = (int)tag.Track,
                Seconds = f.Properties?.Duration.TotalSeconds ?? 0,
                BitDepth = f.Properties?.BitsPerSample ?? 0,
                SampleRate = f.Properties?.AudioSampleRate ?? 0,
                HasArt = tag.Pictures != null && tag.Pictures.Length > 0,
            };
        }
        catch { return null; }
    }

    static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>The first embedded picture, or null.</summary>
    public static byte[]? ReadPicture(string path)
    {
        try
        {
            using var f = TagLib.File.Create(path);
            var p = f.Tag.Pictures;
            return p != null && p.Length > 0 ? p[0].Data.Data : null;
        }
        catch { return null; }
    }
}

/// <summary>Remembers tags by path, size and modified time so a rescan only reads changed files.</summary>
public sealed class TagCache
{
    readonly string file;
    Dictionary<string, Entry> map = new(StringComparer.OrdinalIgnoreCase);
    bool dirty;
    public sealed class Entry { public long Size { get; set; } public long Ticks { get; set; } public TagInfo Info { get; set; } = new(); }

    public TagCache(string file)
    {
        this.file = file;
        try { if (File.Exists(file)) map = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(file)) ?? new(); }
        catch { map = new(); }
        map = new Dictionary<string, Entry>(map, StringComparer.OrdinalIgnoreCase);
    }

    public TagInfo? Get(string path, FileInfo fi)
        => map.TryGetValue(path, out var e) && e.Size == fi.Length && e.Ticks == fi.LastWriteTimeUtc.Ticks ? e.Info : null;

    public void Put(string path, FileInfo fi, TagInfo info)
    {
        if (map.TryGetValue(path, out var e) && e.Size == fi.Length && e.Ticks == fi.LastWriteTimeUtc.Ticks) return;
        map[path] = new Entry { Size = fi.Length, Ticks = fi.LastWriteTimeUtc.Ticks, Info = info };
        dirty = true;
    }

    public void Forget(string path) { if (map.Remove(path)) dirty = true; }

    public void Save()
    {
        if (!dirty) return;
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(map));
            dirty = false;
        }
        catch { }
    }
}
