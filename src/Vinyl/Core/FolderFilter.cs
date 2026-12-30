namespace Vinyl.Core;

/// <summary>Which folders Vinyl reads. Everything counts unless it is listed as skipped, so new folders show up by themselves.
/// "C:\Music\X" skips X with all below it; "C:\Music\X\*" skips only the files lying directly in X.</summary>
public sealed class FolderFilter
{
    readonly HashSet<string> skip;
    public FolderFilter(IEnumerable<string>? skipped = null) => skip = new(skipped ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
    public List<string> Skipped => skip.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();

    static string Norm(string d) { var t = d.TrimEnd('\\', '/'); return t.EndsWith(':') ? t + "\\" : t; }
    static string Own(string d) => Path.Combine(d, "*");
    static bool Under(string x, string dir) => x.StartsWith(dir.EndsWith('\\') ? dir : dir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public bool Skips(string dir) => skip.Contains(Norm(dir));
    public bool SkipsOwnFiles(string dir) => skip.Contains(Own(Norm(dir)));

    /// <summary>true = read with everything below, false = not read, null = partly.</summary>
    public bool? State(string dir)
    {
        for (var d = Norm(dir); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d)) if (skip.Contains(d)) return false;
        dir = Norm(dir);
        return skip.Any(x => Under(x, dir)) ? null : true;
    }

    /// <summary>Ticks or unticks a folder with everything below it. subs lists the folders inside a folder.</summary>
    public void Set(string dir, bool on, Func<string, IEnumerable<string>> subs)
    {
        dir = Norm(dir);
        skip.RemoveWhere(x => Under(x, dir));
        if (!on) { skip.Add(dir); return; }
        if (skip.Remove(dir)) return;
        // inside a skipped folder: skip its other parts one by one instead
        var above = new List<string>();
        for (var d = Path.GetDirectoryName(dir); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
        {
            above.Add(d);
            if (!skip.Remove(d)) continue;
            var keep = dir;
            foreach (var a in above)
            {
                foreach (var k in subs(a)) if (!string.Equals(Norm(k), keep, StringComparison.OrdinalIgnoreCase)) skip.Add(Norm(k));
                skip.Add(Own(a)); keep = a;
            }
            return;
        }
    }
}
