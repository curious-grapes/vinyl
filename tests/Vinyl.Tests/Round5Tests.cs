using System.Text;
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

/// <summary>The drop on the lines, one Vinyl at a time, page at start, Ctrl+Q and Ctrl+W, no wrong-sized first frame, missing covers, tags by hand.</summary>
public class Round5Tests
{
    static (AppState s, MainWindow win) Open(string? lib = null, double w = 1440, double h = 900)
    {
        var s = H.State(true, lib); s.Immediate = true;
        return (s, H.Window(s, w, h));
    }
    static async Task Until(Func<bool> ok, int ms = 20000) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!ok() && DateTime.UtcNow < end) { await Task.Delay(15); H.Pump(); } Assert.True(ok(), "timed out"); }
    static RangeBar Bar(Window win, string name) => All(win).OfType<RangeBar>().First(b => NameOf(b) == name);

    // ------------------------------------------------------------ the drop

    [AvaloniaFact]
    public async Task DropGathersOnHoverAndFlowsBack()
    {
        var (s, win) = Open();
        foreach (var name in new[] { "Seek", "Volume" })
        {
            Assert.Equal(0, Bar(win, name).Drop);
            win.MouseMove(Centre(win, Bar(win, name)));
            var seen = new List<double>();
            await Until(() => { seen.Add(Bar(win, name).Drop); return Bar(win, name).Drop >= 1; });
            Assert.Contains(seen, d => d is > 0.05 and < 0.95); // it grows, it doesn't pop up
            Assert.True(seen.Max() < 1.05); // calm: no bounce
            // the page is drawn again (the next song starts): the drop stays
            s.Touch(); Assert.True(Bar(win, name).Drop > 0.9);
            H.Pump(); await Task.Delay(300); H.Pump(); Assert.True(Bar(win, name).Drop > 0.9);
            win.MouseMove(new Point(700, 300));
            await Until(() => Bar(win, name).Drop <= 0);
        }
        win.Close();
    }

    // ------------------------------------------------------------ start and end

    [AvaloniaFact]
    public void PageAtStart()
    {
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        AppState Start() => Boot.Create(new Options { Library = H.TestLib, Home = home, Sim = true, NoScan = true }, new SimEngine { RealTime = false });
        try
        {
            var s = Start(); Assert.Equal("last", s.S.StartPage);
            s.S.LastView = "songs"; s.S.Save(); Assert.Equal("songs", Start().View);
            s.S.StartPage = "albums"; s.S.Save(); Assert.Equal("albums", Start().View);
            s.S.StartPage = "gone"; s.S.Save(); Assert.Equal("songs", Start().View);
        }
        finally { Directory.Delete(home, true); }
        var (t, win) = Open();
        t.ToggleSettings(); H.Pump(); Click(win, "Page at start"); ClickMenuItem(win, "Cover Flow"); Assert.Equal("flow", t.S.StartPage);
        Click(win, "Page at start"); ClickMenuItem(win, "Last opened"); Assert.Equal("last", t.S.StartPage);
        win.Close();
    }

    [AvaloniaFact]
    public void CtrlWHidesAndCtrlQQuits()
    {
        var (s, win) = Open();
        s.S.CloseToTray = true; var hidden = 0; win.HideToTray = () => hidden++;
        Key(win, Avalonia.Input.Key.W, RawInputModifiers.Control); Assert.Equal(1, hidden); Assert.True(win.IsVisible); // the window stays open for the tray to hide
        Click(win, All(win).OfType<TextBox>().First()); // also while typing
        Key(win, Avalonia.Input.Key.W, RawInputModifiers.Control); Assert.Equal(2, hidden);
        s.ToMini(); H.Pump(); Key(win, Avalonia.Input.Key.W, RawInputModifiers.Control); Assert.Equal(3, hidden); s.ExitMini(); H.Pump();
        var closed = false; win.Closed += (_, _) => closed = true;
        win.KeyPress(Avalonia.Input.Key.Q, RawInputModifiers.Control, PhysicalKey.Q, null); Assert.True(closed); // although the close button only hides
    }

    [Fact]
    public async Task SecondVinylCallsTheFirst()
    {
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        // a mutex belongs to a thread, so each "program" gets one
        static Task<T> Elsewhere<T>(Func<T> f) => Task.Factory.StartNew(f, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var asked = new SemaphoreSlim(0); using var end = new ManualResetEventSlim(); using var ready = new ManualResetEventSlim();
        var first = Elsewhere(() => { var one = OneInstance.Claim(home); if (one == null) return false; one.Asked = () => asked.Release(); ready.Set(); end.Wait(); one.Dispose(); return true; });
        ready.Wait(5000);
        Assert.True(await Elsewhere(() => OneInstance.Claim(home + "\\") == null));
        Assert.True(await asked.WaitAsync(5000), "the first one wasn't asked to show itself");
        Assert.True(await Elsewhere(() => { using var other = OneInstance.Claim(home + "2"); return other != null; })); // other settings, other Vinyl
        end.Set(); Assert.True(await first);
        Assert.True(await Elsewhere(() => { using var again = OneInstance.Claim(home); return again != null; }));
    }

    [Fact]
    public void VersionComesFromOneFile()
    {
        var v = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(H.Repo, "src", "Vinyl", "Version.props")), "<Version>(.+?)</Version>").Groups[1].Value;
        Assert.Equal(v, typeof(App).Assembly.GetName().Version!.ToString(3));
    }

    // ------------------------------------------------------------ sizes

    [AvaloniaFact]
    public void NoFrameIsDrawnForAnotherWindowSize()
    {
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(home);
        var set = Settings.Load(home); set.WinW = 1000; set.WinH = 560; set.WinX = 50; set.WinY = 60; set.Save();
        Covers.Sync = true;
        var s = Boot.Create(new Options { Library = H.TestLib, Home = home, Sim = true, NoScan = true }, new SimEngine { RealTime = false });
        Assert.Equal((1000d, 560d), (s.W, s.H));
        var win = new MainWindow(s); win.Show();
        // like in the real program: changes wait, and a new size must not wait for the frame after it
        void Same(string when) { var bar = All(win).First(c => NameOf(c) == "Player bar"); Assert.True(Math.Abs(bar.Bounds.Width - win.ClientSize.Width) < 1 && Math.Abs(s.W - win.ClientSize.Width) < 1, when + ": drawn for " + s.W + ", the window is " + win.ClientSize.Width); }
        Same("start");
        var drawn = new List<double>(); s.Changed += () => drawn.Add(s.W);
        s.ToMini(); H.Pump(); s.ExitMini(); H.Pump(); Same("after the mini player");
        Assert.All(drawn, w => Assert.Contains(w, new[] { 380d, 1000d }));
        Assert.Equal(1000, drawn[^1]);
        win.Close(); Directory.Delete(home, true);
    }

    static byte[] Pixels(Window win, PixelRect r)
    {
        using var f = win.CaptureRenderedFrame()!; var b = new byte[r.Width * r.Height * 4];
        var hnd = System.Runtime.InteropServices.GCHandle.Alloc(b, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { f.CopyPixels(r, hnd.AddrOfPinnedObject(), b.Length, r.Width * 4); } finally { hnd.Free(); }
        return b;
    }
    static double Diff(byte[] a, byte[] b) { double d = 0; for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]); return d / a.Length; }

    [AvaloniaFact]
    public async Task TurnedCoverDoesNotChangeSizeAtTheEnd()
    {
        foreach (var (w, h) in new[] { (960d, 540d), (1200d, 700d) })
        {
            var (s, win) = Open(w: w, h: h);
            s.GoView("flow"); H.Pump();
            var stage = All(win).First(c => c.GetType().Name == "Stage"); var at = stage.TranslatePoint(default, win)!.Value;
            var mid = new PixelRect((int)(at.X + stage.Bounds.Width / 2 - 100), (int)at.Y + 30, 200, 130);
            byte[]? last = null; var k = 0.0; var clock = DateTime.UtcNow; CoverFlowView.Clock = () => clock; CoverFlowView.OnFrame = (_, f) => k = f;
            try
            {
                Click(win, stage); // turns it
                for (int i = 0; i < 2000 && k < 1; i++) { clock = clock.AddMilliseconds(4); await Task.Yield(); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); if (k is > 0.96 and < 1) { var px = Pixels(win, mid); if (k < 1) last = px; } }
                Assert.True(k >= 1 && last != null, $"turn {k}, flipped {s.CfFlip}, last {last != null}, {w}");
                H.Pump();
                Assert.True(Diff(last!, Pixels(win, mid)) < 10, "the list jumps at the end of the turn at " + w + "×" + h + ": " + Diff(last!, Pixels(win, mid)));
            }
            finally { CoverFlowView.OnFrame = null; CoverFlowView.Clock = () => DateTime.UtcNow; win.Close(); }
        }
    }

    [AvaloniaFact]
    public async Task OpenedAlbumIsThereWhileItOpens()
    {
        var (s, win) = Open(w: 960, h: 540);
        try
        {
            s.GoView("albums"); s.OpenAlbum = null; s.Touch(); H.Pump(); AlbumsView.Animate = true;
            var k = 0.0; AlbumsView.OnFrame = x => k = x;
            s.OpenAlbum = s.AlbumList()[2]; s.Touch();
            var got = false;
            for (int i = 0; i < 300 && k < 1; i++)
            {
                await Task.Delay(6); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                if (k is < 0.55 or >= 1) continue;
                got = true;
                var name = All(win).OfType<TextBlock>().First(t => t.Text == s.OpenAlbum.Name && t.FontSize > 20); var p = name.TranslatePoint(default, win)!.Value;
                var px = Pixels(win, new PixelRect((int)p.X, (int)p.Y, 30, 24));
                Assert.True(px.Where((_, n) => n % 4 == 1).Max() > 180, "the album is still blank at " + k); // its white title
            }
            Assert.True(got);
        }
        finally { AlbumsView.Animate = false; AlbumsView.OnFrame = null; win.Close(); }
    }

    // ------------------------------------------------------------ settings, library

    [AvaloniaFact]
    public void FoldersAreInsideLibrary()
    {
        var (s, win) = Open();
        s.ToggleSettings(); H.Pump();
        Assert.Null(TryNamed(win, "Folders settings"));
        Click(win, "Library settings"); Click(win, "Choose folders");
        Assert.NotNull(TryNamed(win, "Included: Radiohead"));
        Click(win, "Back to Library"); Assert.NotNull(TryNamed(win, "Rescan library"));
        win.Close();
    }

    // ------------------------------------------------------------ missing covers

    static byte[] Jpg() => File.ReadAllBytes(Directory.GetFiles(H.TestLib, "cover.jpg", SearchOption.AllDirectories)[0]);
    static byte[] Js(string s) => Encoding.UTF8.GetBytes(s);
    static string Mp3(string dir, string name, string? artist, string? title, string? album)
    {
        var frame = new byte[417]; frame[0] = 0xFF; frame[1] = 0xFB; frame[2] = 0x90;
        var path = Path.Combine(dir, name); File.WriteAllBytes(path, Enumerable.Repeat(frame, 200).SelectMany(x => x).ToArray());
        using var f = TagLib.File.Create(path); f.Tag.Title = title; f.Tag.Performers = artist == null ? Array.Empty<string>() : new[] { artist }; f.Tag.Album = album; f.Save();
        return path;
    }

    [Fact]
    public void OnlyTheRightCoverFits()
    {
        CoverWant W(string a, string n) => new() { Artist = a, Name = n };
        Assert.True(CoverFinder.Fits(W("Radiohead", "OK Computer"), "Radiohead", "OK Computer (Remastered)"));
        Assert.True(CoverFinder.Fits(W("Sigur Ros", "Agaetis byrjun"), "Sigur Rós", "Ágætis byrjun".Replace("æ", "ae")));
        Assert.True(CoverFinder.Fits(W("The Beatles", "Abbey Road"), "Beatles", "Abbey Road (Super Deluxe Edition)"));
        Assert.False(CoverFinder.Fits(W("Radiohead", "OK Computer"), "Vitamin String Quartet", "OK Computer"));
        Assert.False(CoverFinder.Fits(W("Radiohead", "OK Computer"), "Radiohead", "Kid A"));
        Assert.False(CoverFinder.Fits(W("Air", "Moon Safari"), "Airbourne", "Moon Safari"));
        Assert.False(CoverFinder.Fits(W("ABBA", "Gold"), "ABBA", "Golden Years"));
    }

    [AvaloniaFact]
    public async Task MissingCoversAreFoundShownAndWritten()
    {
        var dir = H.CopyLib(); var old = CoverFinder.Fetch; var urls = new List<string>();
        try
        {
            CoverFinder.DeezerMs = 0; CoverFinder.ItunesMs = 0;
            var mix = Path.Combine(dir, "YT Chill Mix");
            var a = Mp3(mix, "a.mp3", "Real Artist", "Real Song", null); var b = Mp3(mix, "b.mp3", "Other Artist", "Other Song", "Other Album"); var c = Mp3(mix, "c.mp3", "Nobody", "Unheard", null);
            CoverFinder.Fetch = (url, _) =>
            {
                lock (urls) urls.Add(url);
                if (url.Contains(".dzcdn.net") || url.Contains(".mzstatic.com")) return Task.FromResult(Jpg());
                if (url.Contains("deezer") && url.Contains("Real%20Artist")) return Task.FromResult(Js("""{"data":[{"title":"Real Song","artist":{"name":"A Cover Band"},"album":{"title":"x","cover_xl":"https://cdn-images.dzcdn.net/images/cover/bad/1000x1000-0.jpg"}},{"title":"Real Song","artist":{"name":"Real Artist"},"album":{"title":"Real Album","cover_xl":"https://cdn-images.dzcdn.net/images/cover/good/1000x1000-0.jpg"}}]}"""));
                if (url.Contains("itunes") && url.Contains("Other%20Album")) return Task.FromResult(Js("""{"results":[{"artistName":"Other Artist","collectionName":"Other Album","artworkUrl100":"https://is1-ssl.mzstatic.com/image/1/100x100bb.jpg"}]}"""));
                return Task.FromResult(Js(url.Contains("deezer") ? "{\"data\":[]}" : "{\"results\":[]}"));
            };
            var (s, win) = Open(dir);
            s.ToggleSettings(); s.SettingsTab = "library"; s.Touch(); H.Pump();
            Click(win, "Find missing covers");
            await Until(() => !CoversView.Busy(s));
            Assert.Contains("https://cdn-images.dzcdn.net/images/cover/good/600x600-0.jpg", urls); Assert.DoesNotContain(urls, u => u.Contains("/bad/"));
            Assert.All(urls, u => Assert.DoesNotContain("vinyl-test", u)); // no paths
            Assert.NotNull(TryNamed(win, "Use cover: Real Song")); Assert.NotNull(TryNamed(win, "Use cover: Other Album"));
            Assert.Null(TagInfo.ReadPicture(a)); // nothing is written before it is asked for
            Click(win, "Use cover: Other Album"); Assert.NotNull(TryNamed(win, "Leave out: Other Album"));
            Click(win, "Add covers to the files");
            await Until(() => !CoversView.Busy(s) && !s.Scanning);
            Assert.Equal(Jpg(), TagInfo.ReadPicture(a)); Assert.Null(TagInfo.ReadPicture(b)); Assert.Null(TagInfo.ReadPicture(c));
            using (var f = TagLib.File.Create(a)) { Assert.Equal("Real Song", f.Tag.Title); Assert.Equal("Real Artist", f.Tag.FirstPerformer); Assert.Equal("image/jpeg", f.Tag.Pictures[0].MimeType); }
            await Until(() => s.Lib.Tracks.First(t => t.Path == a).HasEmbeddedArt);
            Assert.DoesNotContain(CoverFinder.Missing(s.Lib), w => w.Name == "Real Song");
            Assert.False(TagWriter.AddCover(a, Jpg())); // never replaces a picture
            win.Close();
        }
        finally { CoverFinder.Fetch = old; CoverFinder.DeezerMs = 130; CoverFinder.ItunesMs = 3100; Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public async Task NoInternetIsSaidOnce()
    {
        var old = CoverFinder.Fetch;
        try
        {
            CoverFinder.DeezerMs = 0; CoverFinder.ItunesMs = 0; var asked = 0;
            CoverFinder.Fetch = (_, _) => { asked++; throw new System.Net.Http.HttpRequestException("offline"); };
            var (s, win) = Open(); s.ToggleSettings(); s.SettingsTab = "library"; s.Touch(); H.Pump();
            Click(win, "Find missing covers"); await Until(() => !CoversView.Busy(s));
            Assert.Contains(Texts(win), t => t.Contains("can't be reached")); Assert.True(asked < 20, asked + " tries");
            win.Close();
        }
        finally { CoverFinder.Fetch = old; CoverFinder.DeezerMs = 130; CoverFinder.ItunesMs = 3100; }
    }

    // ------------------------------------------------------------ tags by hand

    [AvaloniaFact]
    public async Task EachFileIsEditedAndSavedByItself()
    {
        var dir = H.CopyLib();
        try
        {
            var (s, win) = Open(dir);
            var f = Top(s, "Radiohead").Kids.First(k => k.Name.Contains("In Rainbows")).Files.ToList(); string p0 = f[0].Path, p1 = f[1].Path;
            s.EditTags(f, "In Rainbows"); H.Pump();
            TextBox Box(string n) => (TextBox)Named(win, n);
            void Type(string n, string text) { Box(n).Focus(); Box(n).SelectAll(); if (text.Length > 0) win.KeyTextInput(text); else Box(n).Text = ""; H.Pump(); }
            Assert.Equal(f[0].Title, Box("Title").Text); Assert.True(ShowsText(win, "No changes"));
            var box = Box("Title"); Type("Title", "My own title"); Assert.Same(box, Box("Title")); // typing doesn't draw the page again
            Assert.True(ShowsText(win, "Apply 1 change"));
            Type("Year", "20x7"); Assert.True(ShowsText(win, "Numbers only")); Assert.True(ShowsText(win, "Apply 1 change")); // not counted
            Type("Year", "2008"); Type("Album", ""); Assert.True(ShowsText(win, "Apply 3 changes"));
            Click(win, "Keep the old album"); Assert.Equal("In Rainbows", Box("Album").Text); Assert.True(ShowsText(win, "Apply 2 changes"));
            // drawn again while typing: the focus and the place in the text come back
            Box("Artist").Focus(); H.Pump(); Box("Artist").CaretIndex = 3; s.Touch(); H.Pump(); await Task.Delay(30); H.Pump();
            Assert.True(Box("Artist").IsFocused); Assert.Equal(3, Box("Artist").CaretIndex);
            Click(win, "Next file"); Assert.Equal(1, s.TagPick); Type("Title", "Second"); Assert.True(ShowsText(win, "Apply 3 changes in 2 files"));
            Click(win, "Save this file"); await Until(() => !s.Scanning);
            Assert.Equal("Second", TagWriter.ReadNow(p1)[TagFields.Title]); Assert.NotEqual("My own title", TagWriter.ReadNow(p0)[TagFields.Title]);
            Assert.Equal(1, s.TagPick); Assert.Equal("Second", Box("Title").Text);
            Click(win, "Previous file"); Assert.Equal("My own title", Box("Title").Text);
            Click(win, "Save all changes"); await Until(() => !s.Scanning);
            var now = TagWriter.ReadNow(p0); Assert.Equal(("My own title", "Radiohead", "In Rainbows", "2008"), (now[0], now[1], now[2], now[3]));
            win.Close();
        }
        finally { Directory.Delete(dir, true); }
    }

    [AvaloniaFact]
    public void AboutListsEveryPackage()
    {
        var proj = File.ReadAllText(Path.Combine(H.Repo, "src", "Vinyl", "Vinyl.csproj"));
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(proj, "PackageReference Include=\"([^\"]+)\""))
            Assert.Contains(Packages.All, p => m.Groups[1].Value == p.Id || m.Groups[1].Value.StartsWith(p.Id + "."));
        Assert.All(Packages.All, p => Assert.NotEqual("", Packages.VersionOf(p)));
        var (s, win) = Open();
        s.SettingsTab = "about"; s.GoView("settings"); H.Pump();
        foreach (var p in Packages.All) Assert.Contains(All(win), c => NameOf(c) == "Website of " + p.Name);
        // logo and big name on top; the sound engine is only listed under "Made with"
        Assert.Contains(All(win), c => c is Logo { Width: > 60 }); Assert.True(ShowsText(win, "Vinyl") && ShowsText(win, "Version " + typeof(AppState).Assembly.GetName().Version!.ToString(3)));
        Assert.False(ShowsText(win, "Sound engine")); Assert.False(ShowsText(win, "No sound")); Assert.Equal("LibVLC", Packages.All[0].Name);
        try { Packages.NoSound = true; s.Touch(); H.Pump(); Assert.True(ShowsText(win, "No sound")); } finally { Packages.NoSound = false; }
        win.Close();
    }

    // ------------------------------------------------------------ switching songs while paused, Cover Flow's place

    [Fact]
    public void NextWhilePausedOnlySwitches()
    {
        var lib = Library.Scan(H.TestLib); var e = new SimEngine { RealTime = false }; var p = new Player(e, lib, new LibraryData());
        var al = lib.Albums.First(a => a.Name == "In Rainbows"); var other = lib.Albums.First(a => a.Name == "Mezzanine");
        void Paused(Track t) { Assert.Same(t, p.Cur); Assert.False(p.Playing); Assert.False(e.IsPlaying); Assert.Equal(0, p.Pos); }
        p.PlayScoped(al.Tracks[0]); e.Advance(5); p.Tick(); p.TogglePlay();
        p.Next(); Paused(al.Tracks[1]);
        p.Next(); Paused(al.Tracks[2]);
        p.Prev(); Paused(al.Tracks[1]);
        Assert.Equal(new[] { al.Tracks[0] }, p.Hist.Select(h => h.T)); // the ones passed by were never played
        p.Enqueue(new[] { other.Tracks[2] }, false, "x"); p.Next(); Paused(other.Tracks[2]); Assert.Empty(p.UserQ);
        p.TogglePlay(); Assert.True(p.Playing); Assert.True(e.IsPlaying);
        p.Next(); Assert.True(p.Playing); Assert.True(e.IsPlaying); // playing goes on
        // the last song of an album, paused: the next album waits too
        p.CycleRepeat(); p.CycleRepeat(); p.PlayCtx(al.Name, al.Tracks.ToList(), al.Tracks.Count - 1, false, "album"); var nx = p.NextAlbum()!;
        p.TogglePlay(); p.Next(); Paused(nx.Tracks[0]);
        p.TogglePlay(); p.Next(true); Assert.True(p.Playing); // a song that ends by itself goes on
    }

    [AvaloniaFact]
    public void CoverFlowComesBackWhereItWas()
    {
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        AppState Start() { var x = Boot.Create(new Options { Library = H.TestLib, Home = home, Sim = true, NoScan = true }, new SimEngine { RealTime = false }); x.Immediate = true; return x; }
        try
        {
            var s = Start(); var win = H.Window(s, 1200, 760);
            s.GoView("flow"); CoverFlowView.Go(s, 7); H.Pump(); var at = s.AlbumList()[7]; win.Close();
            s = Start(); Assert.Equal("flow", s.View); Assert.Equal(7, s.Cf); Assert.Equal(at.Name, s.AlbumList()[s.Cf].Name);
            win = H.Window(s, 1200, 760); H.Pump(); Assert.Equal(7, CoverFlowView.Now.Pos, 2); win.Close(); // there at once, without scrolling to it
            s.S.AlbumSort = "title"; s.S.Save(); s = Start(); Assert.Equal(at.Name, s.AlbumList()[s.Cf].Name); // the album, not its number
            s.Swap(Library.Scan(H.TestLib)); Assert.Equal(at.Name, s.AlbumList()[s.Cf].Name);
            s.S.FlowAlbum = "gone"; s.S.Save(); Assert.Equal(0, Start().Cf);
        }
        finally { Directory.Delete(home, true); }
    }

    /// <summary>The backdrop is set before the window is on screen: the cover's colours have to be there anyway.</summary>
    [AvaloniaFact]
    public void BackdropIsThereAfterAStart()
    {
        var lib = Library.Scan(H.TestLib); var pal = Palette.Of(lib.Albums.First(a => a.Name == "Moon Safari").Tracks[0]); Assert.NotNull(pal);
        byte[] Shot(bool fade)
        {
            var a = new Ambient(); a.Show(pal, fade);
            var win = new Window { Width = 200, Height = 200, Content = a }; win.Show(); H.Pump();
            var px = Pixels(win, new PixelRect(20, 20, 160, 160)); win.Close(); return px;
        }
        Assert.True(Diff(Shot(false), Shot(true)) < 1, "the backdrop is missing");
    }
}
