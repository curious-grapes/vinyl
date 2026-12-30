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

/// <summary>The things the redesign added: a history you can clear, a sidebar you can change, moving covers, selection, media keys.</summary>
public class UxTests
{
    static async Task Wait(int ms) { await Task.Delay(ms); H.Pump(); }
    static void Frames(int ms) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { H.Pump(); Thread.Sleep(5); } }

    // ------------------------------------------------------------ history

    [AvaloniaFact]
    public void HistoryClearsAndUndoBringsItBack()
    {
        var (s, win) = Open();
        Click(win, "History");
        var was = s.P.Hist.ToList();
        Assert.NotEmpty(was);
        Click(win, "Clear history");
        Assert.Empty(s.P.Hist);
        Assert.True(ShowsText(win, "Nothing played yet"));
        Assert.Null(TryNamed(win, "Clear history"));
        Assert.Empty(Settings.Load(Path.GetDirectoryName(s.S.FilePath)).History); // gone from disk too
        Click(win, ButtonWithText(win, "Undo"));
        Assert.Equal(was, s.P.Hist);
        win.Close();
    }

    [AvaloniaFact]
    public void HistoryRemovesOneSongAndCanBeTurnedOff()
    {
        var (s, win) = Open();
        Click(win, "History");
        var n = s.P.Hist.Count; var second = s.P.Hist[1].T;
        Click(win, "Remove " + second.Title + " from History");
        Assert.Equal(n - 1, s.P.Hist.Count);
        Assert.NotSame(second, s.P.Hist[1].T);
        var first = s.P.Hist[0].T;
        RightClick(win, "Play " + first.Title + " again");
        ClickMenuItem(win, "Remove from History");
        Assert.NotSame(first, s.P.Hist[0].T);
        Click(win, "More for this panel");
        ClickMenuItem(win, "Remember what I play");
        Assert.False(s.S.KeepHistory);
        Assert.NotNull(s.Menu); // check lists stay open
        Key(win, Avalonia.Input.Key.Escape);
        n = s.P.Hist.Count;
        s.P.Next(); s.P.Next(); H.Pump();
        Assert.Equal(n, s.P.Hist.Count);
        win.Close();
    }

    // ------------------------------------------------------------ sidebar

    [AvaloniaFact]
    public void SidebarRightClickHidesAndAddsPages()
    {
        var (s, win) = Open();
        RightClick(win, "Songs");
        ClickMenuItem(win, "Hide Songs");
        Assert.Null(s.Menu);
        Assert.Null(TryNamed(win, "Songs"));
        RightClick(win, "Albums");
        ClickMenuItem(win, "Recently added");
        ClickMenuItem(win, "Cover Flow"); // still open after the first tick
        Assert.Contains("recent", s.S.Nav); Assert.Contains("flow", s.S.Nav);
        Assert.True(s.Menu!.Items.First(i => i.Text == "Cover Flow").On, "the tick follows");
        Key(win, Avalonia.Input.Key.Escape);
        Click(win, "Recently added"); Assert.Equal("recent", s.View);
        Click(win, "Cover Flow"); Assert.Equal("flow", s.View);
        // and it is saved
        Assert.Equal(s.S.Nav, Settings.Load(Path.GetDirectoryName(s.S.FilePath)).Nav);
        win.Close();
    }

    [AvaloniaFact]
    public void SidebarKeepsAtLeastOnePage()
    {
        var (s, win) = Open();
        foreach (var k in s.S.Nav.ToList()) s.ToggleNav(k);
        Assert.Single(s.S.Nav);
        win.Close();
    }

    [AvaloniaFact]
    public void SidebarPagesDragIntoAnotherOrder()
    {
        var (s, win) = Open();
        Assert.Equal(new[] { "folders", "albums", "songs", "favs" }, s.S.Nav);
        var from = Centre(win, Named(win, "Songs")); var to = Centre(win, Named(win, "Folders")) - new Point(0, 10);
        win.MouseDown(from, MouseButton.Left); H.Pump();
        win.MouseMove(new Point(from.X, (from.Y + to.Y) / 2), RawInputModifiers.LeftMouseButton); H.Pump();
        win.MouseMove(to, RawInputModifiers.LeftMouseButton); H.Pump();
        win.MouseUp(to, MouseButton.Left); H.Pump();
        Assert.Equal(new[] { "songs", "folders", "albums", "favs" }, s.S.Nav);
        Assert.Equal("folders", s.View); // a drag is not a click
        win.Close();
    }

    [AvaloniaFact]
    public void PinAlbumToSidebar()
    {
        var (s, win) = Open();
        Click(win, "Massive Attack");
        RightClick(win, "Blue Lines");
        ClickMenuItem(win, "Pin to sidebar");
        Assert.Single(s.Pinned());
        Click(win, "Songs");
        Click(win, "Blue Lines"); // only the sidebar shows it here
        Assert.Equal("folders", s.View); Assert.Equal("Blue Lines", s.Album?.Name);
        win.Close();
    }

    [AvaloniaFact]
    public void TopLayoutHasTheSameMenu()
    {
        var (s, win) = Open();
        s.S.Layout = "top"; s.Touch(); H.Pump();
        RightClick(win, "Songs");
        ClickMenuItem(win, "Hide Songs");
        Assert.DoesNotContain("songs", s.S.Nav);
        win.Close();
    }

    // ------------------------------------------------------------ back and forward

    [AvaloniaFact]
    public void BackAndForward()
    {
        var (s, win) = Open();
        Click(win, "Massive Attack"); Click(win, "Albums"); Click(win, "Songs");
        Click(win, "Back"); Assert.Equal("albums", s.View);
        Key(win, Avalonia.Input.Key.Left, RawInputModifiers.Alt); Assert.Equal("folders", s.View); Assert.Equal("Massive Attack", s.Sel?.Name);
        Click(win, "Back"); Assert.Equal("Radiohead", s.Sel?.Name);
        Click(win, "Forward"); Click(win, "Forward"); Click(win, "Forward"); Assert.Equal("songs", s.View);
        Assert.False(s.CanForward);
        win.Close();
    }

    // ------------------------------------------------------------ cover flow

    [AvaloniaFact]
    public void CoverFlowMovesSmoothlyAndCoverTurnsOver()
    {
        var (s, win) = Open();
        Click(win, "Albums"); Click(win, "Cover Flow view");
        Frames(700);
        var start = CoverFlowView.Now.Pos;
        // one RunJobs can play many frames, so watch the frames themselves
        var pos = new List<double>(); var turn = new List<double>(); var rebuilt = false;
        CoverFlowView.OnFrame = (p, f) =>
        {
            pos.Add(p); turn.Add(f);
            if (pos.Count == 3 && !rebuilt) { rebuilt = true; Avalonia.Threading.Dispatcher.UIThread.Post(() => s.Touch()); } // a rebuild in the middle must not end the move
        };
        try
        {
            Click(win, "Previous album"); Frames(900);
            Assert.Equal(start - 1, CoverFlowView.Now.Pos, 2);
            Assert.True(rebuilt);
            Assert.True(pos.Count(p => p < start - 0.02 && p > start - 0.98) >= 5, "too few steps: " + string.Join(" ", pos.Take(20).Select(x => x.ToString("0.00"))));
            Assert.True(pos.Zip(pos.Skip(1)).All(z => z.Second <= z.First + 0.001), "went back: " + string.Join(" ", pos.Take(20).Select(x => x.ToString("0.00"))));

            var stage = All(win).First(c => c.GetType().Name == "Stage");
            var mid = stage.TranslatePoint(new Point(stage.Bounds.Width / 2, stage.Bounds.Height * 0.4), win)!.Value;
            turn.Clear();
            ClickAt(win, mid); Frames(900);
            Assert.True(s.CfFlip);
            Assert.Equal(1, CoverFlowView.Now.Flip, 2);
            Assert.True(turn.Count(f => f is > 0.02 and < 0.98) >= 5, "too few turning steps: " + string.Join(" ", turn.Take(20).Select(x => x.ToString("0.00"))));
        }
        finally { CoverFlowView.OnFrame = null; }
        Click(win, "Play " + s.AlbumList()[s.Cf].Tracks[1].Title); // the songs on the back work
        Assert.Same(s.AlbumList()[s.Cf].Tracks[1], s.P.Cur);
        win.Close();
    }

    [AvaloniaFact]
    public void CoverFlowWheelAndDrag()
    {
        var (s, win) = Open();
        s.Cf = 5; Click(win, "Albums"); Click(win, "Cover Flow view");
        var stage = All(win).First(c => c.GetType().Name == "Stage"); var mid = Centre(win, stage) - new Point(0, 60);
        win.MouseWheel(mid, new Vector(0, -1)); win.MouseWheel(mid, new Vector(0, -1)); H.Pump();
        Assert.Equal(7, s.Cf);
        win.MouseDown(mid, MouseButton.Left); H.Pump();
        win.MouseMove(mid + new Point(120, 0), RawInputModifiers.LeftMouseButton); H.Pump();
        win.MouseMove(mid + new Point(300, 0), RawInputModifiers.LeftMouseButton); H.Pump();
        var held = CoverFlowView.Now.Pos;
        Assert.True(held < 6, "the covers follow the pointer: " + held);
        win.MouseUp(mid + new Point(300, 0), MouseButton.Left);
        Frames(900);
        Assert.Equal(s.Cf, CoverFlowView.Now.Pos, 2);
        Assert.False(s.CfFlip);
        win.Close();
    }

    // ------------------------------------------------------------ songs

    [AvaloniaFact]
    public void CtrlAndShiftSelectSongs()
    {
        var (s, win) = Open();
        Click(win, "Songs");
        var rows = s.ListRows(); var cur = s.P.Cur;
        void At(int i, RawInputModifiers m)
        {
            var c = All(win).First(x => x.Classes.Contains("srow") && NameOf(x) == "Play " + rows[i].Title); var p = Centre(win, c);
            win.MouseDown(p, MouseButton.Left, m); win.MouseUp(p, MouseButton.Left, m); H.Pump();
        }
        At(3, RawInputModifiers.Control); At(6, RawInputModifiers.Shift);
        Assert.Equal(4, s.Picked.Count);
        Assert.Same(cur, s.P.Cur); // selecting plays nothing
        var row = All(win).First(x => x.Classes.Contains("srow") && NameOf(x) == "Play " + rows[4].Title);
        Click(win, row, "row", MouseButton.Right);
        Assert.Equal("4 songs selected", s.Menu?.Title);
        var n = s.P.UserQ.Count;
        ClickMenuItem(win, "Add to Up Next");
        Assert.Equal(n + 4, s.P.UserQ.Count);
        Key(win, Avalonia.Input.Key.Escape);
        Assert.Empty(s.Picked);
        win.Close();
    }

    [AvaloniaFact]
    public void DoubleClickSetting()
    {
        var (s, win) = Open();
        s.S.OneClick = false;
        var t = s.Album!.Tracks[0]; var cur = s.P.Cur;
        Click(win, "Play " + t.Title);
        Assert.Same(cur, s.P.Cur); Assert.Contains(t, s.Picked);
        var at = Centre(win, Named(win, "Play " + t.Title));
        for (int i = 0; i < 2; i++) { win.MouseDown(at, MouseButton.Left); win.MouseUp(at, MouseButton.Left); Avalonia.Threading.Dispatcher.UIThread.RunJobs(); }
        Assert.Same(t, s.P.Cur);
        win.Close();
    }

    [AvaloniaFact]
    public void MostPlayedAndRecentLists()
    {
        var (s, win) = Open(lib: H.CopyLib());
        s.P.Data.Plays.Clear();
        s.GoView("most"); H.Pump();
        Assert.True(ShowsText(win, "Nothing played to the end yet"));
        var a = Al(s, "Dummy").Tracks[0]; var b = Al(s, "Dummy").Tracks[1];
        s.P.Data.Plays[a.Key] = 2; s.P.Data.Plays[b.Key] = 5; s.Touch(); H.Pump();
        Assert.Equal(new[] { b, a }, s.ListRows());
        s.GoView("recent"); H.Pump();
        Assert.Equal(200, s.ListRows().Count);
        win.Close();
    }

    // ------------------------------------------------------------ menus, settings

    [AvaloniaFact]
    public void MenuWorksFromTheKeyboardAndOpensSubmenus()
    {
        var (s, win) = Open();
        var t = s.Album!.Tracks[0];
        RightClick(win, "Play " + t.Title);
        Key(win, Avalonia.Input.Key.Down); Key(win, Avalonia.Input.Key.Down); Key(win, Avalonia.Input.Key.Enter);
        Assert.Same(t, s.P.UserQ[0]); // second item: Play next
        Assert.Null(s.Menu);
        string? copied = null; s.Copy = x => copied = x;
        RightClick(win, "Play " + t.Title);
        ClickMenuItem(win, "Copy"); ClickMenuItem(win, "Artist and title");
        Assert.Equal(t.Artist + " - " + t.Title, copied);
        RightClick(win, "Play " + t.Title);
        ClickMenuItem(win, "Song info");
        Assert.True(ShowsText(win, "Format"));
        Key(win, Avalonia.Input.Key.Escape);
        Assert.Null(s.Info);
        win.Close();
    }

    [AvaloniaFact]
    public void EveryAreaHasAMenu()
    {
        var (s, win) = Open();
        foreach (var name in new[] { "Player bar", "Folders", "YT Road Trip", "Air", "Play Nude", "In Rainbows" })
        {
            RightClick(win, name);
            Assert.True(s.Menu != null, "no menu on " + name);
            AssertMenuFits(win, name);
            Key(win, Avalonia.Input.Key.Escape);
            Assert.Null(s.Menu);
        }
        RightClick(win, "Player bar");
        Assert.DoesNotContain(s.Menu!.Items, i => i.Text == "Play next");
        Assert.Contains(s.Menu.Items, i => i.Text.EndsWith("Favourites"));
        win.Close();
    }

    [AvaloniaFact]
    public void EverySettingsTopicOpensAndSwitchesSave()
    {
        var (s, win) = Open(960, 540);
        s.MediaKeysChanged = () => { };
        Click(win, "Settings");
        foreach (var (_, name, _) in SettingsView.Topics) { Click(win, name + " settings"); Assert.Equal(name, SettingsView.Topics.First(x => x.Key == s.SettingsTab).Name); }
        Click(win, "Playback settings");
        Click(win, "Media keys"); Assert.False(s.S.MediaKeys);
        Click(win, ButtonWithText(win, "Double click")); Assert.False(s.S.OneClick);
        Click(win, "What a click plays"); ClickMenuItem(win, "Artist"); Assert.Equal("artist", s.P.Scope);
        Click(win, "Sidebar settings");
        Click(win, "Show Most played"); Assert.Contains("most", s.S.Nav);
        Click(win, "Move Songs up"); Assert.True(s.S.Nav.IndexOf("songs") < s.S.Nav.IndexOf("albums"));
        Click(win, "Appearance settings");
        Click(win, ButtonWithText(win, "My own")); Click(win, "Violet"); Assert.Equal("#AE9BEA", s.S.Accent);
        Click(win, "History settings");
        Click(win, "Clear history"); Assert.Empty(s.P.Hist);
        var back = Settings.Load(Path.GetDirectoryName(s.S.FilePath));
        Assert.False(back.MediaKeys); Assert.False(back.OneClick); Assert.Equal("#AE9BEA", back.Accent);
        win.Close();
        AccentService.Set(s, "cover");
    }

    [Fact]
    public void OldSettingsFileMovesOver()
    {
        var dir = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "settings.json"), """{"LibraryPath":"C:\\M","Accent":"#F2A93B","Volume":33,"ColOrder":["time","artist","album","genre","format","fav","plays"]}""");
        var s = Settings.Load(dir);
        Assert.Equal(("cover", 33, "C:\\M"), (s.Accent, s.Volume, s.LibraryPath));
        Assert.Equal("time", s.ColOrder[^1]);
        Assert.Equal(Settings.DefaultNav, s.Nav);
        File.WriteAllText(Path.Combine(dir, "settings.json"), """{"Version":2,"Accent":"#F2A93B","Nav":[]}""");
        s = Settings.Load(dir);
        Assert.Equal("#F2A93B", s.Accent); // chosen on purpose after the move
        Assert.NotEmpty(s.Nav);
    }

    // ------------------------------------------------------------ media keys, look

    /// <summary>Buttons change colour under the mouse: the window's own, grey ones, the accent one and the sidebar.</summary>
    [AvaloniaTheory, InlineData("dark"), InlineData("light")]
    public void ButtonsReactToTheMouse(string theme)
    {
        var (s, win) = Open();
        try
        {
            s.SetTheme(theme); s.Touch(); H.Pump();
            (string Back, string Text) Look(Button b)
            {
                var p = b.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().First();
                return (p.Background + "", p.Foreground + "");
            }
            foreach (var name in new[] { "Minimize window", "Maximize window", "Close window", "Settings", "Albums", "Pause", "Shuffle In Rainbows" })
            {
                var b = win.GetVisualDescendants().OfType<Button>().First(x => NameOf(x) == name);
                win.MouseMove(new Point(1, win.Height - 1), RawInputModifiers.None); H.Pump(); var before = Look(b);
                win.MouseMove(b.TranslatePoint(new Point(b.Bounds.Width / 2, b.Bounds.Height / 2), win)!.Value, RawInputModifiers.None); H.Pump(); var over = Look(b);
                Assert.True(before.Back != over.Back, name + " looks the same under the mouse");
                if (name == "Close window") Assert.Equal("#ffc42b1c", over.Back);
                win.MouseMove(new Point(1, win.Height - 1), RawInputModifiers.None); H.Pump(); Assert.Equal(before, Look(b));
            }
        }
        finally { ThemeService.Apply("dark"); win.Close(); }
    }

    /// <summary>The line in a Windows media flyout moves the song, playing or paused. tools/media_check.ps1 does it through Windows itself.</summary>
    [AvaloniaFact]
    public void MediaFlyoutLineMovesTheSong()
    {
        var (s, win) = Open();
        s.P.Play(); var cur = s.P.Cur!;
        MediaControls.MoveTo(s, 60); Assert.Equal(60, s.P.Pos, 1); Assert.True(s.P.Playing);
        s.P.Pause(); MediaControls.MoveTo(s, 20); Assert.Equal(20, s.P.Pos, 1); Assert.False(s.P.Playing);
        MediaControls.MoveTo(s, cur.Seconds + 50); Assert.Same(cur, s.P.Cur); Assert.InRange(s.P.Pos, cur.Seconds - 1, cur.Seconds);
        MediaControls.MoveTo(s, -5); Assert.Equal(0, s.P.Pos);
        s.S.MediaKeys = false; MediaControls.MoveTo(s, 30); Assert.Equal(0, s.P.Pos);
        win.Close();
    }

    [AvaloniaFact]
    public void MediaButtonsDriveThePlayer()
    {
        var (s, win) = Open();
        MediaControls.Press(s, 1); Assert.False(s.P.Playing);
        MediaControls.Press(s, 1); Assert.False(s.P.Playing); // pause twice stays paused
        MediaControls.Press(s, 0); Assert.True(s.P.Playing);
        var next = s.P.UserQ[0];
        MediaControls.Press(s, 6); Assert.Same(next, s.P.Cur);
        MediaControls.Press(s, 7); Assert.NotSame(next, s.P.Cur);
        MediaControls.Press(s, 2); Assert.False(s.P.Playing); Assert.Equal(0, s.P.Pos);
        // without the Windows service the window takes the keys itself
        Key(win, Avalonia.Input.Key.MediaPlayPause); Assert.True(s.P.Playing);
        win.Close();
    }

    [AvaloniaFact]
    public void ColoursFollowTheCoverAndStayReadable()
    {
        var (s, win) = Open();
        var seen = new HashSet<string>();
        foreach (var al in s.Lib.Albums)
        {
            var p = Palette.Of(al.Tracks[0])!;
            seen.Add(p.Accent);
            Assert.True(p.Base.ToHsl().L < 0.33, al.Name + " backdrop too bright");
            s.P.PlayCtx(al.Name, al.Tracks.ToList(), 0); H.Pump();
            Assert.Equal(p.Accent, C.Accent, ignoreCase: true);
        }
        Assert.True(seen.Count > 8);
        win.Close();
    }

    // ------------------------------------------------------------ tray and banner

    [AvaloniaFact]
    public void TrayClickShowsTheWindowAtOnceAndSecondClickSkips()
    {
        var (s, win) = Open();
        s.S.MinimizeToTray = true;
        var tray = new Tray(s, win, native: false);
        tray.HideToTray(); H.Pump();
        Assert.False(win.IsVisible);
        var cur = s.P.Cur;
        tray.Click();
        Assert.True(win.IsVisible); // no waiting for a possible second click
        Assert.Same(cur, s.P.Cur);
        tray.Click();
        Assert.NotSame(cur, s.P.Cur);
        win.Close();
    }

    [AvaloniaFact]
    public async Task BannerLeavesWhenThePointerReachesIt()
    {
        var (s, win) = Open();
        PixelPoint? at = new PixelPoint(300, 900);
        var b = new BannerWindow(s, win) { PointerAt = () => at };
        b.Flash(); await Wait(300);
        Assert.True(b.IsVisible);
        at = new PixelPoint(300, 20); await Wait(400); // well before its three seconds
        Assert.False(b.IsVisible);
        b.Flash(); await Wait(60);
        Assert.False(b.IsVisible); // the pointer is still there: doesn't come up under it
        at = new PixelPoint(300, 900); b.Flash(); await Wait(100);
        Assert.True(b.IsVisible);
        b.Close(); win.Close();
    }
}
