using System.Globalization;

namespace Vinyl.Core;

/// <summary>Songs from elsewhere in the library that were added to a playlist folder. Kept in a normal .m3u8 inside that folder, so nothing is copied and other players can read it.</summary>
public static class PlaylistFile
{
    public const string Name = "vinyl-playlist.m3u8";
    const string AddedTag = "#VINYL-ADDED:";

    public static List<PlaylistLink> Read(string dir)
    {
        var list = new List<PlaylistLink>();
        try
        {
            var p = Path.Combine(dir, Name);
            if (!File.Exists(p)) return list;
            var added = File.GetLastWriteTime(p);
            foreach (var raw in File.ReadAllLines(p))
            {
                var l = raw.Trim();
                if (l.StartsWith(AddedTag)) { if (DateTime.TryParse(l[AddedTag.Length..], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d)) added = d.ToLocalTime(); }
                else if (l.Length > 0 && l[0] != '#') list.Add(new PlaylistLink { Rel = l, Added = added });
            }
        }
        catch { }
        return list;
    }

    public static void Write(string dir, IEnumerable<PlaylistLink> links)
    {
        var lines = new List<string> { "#EXTM3U" };
        foreach (var l in links)
        {
            if (l.Track is { } t) lines.Add("#EXTINF:" + (int)t.Seconds + "," + t.Artist + " - " + t.Title);
            lines.Add(AddedTag + l.Added.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture));
            lines.Add(l.Rel);
        }
        var p = Path.Combine(dir, Name); var tmp = p + ".tmp";
        File.WriteAllLines(tmp, lines); File.Move(tmp, p, true);
    }

    public static string RelOf(string dir, Track t) => Path.GetRelativePath(dir, t.Path).Replace('\\', '/');
}

public sealed class PlaylistLink
{
    public required string Rel { get; init; }
    public DateTime Added { get; init; }
    /// <summary>Null while the song can't be found; the entry is kept in the file.</summary>
    public Track? Track { get; set; }
}
