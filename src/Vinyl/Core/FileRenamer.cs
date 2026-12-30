using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>Names files after their tags, from a pattern like "%artist% - %title%", and takes along what Vinyl keeps by file name.</summary>
public static class FileRenamer
{
    public const string Default = "%artist% - %title%";
    /// <summary>What a pattern can hold, in the order of TagFields.</summary>
    public static readonly string[] Words = { "%title%", "%artist%", "%album%", "%year%", "%track%" };

    /// <summary>The new file name, or null and why there is none.</summary>
    public static (string? Name, string? Problem) NameFor(string pattern, Func<int, string> value, string ext)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return (null, "The pattern is empty");
        string? problem = null; var used = 0;
        var name = Regex.Replace(pattern, "%([a-z]+)%", m =>
        {
            var k = Array.IndexOf(Words, m.Value.ToLowerInvariant());
            if (k < 0) { problem ??= m.Value + " is not a word Vinyl knows"; return ""; }
            used++;
            var v = value(k).Trim();
            if (v.Length == 0) problem ??= "Fill in the " + TagFields.Names[k].ToLowerInvariant() + " first";
            return k == TagFields.Track ? v.PadLeft(2, '0') : v;
        }, RegexOptions.IgnoreCase);
        if (problem != null) return (null, problem);
        if (used == 0) return (null, "Without a word like %title% every file would get the same name");
        name = Safe(name);
        return name.Length == 0 ? (null, "Nothing is left that can be a file name") : (name + ext, null);
    }

    /// <summary>Only what Windows allows in a file name, so it also works on other devices.</summary>
    static string Safe(string s)
    {
        s = s.Replace('"', '\'').Replace(":", " -").Replace('/', '-').Replace('\\', '-').Replace('|', '-');
        s = string.Concat(s.Where(c => c >= 32 && c is not ('?' or '*' or '<' or '>')));
        s = Regex.Replace(s, @"\s{2,}", " ").Trim().TrimEnd('.', ' ').TrimStart('.');
        if (s.Length > 180) s = s[..180].TrimEnd('.', ' ');
        return Regex.IsMatch(s, @"^(con|prn|aux|nul|com\d|lpt\d)(\..*)?$", RegexOptions.IgnoreCase) ? "_" + s : s;
    }

    public static bool Taken(Track t, string name)
    {
        var to = Path.Combine(t.FolderPath, name);
        return File.Exists(to) && !string.Equals(to, t.Path, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Renames the file in its folder. Favourites, play counts, playlists and saved orders follow it. Never replaces another file.
    /// Throws when it can't be done. The caller saves the library data.</summary>
    public static void Rename(Track t, string name, Library lib, LibraryData data)
    {
        if (name == t.FileName) return;
        if (Taken(t, name)) throw new IOException("There is already a file called " + name);
        var dir = t.FolderPath; var old = t.FileName; var oldKey = t.Key;
        File.Move(t.Path, Path.Combine(dir, name));
        lib.Renamed(t, Path.Combine(dir, name));

        if (data.Favs.IndexOf(oldKey) is >= 0 and var i) data.Favs[i] = t.Key;
        if (data.Plays.Remove(oldKey, out var n)) data.Plays[t.Key] = n;
        // from here on the file has its new name: a side file that can't be written must not look like a failed rename
        try
        {
            var order = Path.Combine(dir, Library.OrderFile);
            if (File.Exists(order))
            {
                var lines = File.ReadAllLines(order); var stem = Path.GetFileNameWithoutExtension(old);
                var at = Array.FindIndex(lines, l => string.Equals(l.Trim(), old, StringComparison.OrdinalIgnoreCase));
                if (at < 0) at = Array.FindIndex(lines, l => string.Equals(Path.GetFileNameWithoutExtension(l.Trim()), stem, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) { lines[at] = name; File.WriteAllLines(order, lines); }
            }
            foreach (var f in lib.Top.Where(f => f.Links.Any(l => l.Track == t)))
            {
                var links = f.Links.Select(l => l.Track == t ? new PlaylistLink { Rel = PlaylistFile.RelOf(f.Path, t), Added = l.Added, Track = t } : l).ToList();
                f.Links.Clear(); f.Links.AddRange(links);
                PlaylistFile.Write(f.Path, links);
            }
        }
        catch (Exception e) { Log.Error("rename: playlists", e); }
    }
}
