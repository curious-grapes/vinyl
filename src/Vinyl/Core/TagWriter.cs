using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>The fields the tag editor shows, in table order.</summary>
public static class TagFields
{
    public const int Title = 0, Artist = 1, Album = 2, Year = 3, Track = 4, Count = 5;
    public static readonly string[] Names = { "Title", "Artist", "Album", "Year", "Track" };
    public static bool IsNumber(int k) => k == Year || k == Track;
}

/// <summary>Reads and writes the editor's five fields with TagLibSharp.</summary>
public static class TagWriter
{
    /// <summary>What the file holds now: Title, Artist, Album, Year, Track ("" when missing).</summary>
    public static string[] ReadNow(string path)
    {
        var i = TagInfo.Read(path);
        if (i == null) return new string[TagFields.Count].Select(_ => "").ToArray();
        return new[] { i.Title ?? "", i.Artist ?? "", i.Album ?? "", i.Year > 0 ? i.Year.ToString() : "", i.TrackNo > 0 ? i.TrackNo.ToString() : "" };
    }

    /// <summary>Writes the given fields (index → value) and saves the file. Throws when the file can't be written.</summary>
    public static void Write(string path, IReadOnlyDictionary<int, string> values)
    {
        if (values.Count == 0) return;
        using var f = TagLib.File.Create(path);
        // make sure the format's main tag exists, so the combined tag has somewhere to write to
        var main = MainTag(path);
        if (main != TagLib.TagTypes.None) { try { f.GetTag(main, true); } catch { } }
        var tag = f.Tag;
        foreach (var (k, raw) in values)
        {
            var v = raw.Trim();
            switch (k)
            {
                case TagFields.Title: tag.Title = v; break;
                case TagFields.Artist: tag.Performers = v.Length > 0 ? new[] { v } : Array.Empty<string>(); break;
                case TagFields.Album: tag.Album = v; break;
                case TagFields.Year: tag.Year = ParseNumber(v); break;
                case TagFields.Track: tag.Track = ParseNumber(v); break;
            }
        }
        f.Save();
    }

    /// <summary>Puts a front cover into a file that has no picture yet. False when it has one. Throws when the file can't be written.</summary>
    public static bool AddCover(string path, byte[] image)
    {
        var mime = CoverFinder.Mime(image) ?? throw new InvalidDataException("not a JPEG or PNG picture");
        using var f = TagLib.File.Create(path);
        if (f.Tag.Pictures is { Length: > 0 }) return false;
        var main = MainTag(path);
        if (main != TagLib.TagTypes.None) { try { f.GetTag(main, true); } catch { } }
        f.Tag.Pictures = new TagLib.IPicture[] { new TagLib.Picture(new TagLib.ByteVector(image)) { Type = TagLib.PictureType.FrontCover, MimeType = mime, Description = "" } };
        f.Save();
        return true;
    }

    static uint ParseNumber(string v)
    {
        var m = Regex.Match(v, @"^\d+");
        return m.Success && uint.TryParse(m.Value, out var n) ? n : 0;
    }

    static TagLib.TagTypes MainTag(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp3" or ".wav" or ".aiff" or ".aif" => TagLib.TagTypes.Id3v2,
        ".flac" or ".ogg" or ".oga" or ".opus" => TagLib.TagTypes.Xiph,
        ".m4a" or ".aac" or ".mp4" => TagLib.TagTypes.Apple,
        ".wma" => TagLib.TagTypes.Asf,
        ".ape" or ".wv" => TagLib.TagTypes.Ape,
        ".mka" => TagLib.TagTypes.Matroska,
        _ => TagLib.TagTypes.None,
    };
}

/// <summary>What the tag editor suggests for one file, from local clues only.</summary>
public sealed class TagGuess
{
    public string[] Now = new string[TagFields.Count];
    public string[] Sug = new string[TagFields.Count];
    /// <summary>"Tagged", "From file name" or "No info".</summary>
    public string Status = "No info";
    public string Source = "";
    public int Confidence;
    /// <summary>A tagged copy of the same song elsewhere in the library, if one was found.</summary>
    public Track? Match;

    public bool Has(int k) => Sug[k].Length > 0 && !string.Equals(Sug[k], Now[k], StringComparison.Ordinal);
    public bool Any => Enumerable.Range(0, TagFields.Count).Any(Has);
}

/// <summary>Builds suggestions from the file name (Library.ParseName), the folder names, tagged files in the same folder
/// and tagged copies of the same song elsewhere in the library. No network, no fingerprinting.</summary>
public static class TagGuesser
{
    static readonly Regex YearPrefix = new(@"^((?:19|20)\d\d)\s*[-–—._ ]+\s*(.+)$");
    static readonly Regex YearSuffix = new(@"^(.+?)\s*[\(\[]((?:19|20)\d\d)[\)\]]$");

    /// <summary>"1997 — Roseland NYC" → (1997, "Roseland NYC"); "Dummy (1994)" → (1994, "Dummy").</summary>
    public static (int year, string name) SplitYear(string folder)
    {
        var m = YearPrefix.Match(folder.Trim());
        if (m.Success) return (int.Parse(m.Groups[1].Value), m.Groups[2].Value.Trim());
        m = YearSuffix.Match(folder.Trim());
        if (m.Success) return (int.Parse(m.Groups[2].Value), m.Groups[1].Value.Trim());
        return (0, folder.Trim());
    }

    static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");

