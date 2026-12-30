using System.Text;
using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>What happened lately, for the debug file: pages opened, how long drawing took, errors. Kept in memory; errors also go to
/// errors.log next to the settings, so a crash is still there after a restart. No names of songs or folders, and no paths.</summary>
public static class Log
{
    static readonly LinkedList<string> notes = new();
    static readonly Dictionary<string, (int N, double Sum, double Max)> times = new();
    static readonly Dictionary<string, int> seen = new();
    static readonly DateTime started = DateTime.Now;
    static string? file;

    public static void Start(string dir) { lock (notes) file = Path.Combine(dir, "errors.log"); }
    public static TimeSpan Up => DateTime.Now - started;

    public static void Note(string what)
    {
        lock (notes) { notes.AddLast(DateTime.Now.ToString("HH:mm:ss.fff") + "  " + Clean(what)); while (notes.Count > 300) notes.RemoveFirst(); }
    }

    /// <summary>How long something took. All of them are counted, slow ones are also listed.</summary>
    public static void Time(string what, double ms)
    {
        lock (notes)
        {
            var t = times.GetValueOrDefault(what); times[what] = (t.N + 1, t.Sum + ms, Math.Max(t.Max, ms));
        }
        if (ms > 60) Note($"slow: {what} {ms:0} ms");
    }

    /// <summary>Time between two frames of an animation, so the debug file says how smooth it is on that computer.</summary>
    public static void Frame(string what, double ms)
    {
        lock (notes)
        {
            var t = times.GetValueOrDefault("frame of " + what); times["frame of " + what] = (t.N + 1, t.Sum + ms, Math.Max(t.Max, ms));
            if (ms > 25) { var l = times.GetValueOrDefault("late frame of " + what); times["late frame of " + what] = (l.N + 1, l.Sum + ms, Math.Max(l.Max, ms)); }
        }
    }

    public static void Error(string where, Exception e)
    {
        var text = Clean(where + ": " + e);
        lock (notes)
        {
            // the same thing over and over is written once and counted
            var n = seen[text] = seen.GetValueOrDefault(text) + 1;
            if (n > 1) return;
            Note("error in " + text);
            if (file == null) return;
            try
            {
                var f = new FileInfo(file);
                if (f.Exists && f.Length > 200_000) File.WriteAllText(file, File.ReadAllText(file)[^100_000..]);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text + "\n\n");
            }
            catch { }
        }
    }

    public static string Report()
    {
        var b = new StringBuilder();
        lock (notes)
        {
            b.AppendLine("== How long drawing took (times, average ms, longest ms)");
            foreach (var (k, v) in times.OrderByDescending(x => x.Value.Sum)) b.AppendLine($"{k}: {v.N}, {v.Sum / v.N:0.0}, {v.Max:0.0}");
            b.AppendLine().AppendLine("== Errors seen more than once");
            foreach (var (k, n) in seen.Where(x => x.Value > 1)) b.AppendLine(n + " times: " + k.Split('\n')[0]);
            b.AppendLine().AppendLine("== What happened, newest last");
            foreach (var n in notes) b.AppendLine(n);
            b.AppendLine().AppendLine("== Errors kept from this and earlier runs");
            try { if (file != null && File.Exists(file)) { var t = File.ReadAllText(file); b.AppendLine(Clean(t.Length > 40_000 ? t[^40_000..] : t)); } else b.AppendLine("none"); } catch { b.AppendLine("can't be read"); }
        }
        return Clean(b.ToString());
    }

    // ------------------------------------------------------------ taking private things out

    static readonly Regex source = new(@"(?:[A-Za-z]:|/)[^\r\n:*?""<>|]*[\\/]([\w.]+\.cs):line", RegexOptions.Compiled);
    static readonly Regex quoted = new(@"(['""“‘])[^'""“”‘’\r\n]*(?:[\\/]|\.[A-Za-z0-9]{2,4})[^'""“”‘’\r\n]*(['""”’])", RegexOptions.Compiled);
    static readonly Regex drive = new(@"(?:\\\\\?\\)?[A-Za-z]:[\\/][^\r\n""<>|]*", RegexOptions.Compiled);
    static readonly Regex share = new(@"\\\\[^\s\\]+\\[^\r\n""<>|]*", RegexOptions.Compiled);
    static readonly Regex mail = new(@"[\w.+-]+@[\w-]+\.[\w.]+", RegexOptions.Compiled);
    static readonly Regex web = new(@"\b(?:https?|file|ftp)://\S+", RegexOptions.Compiled);

    /// <summary>Paths, addresses, and this computer's and user's names are replaced. File and line of Vinyl's own source stay.</summary>
    public static string Clean(string s)
    {
        s = source.Replace(s, "$1:line");
        s = web.Replace(s, "<address>");
        s = quoted.Replace(s, m => m.Value.Contains(".cs:line") ? m.Value : "'<file>'");
        s = drive.Replace(s, "<path>"); s = share.Replace(s, "<path>"); s = mail.Replace(s, "<mail>");
        foreach (var name in new[] { Environment.UserName, Environment.MachineName, Environment.UserDomainName })
            if (name.Length > 2) s = Regex.Replace(s, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", "<name>", RegexOptions.IgnoreCase);
        return s;
    }
}
