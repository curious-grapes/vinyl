using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Tmds.DBus.Protocol;
using Vinyl.UI;
using Vinyl.UI.Views;
using Xunit;

namespace Vinyl.Tests;

/// <summary>What Vinyl does in its own way on Linux, as far as it can be tried on any system.</summary>
public class LinuxTests
{
    [AvaloniaFact]
    public void MiniPlayerIsMovedByHoldingItAnywhereButOnAButton()
    {
        var was = MiniView.MoveWindow; var moves = 0;
        try
        {
            MiniView.MoveWindow = (_, _, _) => moves++;
            var s = H.State(); s.Immediate = true; var win = H.Window(s, 1200, 760);
            s.ToMini(); H.Pump();
            void Press(Point p) { win.MouseDown(p, MouseButton.Left); win.MouseUp(p, MouseButton.Left); H.Pump(); }
            Press(new Point(win.Width / 2, win.Height * 0.4)); Assert.Equal(1, moves);
            Press(new Point(60, 200)); Assert.Equal(2, moves);
            foreach (var c in win.GetVisualDescendants().OfType<Control>().Where(c => c is Button or RangeBar && c.IsEffectivelyVisible).ToList())
            {
                if (c.GetVisualRoot() == null || !s.Mini) continue; // an earlier press changed the page
                var at = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win)!.Value;
                win.MouseDown(at, MouseButton.Left); Assert.Equal(2, moves);
                win.MouseMove(new Point(-50, -50)); win.MouseUp(new Point(-50, -50), MouseButton.Left); H.Pump(); // let go elsewhere: no click
            }
            win.Close();
        }
        finally { MiniView.MoveWindow = was; }
    }

    [AvaloniaFact]
    public void BannerLeavesWhenThePointerReachesIt()
    {
        var s = H.State(); s.Immediate = true; var win = H.Window(s, 1200, 760);
        var b = new BannerWindow(s, win, feels: true) { PointerAt = () => null }; // as on Wayland: nobody says where the pointer is
        b.Flash(); H.Pump();
        Assert.True(b.IsVisible); Assert.False(b.Leaving);
        b.MouseMove(new Point(300, 40)); H.Pump();
        Assert.True(b.Leaving || !b.IsVisible);
        b.Close(); win.Close();
    }

    [AvaloniaFact]
    public void WithoutATrayTheWindowIsMinimizedInsteadOfHidden()
    {
        var s = H.State(); s.Immediate = true; var win = H.Window(s, 1200, 760);
        var none = new Tray(s, win, native: false) { HasTray = () => false };
        none.HideToTray(); H.Pump();
        Assert.True(win.IsVisible); Assert.Equal(WindowState.Minimized, win.WindowState);
        none.ShowWindow(); H.Pump(); Assert.Equal(WindowState.Normal, win.WindowState);
        none.Dispose();
        var tray = new Tray(s, win, native: false) { HasTray = () => true };
        tray.HideToTray(); H.Pump(); Assert.False(win.IsVisible);
        tray.ShowWindow(); H.Pump(); Assert.True(win.IsVisible);
        tray.Dispose(); win.Close();
    }
}

/// <summary>Media keys on Linux: what the desktop is told and what it may ask for. The bus itself is left out here.</summary>
public class MprisTests
{
    const string Player = "org.mpris.MediaPlayer2.Player";

    static (AppState S, Mpris M, List<Dictionary<string, VariantValue>> News, List<long> Jumps) Make()
    {
        var s = H.State(); var news = new List<Dictionary<string, VariantValue>>(); var jumps = new List<long>();
        var m = new Mpris(s, () => { }, () => { }) { NewValues = news.Add, Seeked = jumps.Add };
        return (s, m, news, jumps);
    }

