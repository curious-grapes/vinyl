using System.Diagnostics;
using System.Text.Json;

namespace Vinyl.Core;

/// <summary>One piece of software Vinyl is made with. Id is the start of its package names.</summary>
public sealed record Package(string Id, string Name, string What, string Licence, string Site);

/// <summary>What Settings, About lists under "Made with". A new package in Vinyl.csproj needs a line here (a test checks it); the versions are read from the program's own files, so they are never out of date.</summary>
public static class Packages
{
    public static readonly Package[] All =
    {
        new("VideoLAN.LibVLC.Windows", "LibVLC", "Plays the sound, from the makers of VLC", "LGPL 2.1 or later", "https://www.videolan.org/vlc/libvlc.html"),
        new("LibVLCSharp", "LibVLCSharp", "Connects Vinyl to LibVLC", "LGPL 2.1 or later", "https://code.videolan.org/videolan/LibVLCSharp"),
        new("Avalonia", "Avalonia", "Windows, buttons and lists", "MIT", "https://avaloniaui.net"),
        new("SkiaSharp", "SkiaSharp", "Draws everything on the screen", "MIT", "https://github.com/mono/SkiaSharp"),
        new("HarfBuzzSharp", "HarfBuzzSharp", "Places the letters of a text", "MIT", "https://github.com/mono/SkiaSharp"),
        new("Avalonia.Angle.Windows.Natives", "ANGLE", "Lets the graphics card draw on Windows", "BSD", "https://chromium.googlesource.com/angle/angle"),
        new("TagLibSharp", "TagLibSharp", "Reads and writes tags and covers", "LGPL 2.1", "https://github.com/mono/taglib-sharp"),
        new("Avalonia.Fonts.Inter", "Inter", "The font where Segoe UI is missing", "SIL Open Font License 1.1", "https://rsms.me/inter/"),
        new("MicroCom.Runtime", "MicroCom", "Used by Avalonia to talk to Windows", "MIT", "https://github.com/kekekeks/MicroCom"),
        new("Tmds.DBus.Protocol", "Tmds.DBus", "Talks to the desktop on Linux", "MIT", "https://github.com/tmds/Tmds.DBus"),
        new(".NET", ".NET", "Runs the program", "MIT", "https://dotnet.microsoft.com"),
    };

    /// <summary>LibVLC couldn't start, so songs play without sound; Settings, About says so.</summary>
    public static bool NoSound;

    static Dictionary<string, string>? versions;

    /// <summary>The version in use, or "" when it can't be found.</summary>
    public static string VersionOf(Package p) => p.Id == ".NET" ? Environment.Version.ToString() : (versions ??= Read()).GetValueOrDefault(p.Id, "");

    // the build writes every package with its version into Vinyl.deps.json, next to the program
    static Dictionary<string, string> Read()
    {
        var found = new Dictionary<string, string>();
        try
        {
            foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory, "Vinyl*.deps.json"))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                foreach (var lib in doc.RootElement.GetProperty("libraries").EnumerateObject())
                    if (lib.Name.Split('/') is [var id, var version]) found[id] = version;
            }
        }
        catch (Exception e) { Log.Error("packages", e); }
        return found;
    }

    public static void OpenSite(Package p)
    {
        try { Process.Start(new ProcessStartInfo(p.Site) { UseShellExecute = true }); } catch (Exception e) { Log.Error("site", e); }
    }
}
