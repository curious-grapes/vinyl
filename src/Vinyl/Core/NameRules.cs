using System.Text.RegularExpressions;

namespace Vinyl.Core;

/// <summary>The clean-up rules: pieces of text like "(Official Video)" that don't belong in a title. Used when a title is taken
/// from a file name and for the tag editor's suggestions.
/// A rule in brackets fits round and square ones; one without fits only as whole words. Small and capital letters are the same.</summary>
public static class NameRules
{
    public static readonly string[] Default =
    {
        "(Official Video)", "(Official Music Video)", "(Official Audio)", "(Official Lyric Video)", "(Official Visualizer)",
        "(Audio)", "(Video)", "(Lyrics)", "(Visualizer)", "[HD]", "[HQ]", "[4K]",
    };

    static volatile Regex? all = Make(Default);

    /// <summary>Scans run on other threads, so the rules are swapped as a whole.</summary>
    public static void Set(IEnumerable<string> rules) => all = Make(rules);

    static Regex? Make(IEnumerable<string> rules)
    {
        var parts = rules.Select(One).Where(x => x.Length > 0).ToList();
        return parts.Count == 0 ? null : new Regex(string.Join("|", parts), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    static string One(string rule)
    {
        rule = rule.Trim();
        var bracket = rule.Length > 2 && rule[0] is '(' or '[' && rule[^1] is ')' or ']';
        var words = (bracket ? rule[1..^1] : rule).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "";
        var core = string.Join(@"\s*", words.Select(w => w.ToLowerInvariant() is "lyric" or "lyrics" ? "lyrics?" : Regex.Escape(w)));
        return bracket ? @"\s*[\(\[]\s*" + core + @"\s*[\)\]]" : @"\s*(?<![\p{L}\p{N}])" + core + @"(?![\p{L}\p{N}])";
    }

    /// <summary>The text without what the rules name. Never empties it.</summary>
    public static string Clean(string s)
    {
        if (all is not { } r || !r.IsMatch(s)) return s;
        var c = Regex.Replace(r.Replace(s, ""), @"\s{2,}", " ").Trim(' ', '-', '–', '—', '_');
        return c.Length > 0 ? c : s;
    }
}
