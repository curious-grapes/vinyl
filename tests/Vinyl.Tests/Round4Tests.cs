using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI;
using Vinyl.UI.Views;
using Xunit;
using static Vinyl.Tests.FlowTests;

namespace Vinyl.Tests;

/// <summary>Things that went wrong in real use: big playlists, lists that jump, the mini player's place and cover, menus.</summary>
public class Round4Tests
{
    static (AppState s, MainWindow win) Open(string? lib = null, double w = 1440, double h = 900)
    {
        var s = H.State(true, lib); s.Immediate = true;
        return (s, H.Window(s, w, h));
    }
    static async Task Until(Func<bool> ok, int ms = 20000) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!ok() && DateTime.UtcNow < end) { await Task.Delay(20); H.Pump(); } Assert.True(ok(), "timed out"); }

    /// <summary>The test library plus one playlist folder with n songs.</summary>
    internal static string BigLib(int n)
    {
        var dir = H.CopyLib(); var big = Path.Combine(dir, "Big playlist"); Directory.CreateDirectory(big);
        var src = Directory.GetFiles(dir, "*.flac", SearchOption.AllDirectories).OrderBy(f => new FileInfo(f).Length).Take(12).ToList();
        for (int i = 0; i < n; i++) File.Copy(src[i % src.Count], Path.Combine(big, $"Artist {i % 37} - Song number {i:0000}.flac"));
        Library.WriteFolderType(big, FolderType.Playlist);
        return dir;
    }
    static ScrollViewer Scroller(Window win, string tag) => All(win).OfType<ScrollViewer>().First(x => x.Tag is string t && t.StartsWith(tag));

    // ------------------------------------------------------------ big playlists

    [AvaloniaFact]
    public void PlaylistOf600SongsStaysQuick()
    {
        var dir = BigLib(600);
        try
        {
            var small = Path.Combine(dir, "Small playlist"); Directory.CreateDirectory(small);
            foreach (var f in Directory.GetFiles(Path.Combine(dir, "Big playlist"), "*.flac").Take(60)) File.Copy(f, Path.Combine(small, Path.GetFileName(f)));
            Library.WriteFolderType(small, FolderType.Playlist);
            var (s, win) = Open(dir);
            s.View = "folders"; s.PickFolder(Top(s, "Big playlist")); H.Pump();
            var rows = win.GetVisualDescendants().OfType<VirtualRows>().First(r => r.Count == 600);
            Assert.InRange(rows.LiveCount, 5, 60); // only what is near the screen
            var parts = win.GetVisualDescendants().Count();
            Assert.True(parts < 4500, parts + " parts in the window");

            var sv = Scroller(win, "sr:main");
            var first = rows.LiveCount;
            for (int i = 1; i <= 40; i++) { sv.Offset = new Vector(0, sv.Extent.Height * i / 40); H.Pump(); }
            Assert.InRange(rows.LiveCount, 5, 60);
            Assert.NotNull(TryNamed(win, "Play " + s.Sel!.AllList()[599].Title)); // the last song is there, at the end

            // a song starts in the middle of the list: the page is drawn again. That may not take longer than with a tenth of the songs.
            // Compared on the same computer, in turns, so a slow or busy one gives the same answer.
            double Draw(string list)
            {
                s.PickFolder(Top(s, list)); H.Pump(); s.Touch();
                var watch = System.Diagnostics.Stopwatch.StartNew(); s.Touch(); return watch.Elapsed.TotalMilliseconds;
            }
            var few = new List<double>(); var many = new List<double>();
            for (int i = 0; i < 9; i++) { few.Add(Draw("Small playlist")); many.Add(Draw("Big playlist")); }
            few.Sort(); many.Sort();
            Assert.True(many[4] < few[4] * 2.5, $"drawing the page takes {many[4]:0} ms with 600 songs, {few[4]:0} ms with 60");
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void LengthOfAListDoesNotMatter()
    {
        var made = 0;
        var rows = new VirtualRows(20000, 40, i => { made++; return new Border { Tag = i }; });
        var sv = new ScrollViewer { Content = rows, Width = 400, Height = 600 };
        var win = new Window { Width = 400, Height = 600, Content = sv }; win.Show(); H.Pump();
        Assert.InRange(made, 15, 60);
        sv.Offset = new Vector(0, 400000); H.Pump();
        Assert.Contains(rows.Children, c => c.Tag is 10005);
        Assert.InRange(made, 30, 120);
        Assert.Equal(800000, sv.Extent.Height, 1);
        // a small step finds its rows already there
        var before = made; sv.Offset = new Vector(0, 400050); H.Pump();
        Assert.Equal(before, made);
        win.Close();
    }

    // ------------------------------------------------------------ lists keep their place

    [AvaloniaFact]
    public void RightClickLeavesThePageAlone()
    {
        var dir = BigLib(120);
        try
        {
            var (s, win) = Open(dir, h: 640);
            s.View = "folders"; s.PickFolder(Top(s, "Big playlist")); H.Pump();
            var side = Scroller(win, "fv:c1"); var main = Scroller(win, "sr:main");
            side.Offset = new Vector(0, 300); main.Offset = new Vector(0, 900); H.Pump();
            var drawn = 0; s.Changed += () => drawn++;
            foreach (var sv in new[] { side, main })
            {
                var row = sv.GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("trow") && b.TranslatePoint(new Point(0, 0), sv) is { Y: > 100 and < 300 });
                ClickAt(win, Centre(win, row), MouseButton.Right);
                Assert.NotNull(s.Menu);
                Assert.Same(sv, Scroller(win, (string)sv.Tag!)); // the very same list, not a new one
                Assert.Equal(sv == side ? 300 : 900, sv.Offset.Y, 1);
                Key(win, Avalonia.Input.Key.Escape);
                Assert.Null(s.Menu);
            }
            s.ShowToast(new Notice("ok", "a", "b")); s.HideToast();
            Assert.Equal(0, drawn);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void DrawnAgainPageIsAtItsPlaceBeforeItIsSeen()
    {
        var dir = BigLib(120);
        try
        {
            var (s, win) = Open(dir, h: 640);
            foreach (var mode in new[] { "columns", "tree" })
            {
                s.S.FolderMode = mode; s.View = "folders"; s.PickFolder(Top(s, "Big playlist")); H.Pump();
                Scroller(win, "fv:c1").Offset = new Vector(0, 300); Scroller(win, "sr:main").Offset = new Vector(0, 900); H.Pump();
                s.Touch(); // draws at once here; no frame and no waiting job in between
                Assert.Equal(300, Scroller(win, "fv:c1").Offset.Y, 1);
                Assert.Equal(900, Scroller(win, "sr:main").Offset.Y, 1);
                Assert.True(win.GetVisualDescendants().OfType<VirtualRows>().First(r => r.Count == 120).LiveCount > 0);
            }
            s.View = "songs"; s.Touch(); H.Pump(); Scroller(win, "sr:main").Offset = new Vector(0, 2000); H.Pump();
            s.Touch(); Assert.Equal(2000, Scroller(win, "sr:main").Offset.Y, 1);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public async Task ChangingAFolderTypeDoesNotMoveTheList()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir, h: 640);
            s.View = "folders"; var top = Top(s, "Tame Impala"); s.PickFolder(top); H.Pump();
            Scroller(win, "fv:c1").Offset = new Vector(0, 330); H.Pump();
            s.Watch(true);
            var drawn = 0; var places = new List<double>();
            s.Changed += () => { drawn++; places.Add(Scroller(win, "fv:c1").Offset.Y); };
            s.SetFolderType(top, FolderType.Other);
            await Until(() => Top(s, "Tame Impala").Type == FolderType.Other && !s.Scanning);
            Assert.Equal("Tame Impala", s.Sel!.Name);
            await Task.Delay(2800); H.Pump(); // the watcher would look again after two seconds
            await Until(() => !s.Scanning);
            Assert.All(places, y => Assert.Equal(330, y, 1));
            Assert.InRange(drawn, 1, 2);
            s.Watch(false);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public async Task QuietLookForChangesDrawsOnlyWhenThereAreSome()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir);
            var drawn = 0; s.Changed += () => drawn++;
            var lib = s.Lib;
            s.Rescan(quiet: true); await Until(() => !s.Scanning);
            Assert.Equal(0, drawn); Assert.Same(lib, s.Lib);
            File.Copy(s.Lib.Tracks[0].Path, Path.Combine(dir, "YT Chill Mix", "New - Song.flac"));
            s.Rescan(quiet: true); await Until(() => !s.Scanning);
            Assert.True(drawn > 0); Assert.NotSame(lib, s.Lib);
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void VolumeDoesNotDrawThePageAgain()
    {
        var (s, win) = Open();
        var drawn = 0; s.Changed += () => drawn++;
        s.P.SetVolume(30); H.Pump();
        Assert.Equal(30, All(win).OfType<RangeBar>().First(b => NameOf(b) == "Volume").Value);
        s.P.ToggleMute(); H.Pump();
        Assert.NotNull(TryNamed(win, "Unmute")); Assert.Equal(0, All(win).OfType<RangeBar>().First(b => NameOf(b) == "Volume").Value);
        Assert.Equal(0, drawn);
        win.Close();
    }

    // ------------------------------------------------------------ menus

    [AvaloniaFact]
    public void RightClickElsewhereMovesTheMenuThere()
    {
        var (s, win) = Open();
        s.View = "folders"; s.PickFolder(Top(s, "Radiohead")); H.Pump();
        RightClick(win, "Air"); var first = s.Menu!; Assert.Equal("Air", first.Title);
        ClickAt(win, new Point(Centre(win, Named(win, "Björk")).X - 60, Centre(win, Named(win, "Björk")).Y), MouseButton.Right);
        Assert.NotNull(s.Menu); Assert.NotSame(first, s.Menu); Assert.Equal("Björk", s.Menu!.Title);
        // one menu on screen, not two
        Assert.Single(All(win).OfType<Border>(), b => b.Width == 250 && b.GetVisualDescendants().OfType<ScrollViewer>().Any());
        // on nothing in particular it just closes; so does a left click
        ClickAt(win, new Point(20, 20), MouseButton.Right); Assert.Null(s.Menu);
        RightClick(win, "Air"); ClickAt(win, Centre(win, Named(win, "Björk")) - new Point(60, 0)); Assert.Null(s.Menu); Assert.Equal("Radiohead", s.Sel!.Name);
        win.Close();
    }

    // ------------------------------------------------------------ the mini player

    [AvaloniaFact]
    public void FullWindowComesBackToItsPlace()
    {
        var (s, win) = Open();
        win.Position = new PixelPoint(210, 130); win.Width = 1300; win.Height = 800; H.Pump();
        s.ToMini(); H.Pump();
        Assert.Equal(380, win.Width);
        win.Position = new PixelPoint(900, 500); H.Pump(); // the mini player is dragged away
        s.ToggleArt(); H.Pump(); s.ToggleArt(); H.Pump();
        s.ExitMini(); H.Pump();
        Assert.Equal(new PixelPoint(210, 130), win.Position); Assert.Equal(1300, win.Width); Assert.Equal(800, win.Height);
        // and the mini player to its own
        s.ToMini(); H.Pump(); Assert.Equal(new PixelPoint(900, 500), win.Position);
        // closed while mini: the settings keep both
        win.Place.Save();
        Assert.Equal((210, 130, 1300d, 800d), (s.S.WinX, s.S.WinY, s.S.WinW, s.S.WinH)); Assert.Equal((900, 500), (s.S.MiniX, s.S.MiniY));
        s.ExitMini(); H.Pump();
        win.WindowState = WindowState.Maximized; H.Pump();
        s.ToMini(); H.Pump(); Assert.Equal(WindowState.Normal, win.WindowState);
        s.ExitMini(); H.Pump(); Assert.Equal(WindowState.Maximized, win.WindowState);
        win.WindowState = WindowState.Normal; H.Pump();
        win.Close();
    }

    [AvaloniaFact]
    public void MiniPlayerShowsThePictureInsideASong()
    {
        var dir = H.CopyLib();
        try
        {
            // a song in a playlist folder has no album; two loose songs of an artist share a folder, not a cover
            var mix = Directory.GetFiles(Path.Combine(dir, "YT Chill Mix"), "*.flac")[0];
            var loose = Path.Combine(dir, "Air", "loose one.flac"); File.Copy(mix, loose);
            var loose2 = Path.Combine(dir, "Air", "loose two.flac"); File.Copy(mix, loose2);
            var pics = Directory.GetFiles(H.TestLib, "cover.*", SearchOption.AllDirectories).Take(3).ToArray();
            foreach (var (f, i) in new[] { mix, loose, loose2 }.Select((f, i) => (f, i)))
                using (var t = TagLib.File.Create(f)) { t.Tag.Album = "Album " + i; t.Tag.Pictures = new TagLib.IPicture[] { new TagLib.Picture(pics[i]) }; t.Save(); }
            var (s, win) = Open(dir);
            s.ToMini(); H.Pump();
            var shown = new List<object>();
            foreach (var f in new[] { mix, loose, loose2 })
            {
                var t = s.Lib.Tracks.First(x => x.Path == f);
                s.P.SetTrack(t); H.Pump();
                var img = All(win).OfType<Image>().FirstOrDefault(i => i.Source != null && i.Bounds.Width > 200);
                Assert.True(img != null, "no cover in the mini player for " + Path.GetFileName(f));
                shown.Add(img!.Source!);
            }
            Assert.Equal(3, shown.Distinct().Count()); // each its own
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    // ------------------------------------------------------------ the seek line

    [AvaloniaFact]
    public void SeekLineIsEasyToHitAndCoversNothing()
    {
        foreach (var (w, h, mini) in new[] { (1440.0, 900.0, false), (960, 540, false), (380, 420, true), (380, 236, true) })
        {
            var s = H.State(); s.Immediate = true; s.Mini = mini; s.MiniArt = h != 236;
            var win = H.Window(s, w, h);
            foreach (var bar in All(win).OfType<RangeBar>().Where(b => NameOf(b) is "Seek" or "Volume"))
            {
                var mid = Centre(win, bar);
                foreach (var dy in new[] { -8.0, -4, 0, 4, 8 }) Assert.True(win.InputHitTest(new Point(mid.X, mid.Y + dy)) == bar, NameOf(bar) + " isn't hit " + dy + " px off the line at " + w + "×" + h);
                var r = new Rect(bar.TranslatePoint(new Point(0, 0), win)!.Value, bar.Bounds.Size);
                foreach (var b in All(win).OfType<Button>().Where(b => win.InputHitTest(Centre(win, b)) is Visual v && (v == b || b.IsVisualAncestorOf(v)))) // not what is scrolled away
                {
                    var o = new Rect(b.TranslatePoint(new Point(0, 0), win)!.Value, b.Bounds.Size);
                    Assert.False(r.Deflate(0.5).Intersects(o), NameOf(bar) + " lies over " + NameOf(b) + " at " + w + "×" + h);
                }
            }
            win.Close();
        }
    }

    // ------------------------------------------------------------ animations

    [AvaloniaFact]
    public async Task OpeningAnAlbumStartsWhereThePageWas()
    {
        var (s, win) = Open(h: 640);
        try
        {
            s.GoView("albums"); s.OpenAlbum = null; s.Touch(); H.Pump();
            AlbumsView.Animate = true;
            var list = s.AlbumList();
            double Y(Album a) => Named(win, a.Name + " by " + a.Artist).TranslatePoint(new Point(0, 0), win)!.Value.Y;
            foreach (var i in new[] { 9, 14, 1 }) // the third time an album below it was open, the second time one above
            {
                Named(win, list[i].Name + " by " + list[i].Artist).BringIntoView(); H.Pump();
                var y = Y(list[i]);
                s.OpenAlbum = list[i]; s.Touch(); win.UpdateLayout();
                Assert.True(Math.Abs(y - Y(list[i])) < 1, $"album {i} jumped from {y} to {Y(list[i])}, scrolled to {Scroller(win, "sr:main").Offset}"); // nothing has moved yet
                var ks = new List<double>(); AlbumsView.OnFrame = ks.Add;
                await Until(() => ks.Count > 0 && ks[^1] >= 1);
                Assert.True(ks.Count > 1);
                H.Pump();
                var sv = Scroller(win, "sr:main");
                Assert.Null(((Control)sv.Content!).RenderTransform);
                Assert.InRange(Y(list[i]), 0, 640);
                Assert.True(ShowsText(win, list[i].Tracks[0].Title));
            }
        }
        finally { AlbumsView.Animate = false; AlbumsView.OnFrame = null; win.Close(); }
    }

    [AvaloniaFact]
    public void AlbumsWithoutArtHaveASleeveInCoverFlow()
    {
        var s = H.State();
        foreach (var al in s.Lib.Albums) { var c = Baked.Of(al, 300, () => { }); Assert.True(c.Face != null && c.Mirror != null, "nothing to show for " + al.Name); }
        Assert.Contains(s.Lib.Albums, a => Covers.Get(a) == null); // the library has such albums
    }

    [AvaloniaFact]
    public void CoverFlowMovesWithoutLayout()
    {
        var (s, win) = Open();
        s.GoView("flow"); H.Pump();
        var stage = (Canvas)All(win).First(c => c.GetType().Name == "Stage");
        Assert.Single(stage.Children); // one control draws all covers
        var layouts = 0; win.LayoutUpdated += (_, _) => layouts++;
        var frames = 0; CoverFlowView.OnFrame = (_, _) => frames++;
        try
        {
            s.AlbumList(); CoverFlowView.Go(s, s.Cf - 3);
            for (int i = 0; i < 60 && Math.Abs(CoverFlowView.Now.Pos - s.Cf) > 0; i++) { Thread.Sleep(12); H.Pump(); }
            Assert.True(frames > 10, frames + " frames");
            Assert.True(layouts <= 3, layouts + " layouts in " + frames + " frames"); // the caption changes once
        }
        finally { CoverFlowView.OnFrame = null; win.Close(); }
    }

    // ------------------------------------------------------------ themes

    static double Contrast(Color a, Color b)
    {
        static double L(byte c) { var v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        static double Lum(Color c) => 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        var (x, y) = (Lum(a), Lum(b)); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    [AvaloniaFact]
    public void LightThemeAndBack()
    {
        var (s, win) = Open();
        try
        {
            Color Ink() => ((ISolidColorBrush)All(win).OfType<TextBlock>().First(t => t.Text == "Folders" && t.FontSize > 20).Foreground!).Color;
            var dark = Ink();
            s.S.Ambient = false; s.SetTheme("light"); H.Pump();
            Assert.True(Ink().R < 60 && dark.R > 200);
            var page = ((ISolidColorBrush)win.Background!).Color; Assert.True(page.R > 220);
            foreach (var (_, hex) in AccentService.Swatches)
            {
                C.SetAccent(hex);
                Assert.True(Contrast(Color.Parse(C.Accent), Colors.White) >= 4.5, hex + " can't be read on white");
                Assert.True(Contrast(Color.Parse(C.Accent), Color.Parse(C.AccentText)) >= 4.4, "text on " + hex);
            }
            foreach (var c in new[] { C.Text, C.Green, C.Yellow, C.Red, C.Heart }) Assert.True(Contrast(Color.Parse(C.Map(c)), page) >= 3.6, c + " on the light page");
            // on a picture the mini player stays dark
            s.ToMini(); H.Pump();
            var title = All(win).OfType<TextBlock>().First(t => t.Text == s.P.Cur!.Title);
            Assert.True(((ISolidColorBrush)title.Foreground!).Color.R > 200);
            s.ExitMini(); s.SetTheme("dark"); H.Pump();
            Assert.Equal(dark, Ink());
        }
        finally { s.SetTheme("dark"); win.Close(); }
    }

    // ------------------------------------------------------------ the debug file

    [AvaloniaFact]
    public async Task DebugFileTellsNoNames()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir);
            Log.Error("test", new IOException($"Could not find file '{dir}\\Radiohead\\OK Computer\\02 - Paranoid Android.flac'."));
            Log.Error("test 2", new IOException($"Access to {Path.Combine(dir, "Tame Impala", "Currents", "x.flac")} denied"));
            Log.Note("problem with Paranoid Android and " + Environment.UserName + " mail someone.else@example.com at \\\\nas\\music\\file.mp3");
            var text = await Diagnostics.Build(s, win);
            foreach (var bad in s.Lib.Albums.Select(a => a.Name).Where(n => n.Length >= 8).Concat(new[] { dir, "Paranoid Android", "Tame Impala", "example.com", "nas\\", @"C:\", "vinyl-test-" }))
                Assert.False(text.Contains(bad, StringComparison.OrdinalIgnoreCase), "names " + bad);
            if (Environment.UserName.Length > 4) Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
            foreach (var good in new[] { "Songs: " + s.Lib.Tracks.Count, "== Drawing", "== Settings", "Hardware acceleration: ", "== How long drawing took", "draw folders", "IOException", "Formats: FLAC" }) Assert.Contains(good, text);
            var file = await Diagnostics.Save(s, win);
            Assert.True(File.Exists(file));
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ProgramFileHasAnIcon()
    {
        var ico = File.ReadAllBytes(Path.Combine(H.Repo, "src", "Vinyl", "vinyl.ico"));
        var sizes = Enumerable.Range(0, BitConverter.ToUInt16(ico, 4)).Select(i => (int)ico[6 + i * 16]).ToList();
        foreach (var n in new[] { 16, 32, 48, 0 }) Assert.Contains(n, sizes); // 0 stands for 256
        Assert.Contains("<ApplicationIcon>vinyl.ico</ApplicationIcon>", File.ReadAllText(Path.Combine(H.Repo, "src", "Vinyl", "Vinyl.csproj")));
    }

    /// <summary>Draws the icon file from the icon in the code: set VINYL_ICO to the file to write.</summary>
    [AvaloniaFact]
    public void MakeIcon()
    {
        if (Environment.GetEnvironmentVariable("VINYL_ICO") is not { Length: > 0 } to) return;
        var sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }; var pics = sizes.Select(n => AppIcon.Png(n)).ToList();
        using var f = new BinaryWriter(File.Create(to));
        f.Write((ushort)0); f.Write((ushort)1); f.Write((ushort)sizes.Length);
        var at = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            f.Write((byte)sizes[i]); f.Write((byte)sizes[i]); f.Write((ushort)0); f.Write((ushort)1); f.Write((ushort)32); f.Write(pics[i].Length); f.Write(at);
            at += pics[i].Length;
        }
        foreach (var p in pics) f.Write(p);
    }
}
