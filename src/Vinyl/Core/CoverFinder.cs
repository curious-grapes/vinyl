using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>Songs that show no cover, and one picture looked up for all of them.</summary>
public sealed class CoverWant
{
    public required string Artist { get; init; }
    /// <summary>The album; for a song without one, its title.</summary>
    public required string Name { get; init; }
    public bool IsSong { get; init; }
    public List<Track> Files { get; } = new();
    /// <summary>"wait", "found", "none", "failed" (couldn't ask) or "done" (written).</summary>
    public string State { get; set; } = "wait";
    public byte[]? Image { get; set; }
    public string Source { get; set; } = "";
    /// <summary>What the finder says it is: "Artist, Album".</summary>
    public string FoundAs { get; set; } = "";
    public bool On { get; set; } = true;
}

/// <summary>Looks for missing album covers at Deezer, then at iTunes. Sends the artist and the album (or song) name and nothing else.</summary>
public static class CoverFinder
{
    static readonly HttpClient http = MakeClient();
    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 8 << 20 };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Vinyl/1");
        return c;
    }
    /// <summary>Fetches an address (replaced in tests).</summary>
    public static Func<string, CancellationToken, Task<byte[]>> Fetch = (url, ct) => http.GetByteArrayAsync(url, ct);
    /// <summary>Pause between two questions to Deezer and to iTunes: they allow 50 in 5 seconds and about 20 a minute.</summary>
    public static int DeezerMs = 130, ItunesMs = 3100;

    // ------------------------------------------------------------ what is missing

    public static List<CoverWant> Missing(Library lib)
    {
        var map = new Dictionary<string, CoverWant>(); var list = new List<CoverWant>();
        void Add(string artist, string name, bool song, IEnumerable<Track> files)
        {
            if (Norm(artist).Length == 0 || Norm(name).Length == 0 || artist == "Unknown artist") return;
            var key = (song ? "s|" : "a|") + Norm(artist) + "|" + Norm(name);
            if (!map.TryGetValue(key, out var w)) list.Add(w = map[key] = new CoverWant { Artist = artist, Name = name, IsSong = song });
            foreach (var f in files) if (!w.Files.Contains(f)) w.Files.Add(f);
        }
        foreach (var al in lib.Albums) if (!al.Loose && al.CoverFile == null && !al.Tracks.Any(t => t.HasEmbeddedArt)) Add(al.Artist, al.Name, false, al.Tracks);
        foreach (var t in lib.Tracks)
            if (!t.HasEmbeddedArt && (t.Album == null || t.Album.Loose) && t.TagStatus != "No info") Add(t.Artist, t.AlbumName.Length > 0 ? t.AlbumName : t.Title, t.AlbumName.Length == 0, new[] { t });
        return list;
    }

    // ------------------------------------------------------------ looking

    static readonly Regex aside = new(@"[\(\[][^\)\]]*[\)\]]", RegexOptions.Compiled);
    static readonly Regex feat = new(@"\s+(feat\.?|ft\.?|featuring)\s.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>For comparing: no brackets, accents, punctuation or case.</summary>
    public static string Norm(string s)
    {
        var cut = feat.Replace(aside.Replace(s, " "), ""); if (cut.Trim().Length == 0) cut = s;
        var b = new StringBuilder();
        foreach (var ch in cut.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(ch)) b.Append(char.ToLowerInvariant(ch));
        return b.ToString();
    }
    static bool Same(string a, string b, int min) => a.Length > 0 && b.Length > 0 && (a == b || Math.Min(a.Length, b.Length) >= min && (a.Contains(b) || b.Contains(a)));
    /// <summary>Is this the right one? A wrong cover is worse than none, so names have to agree.</summary>
    public static bool Fits(CoverWant w, string artist, string name)
    {
        string a = Norm(w.Artist), b = Norm(artist), x = Norm(w.Name), y = Norm(name);
        return Same(a, b, 4) && (x == y || Math.Min(x.Length, y.Length) >= 5 && (x.StartsWith(y) || y.StartsWith(x)));
    }

    static readonly SemaphoreSlim deezer = new(1), itunes = new(1);
    static async Task<JsonElement> Ask(SemaphoreSlim gate, int pause, string url, CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try { var b = await Fetch(url, ct); using var d = JsonDocument.Parse(b); return d.RootElement.Clone(); }
        finally { _ = Task.Delay(pause).ContinueWith(_ => gate.Release()); }
    }
    static string Str(JsonElement e, params string[] path)
    {
        foreach (var p in path) if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return "";
        return e.ValueKind == JsonValueKind.String ? e.GetString() ?? "" : "";
    }
    static IEnumerable<JsonElement> List(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var a) && a.ValueKind == JsonValueKind.Array ? a.EnumerateArray() : Enumerable.Empty<JsonElement>();

    /// <summary>Fills in Image, Source and State. Throws when neither service can be reached.</summary>
    public static async Task Find(CoverWant w, CancellationToken ct)
    {
        Exception? broken = null; var asked = false;
        var term = Uri.EscapeDataString(aside.Replace(w.Artist, " ").Trim() + " " + (aside.Replace(w.Name, " ").Trim() is { Length: > 0 } n ? n : w.Name));
        foreach (var source in new[] { "Deezer", "iTunes" })
        {
            try
            {
                string pic = "", artist = "", album = "";
                if (source == "Deezer")
                {
                    var url = "https://api.deezer.com/search/" + (w.IsSong ? "track" : "album") + "?limit=10&q=" + term;
                    var r = await Ask(deezer, DeezerMs, url, ct);
                    if (r.TryGetProperty("error", out _)) { await Task.Delay(DeezerMs * 38, ct); r = await Ask(deezer, DeezerMs, url, ct); } // too many questions: wait 5 seconds
                    foreach (var e in List(r, "data"))
                    {
                        if (!Fits(w, Str(e, "artist", "name"), Str(e, "title"))) continue;
                        pic = w.IsSong ? Str(e, "album", "cover_xl") : Str(e, "cover_xl");
                        if (pic.Contains("/cover//")) { pic = ""; continue; } // their grey placeholder
                        pic = pic.Replace("/1000x1000-", "/600x600-"); artist = Str(e, "artist", "name"); album = w.IsSong ? Str(e, "album", "title") : Str(e, "title");
                        if (pic.Length > 0) break;
                    }
                }
                else
                {
                    var r = await Ask(itunes, ItunesMs, "https://itunes.apple.com/search?limit=10&entity=" + (w.IsSong ? "song" : "album") + "&term=" + term, ct);
                    foreach (var e in List(r, "results"))
                    {
                        if (!Fits(w, Str(e, "artistName"), Str(e, w.IsSong ? "trackName" : "collectionName"))) continue;
                        pic = Str(e, "artworkUrl100").Replace("/100x100bb.", "/600x600bb."); artist = Str(e, "artistName"); album = Str(e, "collectionName");
                        if (pic.Length > 0) break;
                    }
                }
                asked = true;
                if (pic.Length == 0 || !Trusted(pic)) continue;
                var img = await Fetch(pic, ct);
                if (Mime(img) == null) continue;
                w.Image = img; w.Source = source; w.FoundAs = artist + ", " + album; w.State = "found";
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException) { broken = e; }
        }
        if (!asked && broken != null) { w.State = "failed"; throw broken; }
        w.State = "none";
    }

    /// <summary>Pictures only come from the two services' own servers.</summary>
    static bool Trusted(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && (u.Host.EndsWith(".dzcdn.net") || u.Host.EndsWith(".deezer.com") || u.Host.EndsWith(".mzstatic.com"));

    /// <summary>What kind of picture it is, by its first bytes; null when it is none.</summary>
    public static string? Mime(byte[] b) => b.Length < 100 ? null : b[0] == 0xFF && b[1] == 0xD8 ? "image/jpeg" : b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G' ? "image/png" : null;
}