    public static TagGuess Guess(Track t, string[] now, Library lib)
    {
        var g = new TagGuess { Now = now.Select(x => x ?? "").ToArray() };
        var sug = new string[TagFields.Count].Select(_ => "").ToArray();
        var why = new List<string>();
        int conf = 0;
        bool tagged = now[TagFields.Title].Length > 0 && now[TagFields.Artist].Length > 0;

        // 1. artist and title: the tags if complete, else the file name (or a title tag that is really a file name)
        string title = now[TagFields.Title], artist = now[TagFields.Artist];
        int no = 0;
        if (!tagged)
        {
            var (pa, pt, pn) = Library.ParseName(t.FileName);
            if (pa == null && now[TagFields.Title].Length > 0)
            {
                var (ta, tt, _) = Library.ParseName(now[TagFields.Title] + ".x");
                if (ta != null) { pa = ta; pt = tt; }
            }
            no = pn;
            if (pt != null && title.Length == 0 || pa != null) title = pt ?? title;
            if (artist.Length == 0 && pa != null) artist = pa;
            title = NameRules.Clean(title);
            if (pt != null || pa != null) { why.Add("File name"); conf = pa != null && pt != null ? 70 : 55; }
        }

        // 2. the folder: an album folder of an artist folder gives artist, album and year
        var folder = t.Folder;
        var top = folder?.Top;
        string album = "", year = "";
        if (folder != null && top != null && top.Type == FolderType.Artist && folder != top)
        {
            var (y, name) = SplitYear(folder.Parent == top ? folder.Name : (folder.Parent?.Name ?? folder.Name));
            if (artist.Length == 0) artist = top.Name;
            album = name; if (y > 0) year = y.ToString();
            why.Add("folder names");
            conf = Math.Max(conf, 75);
        }

        // 3. tagged files in the same folder agree on album, artist and year
        if (folder != null)
        {
            var sibs = folder.Files.Where(x => x != t && x.TagStatus == "Tagged").ToList();
            if (sibs.Count > 0 && top?.Type != FolderType.Playlist)
            {
                string Most(Func<Track, string> f) => sibs.Select(f).Where(v => v.Length > 0).GroupBy(v => v).OrderByDescending(x => x.Count()).Select(x => x.Key).FirstOrDefault() ?? "";
                var sa = Most(x => x.AlbumName); var sy = Most(x => x.Year > 0 ? x.Year.ToString() : ""); var sr = Most(x => x.Artist);
                if (sa.Length > 0) album = sa;
                if (sy.Length > 0) year = sy;
                if (artist.Length == 0 && sr.Length > 0) artist = sr;
                if (sa.Length > 0 || sy.Length > 0) { why.Add("other tagged files in this folder"); conf = Math.Max(conf, 85); }
            }
        }

        // 4. the same song, tagged, elsewhere in the library
        if (title.Length > 0 && artist.Length > 0)
        {
            var nt = Norm(title); var na = Norm(artist);
            // prefer a copy on a studio album of an artist folder (with a year) over live sets and loose files
            var m = lib.Tracks.Where(x => x.Path != t.Path && x.TagStatus == "Tagged" && x.AlbumName.Length > 0 && Norm(x.Title) == nt && Norm(x.Artist) == na)
                .OrderByDescending(x => x.Album != null).ThenByDescending(x => x.Year > 0).FirstOrDefault();
            if (m != null)
            {
                g.Match = m;
                if (album.Length == 0) album = m.AlbumName;
                if (year.Length == 0 && m.Year > 0) year = m.Year.ToString();
                if (no == 0 && m.TrackNo > 0 && string.Equals(album, m.AlbumName, StringComparison.OrdinalIgnoreCase)) no = m.TrackNo;
                why.Add("album details from " + m.Artist + " / " + m.AlbumName + " in your library");
                conf = Math.Max(conf, tagged ? 95 : 94);
            }
        }

        sug[TagFields.Title] = title; sug[TagFields.Artist] = artist; sug[TagFields.Album] = album; sug[TagFields.Year] = year;
        sug[TagFields.Track] = no > 0 ? no.ToString() : "";
        // never suggest emptying a field, and keep what a fully tagged file already has
        for (int k = 0; k < TagFields.Count; k++)
            if (sug[k].Length == 0 || (tagged && now[k].Length > 0)) sug[k] = now[k];
        // a finished title may still carry "(Official Video)"
        if (tagged && NameRules.Clean(now[TagFields.Title]) is var clean && clean != now[TagFields.Title]) { sug[TagFields.Title] = clean; why.Add("clean-up rules"); conf = Math.Max(conf, 90); }
        g.Sug = sug;

        g.Status = tagged ? "Tagged" : sug[TagFields.Title].Length > 0 && sug[TagFields.Artist].Length > 0 ? "From file name" : "No info";
        if (tagged && !g.Any) { g.Source = "Tags already complete"; g.Confidence = 100; }
        else if (g.Status == "No info" && !g.Any) { g.Source = "No useful file name, folder or tags to go on"; g.Confidence = 0; }
        else
        {
            if (tagged) why.Insert(0, "Tagged");
            if (why.Count == 1 && why[0] == "File name") why[0] = "File name only (no match in your library)";
            var src = string.Join(" · ", why);
            g.Source = src.Length > 0 ? char.ToUpperInvariant(src[0]) + src[1..] : "";
            g.Confidence = conf;
        }
        return g;
    }
}
