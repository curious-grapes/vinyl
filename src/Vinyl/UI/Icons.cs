using Avalonia.Media;

namespace Vinyl.UI;

/// <summary>The icons as SVG path data (24×24 viewBox, stroked).</summary>
public static class Icons
{
    public static readonly Dictionary<string, string> Map = new()
    {
        ["folder"] = "M3 6.5A1.5 1.5 0 0 1 4.5 5H9l2 2h8.5A1.5 1.5 0 0 1 21 8.5v9a1.5 1.5 0 0 1-1.5 1.5h-15A1.5 1.5 0 0 1 3 17.5z",
        ["albums"] = "M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z",
        ["flow"] = "M9 5h6v14H9zM3 7l4 1v8l-4 1zM21 7l-4 1v8l4 1z",
        ["songs"] = "M9 18V5l11-2v13M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM20 16a3 3 0 1 1-6 0 3 3 0 0 1 6 0z",
        ["viz"] = "M4 20v-8M8 20V6M12 20v-9M16 20V4M20 20v-6",
        ["eq"] = "M4 21v-7M4 10V3M12 21v-9M12 8V3M20 21v-5M20 12V3M1 14h6M9 8h6M17 16h6",
        ["tag"] = "M3 12V4h8l10 10-8 8zM7.5 8h.01",
        ["mix"] = "M4 6h11M4 11h11M4 16h7M20 17V6M20 17a2.5 2.5 0 1 1-5 0 2.5 2.5 0 0 1 5 0z",
        ["file"] = "M14 3H6v18h12V7zM14 3v4h4",
        ["play"] = "M7 4v16l13-8z",
        ["shuffle"] = "M3 7h3c4 0 6 10 10 10h5M3 17h3c1.5 0 2.7-1.4 3.8-3M14 7h7m-3-3 3 3-3 3m0 4 3 3-3 3",
        ["next"] = "M4 6h12M4 12h12M4 18h7M17 15l4 3-4 3z",
        ["add"] = "M3 6h12M3 12h12M3 18h7M18 13v8M14 17h8",
        ["open"] = "M3 6.5A1.5 1.5 0 0 1 4.5 5H9l2 2h8.5A1.5 1.5 0 0 1 21 8.5V10M3 17l3-7h17l-3 9H4z",
        ["rescan"] = "M20 11a8 8 0 1 0-2.3 5.7M20 4v7h-7",
        ["update"] = "M22 12a10 10 0 1 1-20 0 10 10 0 0 1 20 0zM12 7.5v9M8 12.5l4 4 4-4",
        ["updating"] = "M12 7.5v9M8 12.5l4 4 4-4",
        ["check"] = "M5 12l5 5L20 7",
        ["tick"] = "M4 12.5l5 5L20 6.5",
        ["bt"] = "M7 7l10 10-5 5V2l5 5L7 17",
        ["gear"] = "M10.34 4.79L10.61 2.10L13.39 2.10L13.66 4.79A7.4 7.4 0 0 1 15.92 5.72L15.92 5.72L18.02 4.01L19.99 5.98L18.28 8.08A7.4 7.4 0 0 1 19.21 10.34L19.21 10.34L21.90 10.61L21.90 13.39L19.21 13.66A7.4 7.4 0 0 1 18.28 15.92L18.28 15.92L19.99 18.02L18.02 19.99L15.92 18.28A7.4 7.4 0 0 1 13.66 19.21L13.66 19.21L13.39 21.90L10.61 21.90L10.34 19.21A7.4 7.4 0 0 1 8.08 18.28L8.08 18.28L5.98 19.99L4.01 18.02L5.72 15.92A7.4 7.4 0 0 1 4.79 13.66L4.79 13.66L2.10 13.39L2.10 10.61L4.79 10.34A7.4 7.4 0 0 1 5.72 8.08L5.72 8.08L4.01 5.98L5.98 4.01L8.08 5.72A7.4 7.4 0 0 1 10.34 4.79ZM15 12a3 3 0 1 1-6 0 3 3 0 0 1 6 0Z",
        ["song"] = "M10 17.5a2.5 2.5 0 1 1-5 0 2.5 2.5 0 0 1 5 0zM10 17.5V4l8 3",
        ["disc"] = "M21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0zM14.5 12a2.5 2.5 0 1 1-5 0 2.5 2.5 0 0 1 5 0z",
        ["person"] = "M16 8a4 4 0 1 1-8 0 4 4 0 0 1 8 0zM4.5 20.5c.8-3.8 3.9-6 7.5-6s6.7 2.2 7.5 6",
        ["library"] = "M4.5 4v16M9 4v16M13.5 4.6l5 15.4",
        ["image"] = "M4 4h16v16H4zM4 16l5-5 4 4 2-2 5 5M15.5 8.5h.01",
        ["noimage"] = "M4 4h16v16H4zM4 4l16 16",
        ["heart"] = "M12 20s-7.5-4.6-7.5-10.2A4.3 4.3 0 0 1 12 7.2a4.3 4.3 0 0 1 7.5 2.6C19.5 15.4 12 20 12 20z",
        // from the template
        ["brand"] = "M9 18V5l11-2v13M3 18a3 3 0 1 0 6 0a3 3 0 1 0-6 0zM14 16a3 3 0 1 0 6 0a3 3 0 1 0-6 0z",
        ["search"] = "M4 11a7 7 0 1 0 14 0a7 7 0 1 0-14 0zM20 20l-4-4",
        ["close"] = "M6 6l12 12M18 6 6 18",
        ["back"] = "M15 6l-6 6 6 6",
        ["chev"] = "M9 6l6 6-6 6",
        ["arrowdown"] = "M12 5v14M6.5 13.5l5.5 5.5 5.5-5.5",
        ["chevdown"] = "M6 9l6 6 6-6",
        ["prev"] = "M6 5v14M19 5 9 12l10 7z",
        ["nexttrack"] = "M18 5v14M5 5l10 7-10 7z",
        ["prevmini"] = "M6 5h2.5v14H6zM20 5 9.5 12 20 19z",
        ["nextmini"] = "M15.5 5H18v14h-2.5zM4 5l10.5 7L4 19z",
        ["pause"] = "M7 5h4v14H7zM13 5h4v14h-4z",
        ["playfill"] = "M8 5v14l12-7z",
        ["repeat"] = "M4 11V9a3 3 0 0 1 3-3h13m-3-3 3 3-3 3M20 13v2a3 3 0 0 1-3 3H4m3 3-3-3 3-3",
        ["queue"] = "M5 4h14a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zM15 4v16M6.5 9h5M6.5 12.5h5M6.5 16h3",
        ["speaker"] = "M3 9.5v5h3.5L11 18.5v-13L6.5 9.5z",
        ["wave1"] = "M14 10a2.8 2.8 0 0 1 0 4",
        ["wave2"] = "M16.3 7.8a6 6 0 0 1 0 8.4",
        ["wave3"] = "M18.6 5.6a9.2 9.2 0 0 1 0 12.8",
        ["mutex"] = "M15 9.5l5 5M20 9.5l-5 5",
        ["warn"] = "M12 3 2 20h20zM12 10v4M12 17h.01",
        ["grip"] = "M9 6h.01M15 6h.01M9 12h.01M15 12h.01M9 18h.01M15 18h.01",
        ["headphones"] = "M4 18v-5a8 8 0 0 1 16 0v5M4 15h3v5H4zM17 15h3v5h-3z",
        ["speakers"] = "M6 3h12v18H6zM12 14a2.5 2.5 0 1 0 0 .01M12 7h.01",
        ["usb"] = "M12 2v14M8 6l4-4 4 4M7 12v3l5 3 5-3v-3M12 18v4",
        ["tv"] = "M3 5h18v12H3zM8 21h8M12 17v4",
        ["minimize"] = "M5 12h14",
        ["dots"] = "M5 12h.01M12 12h.01M19 12h.01",
        ["plus"] = "M12 5v14M5 12h14",
        ["clock"] = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 7.5V12l3 2",
        ["chart"] = "M5 20v-7M12 20V4M19 20v-11",
        ["pin"] = "M9 4h6l-1 6 3 3H7l3-3zM12 13v7",
        ["info"] = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 11v5M12 8h.01",
        ["copy"] = "M9 9h11v11H9zM15 9V4H4v11h5",
        ["forward"] = "M9 6l6 6-6 6",
        ["columns"] = "M4 5h16v14H4zM9.5 5v14M15 5v14",
        ["tree"] = "M4 5h7M8 12h12M8 19h12M4.5 8v11",
        ["trash"] = "M4 7h16M9 7V4h6v3M6.5 7l1 13h9l1-13",
        ["eyeoff"] = "M4 4l16 16M9.5 5.6A10 10 0 0 1 12 5.3c5 0 8.5 4 9.5 6.7a13 13 0 0 1-3 4.2M6.5 7.5A13 13 0 0 0 2.5 12c1 2.7 4.5 6.7 9.5 6.7 1.4 0 2.7-.3 3.8-.8M10 10a3 3 0 0 0 4 4",
        ["sidebar"] = "M4 5h16v14H4zM9 5v14",
        ["mini"] = "M4 5h16v14H4zM12 12h5v4h-5z",
        ["keyboard"] = "M3 6h18v12H3zM7 10h.01M11 10h.01M15 10h.01M8 14h8",
        ["sliders"] = "M4 7h9M17 7h3M4 17h3M11 17h9M13 7a2 2 0 1 0 4 0a2 2 0 1 0-4 0zM7 17a2 2 0 1 0 4 0a2 2 0 1 0-4 0z",
        ["palette"] = "M12 3a9 9 0 1 0 0 18c1.5 0 2-1 1.6-2-.6-1.6.3-2.8 2-2.8H18a3 3 0 0 0 3-3c0-5.500-4-10.200-9-10.200zM7.500 12h.01M9.500 8h.01M14.500 8h.01",
        ["winmin"] = "M7 12.5h10",
        ["winmax"] = "M7.500 7.500h9v9h-9z",
        ["winrestore"] = "M7.500 9.500h7v7h-7zM9.500 9.500v-2h7v7h-2",
        ["wand"] = "M4 20 15 9M14 4l1 3 3 1-3 1-1 3-1-3-3-1 3-1zM19 13l.5 1.5L21 15l-1.5.5L19 17l-.5-1.5L17 15l1.5-.5z",
    };

    public static string Get(string nameOrPath) => Map.TryGetValue(nameOrPath, out var d) ? d : nameOrPath;

    static readonly Dictionary<string, Geometry> cache = new();
    public static Geometry Geo(string data)
    {
        if (cache.TryGetValue(data, out var g)) return g;
        g = Geometry.Parse(data);
        cache[data] = g;
        return g;
    }
}
