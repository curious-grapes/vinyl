using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Avalonia.Controls;
using Avalonia.Rendering.Composition;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The debug file: what is needed to find a problem, as plain text that can be read before it is sent.
/// It says how much music there is and of what kind, never which: no song, artist, album, folder or device names, no paths, no user name.</summary>
public static class Diagnostics
{
    public static async Task<string> Build(AppState s, Window? win)
    {
        var b = new StringBuilder();
        void Head(string t) => b.AppendLine().AppendLine("== " + t);
        void L(string k, object? v) => b.AppendLine(k + ": " + (v is IFormattable f ? f.ToString(null, System.Globalization.CultureInfo.InvariantCulture) : v));

        b.AppendLine("Vinyl debug file").AppendLine("Contains no names of songs, artists, albums, folders or devices, no paths, no account name.");
        Head("Program");
        var asm = typeof(Diagnostics).Assembly;
        L("Version", asm.GetName().Version);
        L("Build", asm.ManifestModule.ModuleVersionId);
        L("Avalonia", typeof(Window).Assembly.GetName().Version);
        L("System", RuntimeInformation.OSDescription + " " + RuntimeInformation.OSArchitecture + ", Vinyl " + RuntimeInformation.ProcessArchitecture);
        L(".NET", RuntimeInformation.FrameworkDescription);
        L("Processor threads", Environment.ProcessorCount);
        L("Memory of the computer, MB", GC.GetGCMemoryInfo().TotalAvailableMemoryBytes >> 20);
        using (var p = Process.GetCurrentProcess()) { L("Memory used, MB", p.WorkingSet64 >> 20); L("Processor time, s", p.TotalProcessorTime.TotalSeconds.ToString("0")); L("Handles", p.HandleCount); L("Threads", p.Threads.Count); }
        L("Managed memory, MB", GC.GetTotalMemory(false) >> 20);
        L("Running for", Log.Up.ToString(@"d\.hh\:mm\:ss"));
        L("Language", System.Globalization.CultureInfo.CurrentUICulture.Name);

        Head("Drawing");
        L("Graphics cards", string.Join(", ", Gpus()));
        L("Hardware acceleration", s.S.Hardware + (s.S.Hardware != App.Hardware ? " (since the next start)" : ""));
        if (win != null)
        {
            try { var c = ElementComposition.GetElementVisual(win)?.Compositor; L("Graphics card in use", c != null && await c.TryGetCompositionGpuInterop() != null); } catch (Exception e) { L("Graphics card in use", "unknown, " + e.GetType().Name); }
            try { foreach (var x in win.Screens.All) L("Screen", $"{x.Bounds.Width}×{x.Bounds.Height} at {x.Bounds.X},{x.Bounds.Y}, scale {x.Scaling:0.##}" + (x.IsPrimary ? ", main" : "")); } catch { }
            L("Refresh rate, Hz", RefreshRate());
            L("Window", $"{win.Width:0}×{win.Height:0} at {win.Position.X},{win.Position.Y}, {win.WindowState}, scale {win.RenderScaling:0.##}");
            L("Parts in the window", win.GetVisualDescendants().Count());
        }

        Head("Page");
        L("Open", s.View + (s.Mini ? ", mini player" : "") + (s.Q.Length > 0 ? ", searching (" + s.Q.Length + " letters)" : ""));
        L("Panels", $"queue {s.ShowQueue}, docked {s.Docked}, tab {s.Tab}, menu {s.Menu != null}, card {s.Info != null || s.Ask != null}");
        if (s.Sel is { } sel) L("Selected folder", $"{sel.Type}, {sel.AllCount()} songs, {sel.Kids.Count} folders, {sel.Links.Count} linked songs, depth {s.FPath.Count}");
        L("Selected songs", s.Picked.Count);

        Head("Library");
        var lib = s.Lib; var t = lib.Tracks;
        L("Songs", t.Count); L("Albums", lib.Albums.Count); L("Artists", lib.Artists.Count);
        L("Folders at the top", string.Join(", ", lib.Top.GroupBy(f => f.Type).Select(g => g.Key + " " + g.Count())));
        L("Songs per playlist", string.Join(", ", s.Playlists.Select(f => f.AllCount()).OrderByDescending(n => n).Take(20)));
        L("Most songs in one album", lib.Albums.Count == 0 ? 0 : lib.Albums.Max(a => a.Tracks.Count));
        L("Formats", string.Join(", ", t.GroupBy(x => x.Format).OrderByDescending(g => g.Count()).Select(g => g.Key + " " + g.Count())));
        L("Tags", string.Join(", ", t.GroupBy(x => x.TagStatus).Select(g => g.Key + " " + g.Count())));
        L("Songs with a picture inside", t.Count(x => x.HasEmbeddedArt)); L("Albums with a cover file", lib.Albums.Count(a => a.CoverFile != null)); L("Albums without any cover", lib.Albums.Count(a => a.CoverStamp.Length == 0));
        L("Songs of 0 seconds", t.Count(x => x.Seconds <= 0)); L("Size, MB", t.Sum(x => x.Size) >> 20);
        L("Longest path, letters", t.Count == 0 ? 0 : t.Max(x => x.Path.Length));
        L("Drive", DriveKind(s.LibraryRoot)); L("Reading now", s.Scanning);

        Head("Playing");
        L("Engine", s.P.Engine.Name); L("State", s.P.Cur == null ? "nothing" : s.P.Playing ? "playing" : "paused");
        if (s.P.Cur is { } cur) L("Song", $"{cur.Format}, {cur.Seconds:0} s, {cur.SampleRate} Hz, {cur.BitDepth} bit, at {s.P.Pos:0} s, " + (cur.Album == null ? "no album" : cur.Album.Loose ? "loose song" : "in an album") + $", picture inside {cur.HasEmbeddedArt}, cover found {Covers.Get(cur) != null}, file there {!cur.Missing}");
        L("Queue", $"{s.P.UserQ.Count} added, {s.P.Ctx.Refs.Count} in the list, shuffle {s.P.Shuffle}, repeat {s.P.Repeat}, plays {s.P.Scope}, volume {s.P.Volume}, muted {s.P.Muted}");
        L("Favourites, play counts, history", $"{s.P.Data.Favs.Count}, {s.P.Data.Plays.Count}, {s.P.Hist.Count}");
        try { L("Sound devices", s.P.Engine.Devices().Count); } catch { }

        Head("Settings");
        // named one by one, so a setting added later can't end up here by itself
        var o = s.S;
        L("Look", $"theme {o.Theme}, backdrop from cover {o.Ambient}, accent {(o.Accent is "cover" or "system" ? o.Accent : "own")}, layout {o.Layout}, folders as {o.FolderMode}, albums as {o.AlbumMode}, albums by {o.AlbumSort}");
        L("Sidebar", string.Join(" ", o.Nav) + $", slim {o.NavSlim}, playlists {o.NavPlaylists}, rescan {o.NavRescan}, {o.Pins.Count} pinned");
        L("Songs table", string.Join(" ", o.ColOrder.Where(k => o.Cols.TryGetValue(k, out var on) && on)) + $", by {o.SortKey} {o.SortDir}");
        L("Library", $"look at start {o.ScanOnStart}, watch {o.Watch}, fill tags {o.AutoTag}, {o.SkipFolders.Count} folders left out");
        L("Window and tray", $"close to tray {o.CloseToTray}, minimize to tray {o.MinimizeToTray}, clicks {o.TrayClick} {o.TrayDouble} {o.TrayMiddle}, banner {o.Banner} {o.BannerStyle}, media keys {o.MediaKeys} (working {MediaControls.Active}), one click {o.OneClick}, history {o.KeepHistory}");
        L("Place", $"{o.WinW:0}×{o.WinH:0} at {o.WinX},{o.WinY}, maximized {o.Maximized}, mini at {o.MiniX},{o.MiniY}");

        b.AppendLine().Append(Log.Report());
        return Private(Log.Clean(b.ToString()), s);
    }

