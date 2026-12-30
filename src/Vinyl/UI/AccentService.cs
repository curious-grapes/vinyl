using Avalonia;

namespace Vinyl.UI;

/// <summary>Applies the accent colour from settings: one of the built-in colours or the system's accent (followed live).</summary>
public static class AccentService
{
    /// <summary>Built-in choices; the default is "cover": taken from the playing song's cover.</summary>
    public static readonly (string Name, string Hex)[] Swatches =
    {
        ("Amber", C.DefaultAccent), ("Coral", "#EE7A74"), ("Rose", "#E48BAF"), ("Violet", "#AE9BEA"),
        ("Blue", "#7FB0EA"), ("Teal", "#58BFB2"), ("Green", "#86CC9C"), ("White", "#E4E4E8"),
    };

    static bool hooked;

    public static void Start(AppState s)
    {
        Apply(s);
        if (hooked) return;
        var ps = Application.Current?.PlatformSettings;
        if (ps == null) return;
        hooked = true;
        ps.ColorValuesChanged += (_, _) => { if (s.S.Accent == "system") Apply(s); };
    }

    /// <summary>The system's accent colour as #RRGGBB, or null when the platform doesn't say.</summary>
    public static string? SystemAccent()
    {
        try
        {
            var v = Application.Current?.PlatformSettings?.GetColorValues();
            if (v == null) return null;
            var c = v.AccentColor1;
            if (c.A == 0) return null;
            return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        catch { return null; }
    }

    /// <summary>The colour the setting stands for now.</summary>
    public static string Resolve(string setting)
    {
        if (setting == "system") return SystemAccent() ?? C.DefaultAccent;
        try { Avalonia.Media.Color.Parse(setting); return setting; } catch { return C.DefaultAccent; }
    }

    /// <summary>With "from the cover" on, the accent follows the playing song.</summary>
    public static void UseCover(AppState s, Palette? pal)
    {
        var bg = pal != null && s.S.Ambient ? pal.Base : Avalonia.Media.Color.Parse(C.Bg);
        C.PopDark = $"#{Math.Min(255, bg.R + 14):X2}{Math.Min(255, bg.G + 14):X2}{Math.Min(255, bg.B + 15):X2}";
        var lt = pal != null && s.S.Ambient ? pal.BaseLight : Avalonia.Media.Colors.White;
        C.PopLight = $"#{(lt.R + 255 * 2) / 3:X2}{(lt.G + 255 * 2) / 3:X2}{(lt.B + 255 * 2) / 3:X2}";
        if (s.S.Accent != "cover") return;
        var hex = pal?.Accent ?? "#E6E6EA";
        if (!string.Equals(hex, C.AccentRaw, StringComparison.OrdinalIgnoreCase)) C.SetAccent(hex);
    }

    public static void Apply(AppState s)
    {
        if (s.S.Accent == "cover") { s.Touch(); return; }
        var hex = Resolve(s.S.Accent);
        if (string.Equals(hex, C.AccentRaw, StringComparison.OrdinalIgnoreCase)) return;
        C.SetAccent(hex);
        s.Touch();
    }

    /// <summary>Saves a new choice ("#RRGGBB" or "system") and applies it.</summary>
    public static void Set(AppState s, string setting)
    {
        s.S.Accent = setting; s.S.Save();
        Apply(s);
        s.Touch();
    }
}
