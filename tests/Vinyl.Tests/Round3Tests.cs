using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI;
using Vinyl.UI.Views;
using Xunit;
using static Vinyl.Tests.FlowTests;

namespace Vinyl.Tests;

public class Round3Tests
{
    static (AppState s, MainWindow win) Open(string? lib = null)
    {
        var s = H.State(true, lib); s.Immediate = true;
        return (s, H.Window(s, 1440, 900));
    }
    /// <summary>Timers only run in the headless window while the test awaits.</summary>
    static async Task Until(Func<bool> ok, int ms = 15000) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!ok() && DateTime.UtcNow < end) { await Task.Delay(20); H.Pump(); } Assert.True(ok(), "timed out"); }
    static TextBox Box(Window win) => All(win).OfType<TextBox>().First(t => t.Classes.Contains("search"));

    // ------------------------------------------------------------ folders to include

    [Fact]
    public void FilterStates()
    {
        var tree = new Dictionary<string, string[]> { [@"C:\M"] = new[] { @"C:\M\A", @"C:\M\B" }, [@"C:\M\A"] = new[] { @"C:\M\A\1", @"C:\M\A\2" } };
        IEnumerable<string> Subs(string d) => tree.TryGetValue(d, out var v) ? v : Array.Empty<string>();
        var f = new FolderFilter();
        Assert.True(f.State(@"C:\M"));
        f.Set(@"C:\M\A\1", false, Subs);
        Assert.Null(f.State(@"C:\M")); Assert.Null(f.State(@"C:\M\A")); Assert.False(f.State(@"C:\M\A\1")); Assert.True(f.State(@"C:\M\A\2")); Assert.True(f.State(@"C:\M\B"));
        f.Set(@"C:\M\A", true, Subs);
        Assert.Empty(f.Skipped);
        f.Set(@"C:\M", false, Subs);
        Assert.False(f.State(@"C:\M\A\2"));
        f.Set(@"C:\M\A\2", true, Subs); // only this one inside a folder that is off
        Assert.Null(f.State(@"C:\M")); Assert.Null(f.State(@"C:\M\A")); Assert.True(f.State(@"C:\M\A\2")); Assert.False(f.State(@"C:\M\A\1")); Assert.False(f.State(@"C:\M\B"));
        Assert.True(f.SkipsOwnFiles(@"C:\M")); Assert.True(f.SkipsOwnFiles(@"C:\M\A")); Assert.False(f.SkipsOwnFiles(@"C:\M\A\2"));
        Assert.True(new FolderFilter(new[] { @"C:\M\A" }).State(@"C:\M\AB"));
    }

    [AvaloniaFact]
    public async Task UntickedFolderLeavesTheLibraryAndComesBack()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir);
            var n = s.Lib.Tracks.Count;
            s.SettingsTab = "folders"; s.ToggleSettings(); H.Pump();
            Click(win, "Included: Radiohead");
            Assert.Contains(Path.Combine(dir, "Radiohead"), s.S.SkipFolders);
            await Until(() => s.Lib.Top.All(t => t.Name != "Radiohead") && !s.Scanning);
            Assert.True(s.Lib.Tracks.Count < n);
            Named(win, "Partly included: " + Path.GetFileName(dir));
            Click(win, "Left out: Radiohead");
            await Until(() => s.Lib.Tracks.Count == n && !s.Scanning);
            // one album only
            Click(win, "Open Radiohead"); Click(win, "Included: " + Path.GetFileName(Directory.GetDirectories(Path.Combine(dir, "Radiohead"))[0]));
            await Until(() => s.Lib.Artists.First(a => a.Name == "Radiohead").Albums.Count == 1 && !s.Scanning);
            Named(win, "Partly included: Radiohead");
            Assert.NotEmpty(Settings.Load(Path.GetDirectoryName(s.S.FilePath)).SkipFolders);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    // ------------------------------------------------------------ artist folders with loose songs

    [AvaloniaFact]
    public void ArtistFolderWithOnlyFilesShowsItsSongs()
    {
        var dir = H.CopyLib();
        try
        {
            var a = Path.Combine(dir, "Loose Artist"); Directory.CreateDirectory(a);
            var some = Directory.GetFiles(Path.Combine(dir, "YT Road Trip")).Where(f => Library.AudioExt.Contains(Path.GetExtension(f))).Take(4).ToList();
            foreach (var f in some) File.Copy(f, Path.Combine(a, Path.GetFileName(f)));
            Library.WriteFolderType(a, FolderType.Artist);
            var (s, win) = Open(dir);
            Click(win, "Loose Artist");
            Assert.Equal(FolderType.Artist, s.Sel!.Type);
            var al = Assert.Single(s.Lib.Artists.First(x => x.Name == "Loose Artist").Albums);
            Assert.Equal(some.Count, al.Tracks.Count);
            foreach (var t in al.Tracks) Named(win, "Play " + t.Title);
            Click(win, "Play " + al.Tracks[1].Title);
            Assert.Same(al.Tracks[1], s.P.Cur); Assert.Equal(some.Count, s.P.Ctx.Refs.Count);
            s.S.FolderMode = "tree"; s.Touch(); H.Pump();
            foreach (var t in al.Tracks) Named(win, "Play " + t.Title);
            // with an album folder beside the files both show
            Directory.CreateDirectory(Path.Combine(a, "Real Album")); File.Copy(some[0], Path.Combine(a, "Real Album", Path.GetFileName(some[0])));
            Assert.Equal(2, Library.Scan(dir).Artists.First(x => x.Name == "Loose Artist").Albums.Count);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    // ------------------------------------------------------------ playlists

    [AvaloniaFact]
    public async Task MakePlaylistAddSongsSortAndRemove()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir);
            Click(win, "New playlist");
            Assert.True(s.Ask!.Box.IsFocused, "name field has no focus");
            win.KeyTextInput("My mix"); H.Pump();
            Key(win, Avalonia.Input.Key.Enter);
            await Until(() => s.Playlists.Any(p => p.Name == "My mix") && s.Sel?.Name == "My mix");
            Assert.Null(s.Ask);
            var count = s.Lib.Tracks.Count;
            var ts = s.Lib.Albums[0].Tracks;
            s.AddToPlaylist(s.Playlists.First(p => p.Name == "My mix"), new() { ts[2] }); Thread.Sleep(15);
            s.AddToPlaylist(s.Playlists.First(p => p.Name == "My mix"), new() { ts[0], ts[2] }); H.Pump();
            var f = s.Playlists.First(p => p.Name == "My mix");
            Assert.Equal(new[] { ts[0], ts[2] }, f.AllList()); // newest first
            Click(win, "Play " + ts[2].Title);
            Assert.Same(ts[2], s.P.Cur); Assert.Equal("My mix", s.P.Ctx.Name);
            Click(win, "Turn the order round");
            Assert.Equal(new[] { ts[2], ts[0] }, f.AllList());
            // survives a new scan, without doubling the songs
            var again = Library.Scan(dir);
            Assert.Equal(count, again.Tracks.Count);
            Assert.Equal(2, again.Top.First(t => t.Name == "My mix").AllCount());
            RightClick(win, "Play " + ts[0].Title); Click(win, "Remove from this playlist");
            Assert.Single(s.Playlists.First(p => p.Name == "My mix").AllList());
            Assert.True(File.Exists(ts[0].Path));
            Click(win, ButtonWithText(win, "Undo"));
            Assert.Equal(2, s.Playlists.First(p => p.Name == "My mix").AllCount());
            // a second one with the same name is refused
            s.AskNewPlaylist(); H.Pump(); s.Ask!.Box.Text = "My mix"; Click(win, "Create");
            Assert.NotNull(s.Ask); Key(win, Avalonia.Input.Key.Escape); Assert.Null(s.Ask);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void PlaylistFoldersSortByDateFirstAndByColumn()
    {
        var (s, win) = Open();
        Click(win, "YT Chill Mix");
        var f = s.Sel!;
        Assert.Equal(f.Files.Select(t => t.Added).OrderByDescending(x => x), f.AllList().Select(t => t.Added));
        Click(win, "Sort playlist"); Click(win, "Title");
        Assert.Equal(f.AllList().Select(t => t.Title).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase), f.AllList().Select(t => t.Title));
        Click(win, "Sort playlist"); Click(win, "Saved order");
        Assert.Equal(f.Files, f.AllList());
        win.Close();
    }

    [AvaloniaFact]
    public void FavouritesLeadsThePlaylists()
    {
        var (s, win) = Open();
        double Y(string n) => Centre(win, Named(win, n)).Y;
        Assert.True(Y("Songs") < Y("Favourites") && Y("Favourites") < Y("YT Chill Mix") && Y("YT Road Trip") < Y("New playlist"));
        Click(win, "Favourites"); Assert.Equal("favs", s.View);
        s.MoveNav("folders", 9); H.Pump();
        Assert.Equal("favs", s.S.Nav[^1]);
        win.Close();
    }

    // ------------------------------------------------------------ search from the keyboard

    [AvaloniaFact]
    public void SearchWithKeysOnly()
    {
        var (s, win) = Open();
        Key(win, Avalonia.Input.Key.F, RawInputModifiers.Control);
        var box = Box(win); Assert.True(box.IsFocused);
        win.KeyTextInput("in"); H.Pump();
        var playing = s.P.Playing;
        win.KeyTextInput(" "); H.Pump(); // still typing: a space is a space
        Assert.Equal("in ", s.Query); Assert.Equal(playing, s.P.Playing);
        box.Text = ""; H.Pump(); win.KeyTextInput("fish"); H.Pump();
        Key(win, Avalonia.Input.Key.Down); Key(win, Avalonia.Input.Key.Up);
        Assert.Equal(0, s.SearchPick); Assert.True(s.SearchNav);
        while (true) { var at = s.SearchPick; Key(win, Avalonia.Input.Key.Down); if (s.SearchPick == at) break; }
        Assert.Equal("fish", s.Query);
        Key(win, Avalonia.Input.Key.Left); Assert.Equal(3, Box(win).CaretIndex); // the cursor in the text
        s.SetQuery("nude"); H.Pump();
        Key(win, Avalonia.Input.Key.Enter);
        Assert.Contains("nude", s.P.Cur!.Title, StringComparison.OrdinalIgnoreCase); Assert.True(s.P.Playing);
        Assert.Equal("nude", s.Query); // the results stay
        Key(win, Avalonia.Input.Key.Space); Assert.False(s.P.Playing); // already playing: pause
        Key(win, Avalonia.Input.Key.Space); Assert.True(s.P.Playing);
        ClickAt(win, new Point(700, 700)); // away from the box
        Assert.False(Box(win).IsFocused);
        Key(win, Avalonia.Input.Key.Escape); Assert.Equal("", s.Query);
        Key(win, Avalonia.Input.Key.Space); Assert.False(s.P.Playing); Assert.Equal("", s.Query);
        // opening an artist leaves the box too
        Key(win, Avalonia.Input.Key.F, RawInputModifiers.Control); s.SetQuery("radiohead"); H.Pump();
        Key(win, Avalonia.Input.Key.Enter); Assert.Equal("Radiohead", s.Sel?.Name); Assert.Equal("", s.Query);
        Key(win, Avalonia.Input.Key.Space); Assert.True(s.P.Playing); Assert.Equal("", s.Query);
        win.Close();
    }

    // ------------------------------------------------------------ cover flow with a touchpad

    [AvaloniaFact]
    public async Task SlowTouchpadScrollGoesByDistance()
    {
        var (s, win) = Open();
        s.Cf = 3; Click(win, "Albums"); Click(win, "Cover Flow view");
        var stage = All(win).First(c => c.GetType().Name == "Stage"); var mid = Centre(win, stage) - new Point(0, 60);
        for (int i = 0; i < 40; i++) win.MouseWheel(mid, new Vector(0, -0.1)); // 4 steps of travel in small parts
        H.Pump();
        Assert.InRange(s.Cf, 8, 11);
        var at = s.Cf;
        for (int i = 0; i < 4; i++) win.MouseWheel(mid, new Vector(0, 1.05)); // the same way back, but quick: further
        H.Pump();
        Assert.True(s.Cf <= 3, "quick stroke only went from " + at + " to " + s.Cf);
        await Task.Delay(700); H.Pump(); at = s.Cf;
        win.MouseWheel(mid, new Vector(0, -1)); H.Pump(); // a mouse wheel step is one album
        Assert.Equal(at + 1, s.Cf);
        win.Close();
    }

    // ------------------------------------------------------------ tray

    [AvaloniaFact]
    public void TrayClicksFollowTheSettings()
    {
        var (s, win) = Open();
        var tray = new Tray(s, win, native: false);
        s.S.TrayClick = "play"; s.S.TrayDouble = "show"; s.S.TrayMiddle = "next";
        tray.HideToTray(); H.Pump(); var was = s.P.Playing;
        tray.Click(); Assert.NotEqual(was, s.P.Playing); Assert.False(win.IsVisible);
        tray.Click(); Assert.True(win.IsVisible); Assert.Equal(was, s.P.Playing); // a double click takes the first one back
        var cur = s.P.Cur; tray.Middle(); Assert.NotSame(cur, s.P.Cur);
        s.S.TrayDouble = "none"; was = s.P.Playing;
        tray.Click(); Assert.NotEqual(was, s.P.Playing); tray.Click(); Assert.Equal(was, s.P.Playing);
        s.SettingsTab = "general"; s.ToggleSettings(); H.Pump();
        Click(win, "Tray click"); Click(win, "Next song"); Assert.Equal("next", s.S.TrayClick);
        win.Close();
    }
}
