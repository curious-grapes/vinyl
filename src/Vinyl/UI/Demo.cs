using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>A starting state for screenshots: Weird Fishes playing from In Rainbows at 2:14.</summary>
public static class Demo
{
    public static void Apply(AppState s)
    {
        var lib = s.Lib;
        Album? A(string n) => lib.Albums.FirstOrDefault(a => a.Name == n);
        Track? T(string album, int i) => A(album) is { } al && i < al.Tracks.Count ? al.Tracks[i] : null;
        var ir = A("In Rainbows");
        var cur = T("In Rainbows", 3);
        if (ir == null || cur == null) return;
        var p = s.P;
        p.Data.Favs.Clear();
        foreach (var t in new[] { T("In Rainbows", 3), T("Mezzanine", 2), T("Discovery", 2), T("Dummy", 10), T("Moon Safari", 0), T("Music Has the Right to Children", 9) })
            if (t != null) p.Data.Favs.Add(t.Key);
        var mix = lib.Top.FirstOrDefault(f => f.Name == "YT Chill Mix");
        if (mix != null && mix.Files.Count > 5) p.Data.Favs.Add(mix.Files[5].Key);
        foreach (var t in new[] { T("Mezzanine", 2), T("Discovery", 8) }) if (t != null) p.UserQ.Add(t);
        var now = DateTime.Today.AddHours(14).AddMinutes(31);
        var hist = new (Track?, DateTime)[]
        {
            (T("In Rainbows", 2), now), (T("In Rainbows", 1), now.AddMinutes(-4)), (T("In Rainbows", 0), now.AddMinutes(-8)),
            (mix?.Files.ElementAtOrDefault(1), now.AddMinutes(-15)), (T("Mezzanine", 0), now.AddMinutes(-21)), (T("Discovery", 2), now.AddDays(-1)),
        };
        foreach (var (t, at) in hist) if (t != null) p.Hist.Add((t, at));
        p.Force(cur, new PlayContext { Name = ir.Name, Refs = ir.Tracks.ToList(), Scope = "album" }, 134, true);
        s.View = "folders";
        s.Sel = lib.Top.FirstOrDefault(f => f.Name == "Radiohead");
        s.Album = ir; s.Level = 2;
        s.Open.Add(s.Sel?.Path ?? "");
        s.Cf = Math.Max(0, lib.Albums.IndexOf(ir));
        s.OpenAlbum = ir;
    }
}