    [AvaloniaFact]
    public void ButtonsAndSlidersOfTheDesktopDriveThePlayer()
    {
        var (s, m, _, _) = Make(); var p = s.P;
        p.ClearUser(); p.Pause();
        Assert.True(m.Press("PlayPause")); Assert.True(p.Playing);
        m.Press("Play"); Assert.True(p.Playing); m.Press("Pause"); m.Press("Pause"); Assert.False(p.Playing);
        var first = p.Cur!; m.Press("Next"); Assert.NotSame(first, p.Cur); m.Press("Previous"); Assert.Same(first, p.Cur);
        var id = m.Values(Player)!["Metadata"].GetDictionary<string, VariantValue>()["mpris:trackid"].GetObjectPath().ToString()!;
        m.Press("SetPosition", 20_000_000, id); Assert.Equal(20, p.Pos, 1);
        m.Press("SetPosition", 30_000_000, "/another/song"); Assert.Equal(20, p.Pos, 1); // meant for the song before
        m.Press("Seek", -5_000_000); Assert.Equal(15, p.Pos, 1);
        m.Press("Seek", -90_000_000); Assert.Equal(0, p.Pos, 1);
        m.Press("Seek", (long)(first.Seconds + 5) * 1_000_000); Assert.NotSame(first, p.Cur);
        m.Press("Play"); m.Press("Stop"); Assert.False(p.Playing); Assert.Equal(0, p.Pos);
        Assert.False(m.Press("Explode"));
        Assert.True(m.Change("Volume", 0.35)); Assert.Equal(35, p.Volume);
        m.Change("Volume", 7.0); Assert.Equal(100, p.Volume);
        foreach (var (word, repeat) in new[] { ("Track", "one"), ("None", "off"), ("Playlist", "all"), ("Nonsense", "all") }) { m.Change("LoopStatus", word); Assert.Equal(repeat, p.Repeat); }
        m.Change("Shuffle", true); Assert.True(p.Shuffle); m.Change("Shuffle", true); Assert.True(p.Shuffle); m.Change("Shuffle", false); Assert.False(p.Shuffle);
        Assert.False(m.Change("Metadata", "x"));
        m.Dispose();
    }

    [AvaloniaFact]
    public void DesktopIsToldWhatPlaysAndOnlyWhatIsNew()
    {
        var (s, m, news, jumps) = Make(); var p = s.P;
        p.Pause(); news.Clear(); jumps.Clear();
        p.Play(); Assert.Equal("Playing", Assert.Single(news)["PlaybackStatus"].GetString()); Assert.Single(news[0]);
        news.Clear(); p.SetVolume(41); Assert.Equal(0.41, Assert.Single(news)["Volume"].GetDouble(), 3);
        news.Clear(); p.Next();
        var song = news.First(n => n.ContainsKey("Metadata"))["Metadata"].GetDictionary<string, VariantValue>();
        Assert.Equal(p.Cur!.Title, song["xesam:title"].GetString()); Assert.Equal((long)(p.Cur.Seconds * 1e6), song["mpris:length"].GetInt64());
        Assert.Equal(p.Cur.Artist, song["xesam:artist"].GetArray<string>()[0]);
        jumps.Clear(); p.Seek(33); Assert.Equal(33_000_000, Assert.Single(jumps));
        s.FirePos(); Assert.Single(jumps);
        news.Clear(); m.Dispose(); p.TogglePlay(); Assert.Empty(news);
    }

    [AvaloniaFact]
    public async Task CoverIsGivenAsAFile()
    {
        var (s, m, _, _) = Make();
        var t = s.P.Lib.Tracks.First(x => Covers.Bytes(x) is { Length: > 4 });
        s.P.PlayCtx("x", new() { t }, 0);
        string? url = null;
        for (int i = 0; i < 100 && url == null; i++)
        {
            await Task.Delay(30); H.Pump();
            if (m.Values(Player)!["Metadata"].GetDictionary<string, VariantValue>().TryGetValue("mpris:artUrl", out var v)) url = v.GetString();
        }
        Assert.StartsWith("file://", url);
        var file = new Uri(url!).LocalPath; Assert.Equal(Covers.Bytes(t), File.ReadAllBytes(file));
        m.Dispose(); Assert.False(File.Exists(file));
    }
}
