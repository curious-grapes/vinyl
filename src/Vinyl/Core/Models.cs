using System.Text.RegularExpressions;

namespace Vinyl.Core;

public enum FolderType { Artist, Playlist, Other }

/// <summary>One audio file. Instances are unique per path within a scan, so reference equality is "same song".</summary>
public sealed class Track
{
    public required string Path { get; set; }
    public required string FileName { get; set; }
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "Unknown artist";
    public string AlbumName { get; set; } = "";
    public int Year { get; set; }
    public string Format { get; set; } = "";
    public string Genre { get; set; } = "—";
    public double Seconds { get; set; }
    public int TrackNo { get; set; }
    public int BitDepth { get; set; }
    public int SampleRate { get; set; }
    public long Size { get; set; }
    /// <summary>When the file was last written (UTC ticks).</summary>
    public long Modified { get; set; }
    /// <summary>When the file came to this computer.</summary>
    public DateTime Added { get; set; }
    /// <summary>"Tagged", "From file name" or "No info".</summary>
    public string TagStatus { get; set; } = "Tagged";
    public FolderNode Folder { get; set; } = null!;
    public Album? Album { get; set; }
    /// <summary>Path relative to the library root, with forward slashes. Used as the sync key.</summary>
    public string Key { get; set; } = "";
    public string Color { get; set; } = "#4A4F57";
    public string Ini { get; set; } = "♪";
    public bool HasEmbeddedArt { get; set; }

    public bool Missing => !File.Exists(Path);
    public string FolderPath => System.IO.Path.GetDirectoryName(Path) ?? "";
    public override string ToString() => Title + " — " + Artist;
}

public sealed class FolderNode
{
    public required string Name { get; init; }
    public required string Path { get; init; }
    public FolderNode? Parent { get; init; }
    public List<FolderNode> Kids { get; } = new();
    /// <summary>Files directly in this folder, in play order (playlist order, track number or name).</summary>
    public List<Track> Files { get; } = new();
    /// <summary>Songs from other folders, for playlists.</summary>
    public List<PlaylistLink> Links { get; } = new();
    /// <summary>Everything in the chosen order, for playlists.</summary>
    public List<Track>? Sorted { get; set; }
    /// <summary>Only meaningful for top-level folders.</summary>
    public FolderType Type { get; set; }
    public bool TypeIsExplicit { get; set; }
    /// <summary>Set when this folder is an album of an artist folder.</summary>
    public Album? Album { get; set; }
    /// <summary>Index path from the top-level folder (empty for the top-level folder itself).</summary>
    public List<int> IndexPath { get; } = new();

    public FolderNode Top { get { var n = this; while (n.Parent != null && n.Parent.Parent != null) n = n.Parent; return n; } }
    public bool IsTop => Parent != null && Parent.Parent == null;

    public IEnumerable<Track> All()
    {
        if (Sorted != null) { foreach (var t in Sorted) yield return t; yield break; }
        foreach (var f in Files) yield return f;
        foreach (var l in Links) if (l.Track != null) yield return l.Track;
        foreach (var k in Kids) foreach (var t in k.All()) yield return t;
    }
    public List<Track> AllList() => All().ToList();
    public int AllCount() => Files.Count + Links.Count(l => l.Track != null) + Kids.Sum(k => k.AllCount());

    public FolderNode At(IReadOnlyList<int>? path)
    {
        var n = this;
        if (path == null) return n;
        foreach (var k in path) { if (k < 0 || k >= n.Kids.Count) break; n = n.Kids[k]; }
        return n;
    }
}

public sealed class Album
{
    public int Id { get; set; }
    public required string Name { get; init; }
    public required string Artist { get; init; }
    public int Year { get; set; }
    public string Format { get; set; } = "";
    public string Color { get; set; } = "#4A4F57";
    public string Ini { get; set; } = "♪";
    public List<Track> Tracks { get; } = new();
    public required FolderNode Folder { get; init; }
    /// <summary>A cover image file next to the tracks, or null (then the first track's embedded picture is tried).</summary>
    public string? CoverFile { get; set; }
    /// <summary>Names the cover and its version; empty without one.</summary>
    public string CoverStamp { get; set; } = "";
    /// <summary>Songs that lie loose in an artist folder and don't share an album: each has its own picture.</summary>
    public bool Loose { get; init; }
    public double TotalSeconds => Tracks.Sum(t => t.Seconds);
    public override string ToString() => Name + " — " + Artist;
}

public sealed class ArtistEntry
{
    public required string Name { get; init; }
    public required FolderNode Folder { get; init; }
    public List<Album> Albums { get; } = new();
}

public static class Fmt
{
    public static readonly string[] Palette = { "#2F5D7C", "#5E6B3A", "#7A3B5C", "#6B5A3A", "#3B3F6B", "#6B3A3A", "#3D6A6A", "#4A4F57", "#5A3F72", "#7A4E2E" };

    public static string Time(double x)
    {
        var s = Math.Max(0, (int)Math.Floor(x));
        return s / 60 + ":" + (s % 60).ToString("00");
    }

    public static string Ini(string n)
    {
        var clean = Regex.Replace(n, "[^A-Za-z0-9 ]", "");
        var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0]));
        var r = string.Concat(words);
        return r.Length > 0 ? r : "♪";
    }

    public static string Plural(int n, string one, string many) => n + " " + (n == 1 ? one : many);
}