    /// <summary>A last look: should a long folder, album or song name still have slipped in through an error text, it goes.</summary>
    static string Private(string text, AppState s)
    {
        foreach (var n in s.Lib.Albums.Select(a => a.Name).Concat(s.Lib.Artists.Select(a => a.Name)).Concat(s.Lib.Top.Select(f => f.Name)).Concat(s.Lib.Tracks.Select(t => t.FileName)).Concat(s.Lib.Tracks.Select(t => t.Title)).Where(n => n.Length >= 8).Distinct().OrderByDescending(n => n.Length))
            if (text.Contains(n, StringComparison.OrdinalIgnoreCase)) text = text.Replace(n, "<name>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    /// <summary>Writes the file and shows it in File Explorer. Nothing is sent anywhere.</summary>
    public static async Task<string?> Save(AppState s, Window? win)
    {
        try
        {
            var dir = Path.Combine(Path.GetDirectoryName(s.S.FilePath)!, "debug"); Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "vinyl-debug-" + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".txt");
            await File.WriteAllTextAsync(file, await Build(s, win));
            return file;
        }
        catch (Exception e) { Log.Error("debug file", e); s.ShowToast(new Notice("miss", "Couldn't write the debug file", e.Message)); return null; }
    }

    static string DriveKind(string root)
    {
        try { var d = new DriveInfo(Path.GetPathRoot(root)!); return d.DriveType + ", " + d.DriveFormat; } catch { return root.StartsWith(@"\\") ? "Network" : "unknown"; }
    }

    // ------------------------------------------------------------ Windows

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevices(string? dev, int i, ref DISPLAY_DEVICE d, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr dc, int i);

    static List<string> Gpus()
    {
        var l = new List<string>();
        if (OperatingSystem.IsWindows()) try { for (int i = 0; i < 16; i++) { var d = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() }; if (!EnumDisplayDevices(null, i, ref d, 0)) break; if (!l.Contains(d.DeviceString)) l.Add(d.DeviceString); } } catch { }
        return l;
    }
    static int RefreshRate()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        var dc = GetDC(IntPtr.Zero); try { return GetDeviceCaps(dc, 116); } finally { ReleaseDC(IntPtr.Zero, dc); }
    }
}
