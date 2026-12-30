using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI;
using Xunit;

namespace Vinyl.Tests;

/// <summary>Drives the real window like a user (pointer and keys through the headless platform).</summary>
public class FlowTests
{
    // ------------------------------------------------------------ helpers

    internal static string? NameOf(Control c) => Avalonia.Automation.AutomationProperties.GetName(c);

    internal static IEnumerable<Control> All(Window win) => win.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible);

    internal static Control? TryNamed(Window win, string name) => All(win).FirstOrDefault(c => NameOf(c) == name);

    internal static Control Named(Window win, string name)
        => TryNamed(win, name) ?? throw new Xunit.Sdk.XunitException("Error: no visible control named '" + name + "'. Named: " +
            string.Join(" | ", All(win).Select(NameOf).Where(n => !string.IsNullOrEmpty(n)).Distinct().Take(80)));

    internal static IEnumerable<string> Texts(Control root) => root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)
        .Select(t => t.Text ?? (t.Inlines != null ? string.Concat(t.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : "") ?? "");

    internal static bool ShowsText(Window win, string text) => Texts(win).Any(t => t == text);

    /// <summary>The button whose visible text is exactly this.</summary>
    internal static Button ButtonWithText(Window win, string text)
        => All(win).OfType<Button>().FirstOrDefault(b => Texts(b).Any(t => t == text))
           ?? throw new Xunit.Sdk.XunitException("Error: no button with text '" + text + "'");

    internal static Point Centre(Window win, Control c)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), win);
        Assert.True(p.HasValue, "control not in window");
        return p!.Value;
    }

    /// <summary>Checks that a pointer at pt would reach c (not covered, not off-screen).</summary>
    internal static void AssertReachable(Window win, Control c, Point pt, string what)
    {
        Assert.True(pt.X >= 0 && pt.Y >= 0 && pt.X < win.Bounds.Width && pt.Y < win.Bounds.Height, what + " is outside the window at " + pt);
        var hit = win.InputHitTest(pt) as Visual;
        Assert.True(hit != null && (hit == c || c.IsVisualAncestorOf(hit)), what + " is covered at " + pt + " by " + hit?.GetType().Name + " '" + (hit is Control hc ? NameOf(hc) : "") + "'");
    }

    internal static void Click(Window win, Control c, string? what = null, MouseButton button = MouseButton.Left)
    {
        c.BringIntoView(); H.Pump();
        var pt = Centre(win, c);
        AssertReachable(win, c, pt, what ?? NameOf(c) ?? c.GetType().Name);
        ClickAt(win, pt, button);
    }

    internal static void ClickAt(Window win, Point pt, MouseButton button = MouseButton.Left)
    {
        try
        {
            win.MouseMove(pt, RawInputModifiers.None);
            win.MouseDown(pt, button, RawInputModifiers.None);
            win.MouseUp(pt, button, RawInputModifiers.None);
            H.Pump();
        }
        catch (Exception e) when (e is not Xunit.Sdk.XunitException) { throw new Xunit.Sdk.XunitException("Error: app threw " + e.GetType().Name + ": " + e.Message.Replace("\n", " "), e); }
    }

    internal static void Click(Window win, string name) => Click(win, Named(win, name), name);
    internal static void RightClick(Window win, string name) => Click(win, Named(win, name), name, MouseButton.Right);

    internal static void Key(Window win, Key k, RawInputModifiers m = RawInputModifiers.None)
    {
        win.KeyPress(k, m); win.KeyRelease(k, m); H.Pump();
    }

    internal static Point AtFraction(Window win, Control c, double fx)
    {
        var p = c.TranslatePoint(new Point(c.Bounds.Width * fx, c.Bounds.Height / 2), win);
        return p!.Value;
    }

    internal static (AppState s, Window win) Open(double w = 1440, double h = 900, string? lib = null)
    {
        var s = H.State(lib: lib);
        var win = H.Window(s, w, h);
        return (s, win);
    }

    internal static Album Al(AppState s, string n) => s.Lib.Albums.First(a => a.Name == n);
    internal static FolderNode Top(AppState s, string n) => s.Lib.Top.First(f => f.Name == n);

    internal static void ClickMenuItem(Window win, string text)
    {
        var card = All(win).OfType<Border>().LastOrDefault(b => b.Width == 250);
        Assert.NotNull(card);
        var b = card!.GetVisualDescendants().OfType<Button>().FirstOrDefault(x => Texts(x).Any(t => t == text))
            ?? throw new Xunit.Sdk.XunitException("Error: menu has no item '" + text + "': " + string.Join(", ", Texts(card)));
        Click(win, b, "menu item " + text);
    }

    // ------------------------------------------------------------ navigation

    [AvaloniaFact]
    public void SidebarNavigatesToEveryViewAndBack()
    {
        var (s, win) = Open();
        foreach (var (label, view, heading) in new[] { ("Albums", "albums", "Albums"), ("Songs", "songs", "Songs"), ("Favourites", "favs", "Favourites"), ("Folders", "folders", "Folders") })
        {
            Click(win, label);
            Assert.Equal(view, s.View);
            Assert.True(ShowsText(win, heading), "heading " + heading + " not shown");
        }
        win.Close();
    }

    [AvaloniaFact]
    public void SettingsGearTogglesAndReturnsToPreviousView()
    {
        var (s, win) = Open();
        Click(win, "Albums");
        Click(win, "Settings");
        Assert.Equal("settings", s.View);
        Assert.True(ShowsText(win, "Settings"));
        Click(win, "Settings");
        Assert.Equal("albums", s.View);
        win.Close();
    }

    [AvaloniaFact]
    public void ColumnsTreeSwitch()
    {
        var (s, win) = Open();
        Click(win, "Tree");
        Assert.Equal("tree", s.S.FolderMode);
        Assert.NotNull(TryNamed(win, "Radiohead, expanded"));
        // tree: collapse Radiohead, open Live recordings, pick a nested folder
        Click(win, "Live recordings, collapsed");
        Assert.Equal("Live recordings", s.Sel?.Name);
        Click(win, "Radiohead, collapsed");
        Assert.Equal(1, s.FPath.Count);
        Click(win, "Columns");
        Assert.Equal("columns", s.S.FolderMode);
        Assert.Null(TryNamed(win, "Radiohead, expanded"));
        win.Close();
    }

    [AvaloniaFact]
    public void GridCoverFlowSwitch()
    {
        var (s, win) = Open();
        Click(win, "Albums");
        Click(win, "Cover Flow view");
        Assert.Equal("flow", s.View);
        Click(win, "Songs");
        Click(win, "Albums");
        Assert.Equal("flow", s.View); // the album layout is remembered
        Click(win, "Grid");
        Assert.Equal("albums", s.View);
        win.Close();
    }

    // ------------------------------------------------------------ folders

    [AvaloniaFact]
    public void PickFolderAlbumAndTrack()
    {
        var (s, win) = Open();
        Click(win, "Massive Attack");
        Assert.Equal("Massive Attack", s.Sel?.Name);
        Assert.Equal("Mezzanine", s.Album?.Name); // latest album
        Click(win, "Blue Lines");
        Assert.Equal("Blue Lines", s.Album?.Name);
        var t = Al(s, "Blue Lines").Tracks[1];
        Click(win, "Play " + t.Title);
        Assert.Same(t, s.P.Cur);
        Assert.True(s.P.Playing);
        Assert.Equal("Blue Lines", s.P.Ctx.Name);
        // playing row highlighted
        var btn = Named(win, "Play " + t.Title);
        var row = btn.GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("trow"));
        Assert.Equal(Color.Parse(C.Accent), ((btn as Button)!.Foreground as ISolidColorBrush)?.Color);
        // footer
        Assert.True(ShowsText(win, t.Title));
        Assert.True(ShowsText(win, "Massive Attack"));
        win.Close();
    }

    [AvaloniaFact]
    public void OtherFolderDrillDownAndBreadcrumbs()
    {
        var (s, win) = Open();
        Click(win, "Live recordings");
        Assert.Equal("Live recordings", s.Sel?.Name);
        Assert.Empty(s.FPath);
        Assert.Null(TryNamed(win, "Folder path"));
        Click(win, "Open Radiohead");
        Assert.Single(s.FPath);
        Assert.NotNull(TryNamed(win, "Folder path"));
        Click(win, "Open 2008 — Victoria Park");
        Click(win, "Open CD2");
        Assert.Equal(3, s.FPath.Count);
        var node = s.Node;
        Assert.Equal("CD2", node.Name);
        var t = node.Files.OrderBy(f => f.FileName, StringComparer.CurrentCultureIgnoreCase).First();
        Click(win, "Play " + t.Title);
        Assert.Same(t, s.P.Cur);
        Assert.Equal(node.Files.Count, s.P.Ctx.Refs.Count);
        // breadcrumbs back up
        var crumbs = Named(win, "Folder path");
        Click(win, crumbs.GetVisualDescendants().OfType<Button>().First(b => Texts(b).Contains("Radiohead")), "crumb Radiohead");
        Assert.Single(s.FPath);
        crumbs = Named(win, "Folder path");
        Click(win, crumbs.GetVisualDescendants().OfType<Button>().First(b => Texts(b).Contains("Live recordings")), "crumb Live recordings");
        Assert.Empty(s.FPath);
        win.Close();
    }

    [AvaloniaFact]
    public void PlaylistFolderPlaysInSavedOrder()
    {
        var (s, win) = Open();
        Click(win, "YT Chill Mix");
        var mix = Top(s, "YT Chill Mix");
        Click(win, "Sort playlist"); Click(win, "Saved order");
        Click(win, "Play");
        Assert.Same(mix.Files[0], s.P.Cur);
        Assert.Equal(mix.Files.Select(f => f.Path), s.P.Ctx.Refs.Select(f => f.Path));
        Assert.StartsWith("Massive Attack - Teardrop", s.P.Cur!.FileName);
        // rows in the pane follow the saved order
        var queuePanel = Named(win, "Close queue").GetVisualAncestors().OfType<DockPanel>().First();
        var rows = All(win).Where(c => c is Button && !queuePanel.IsVisualAncestorOf(c) && c.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("trow")) && NameOf(c) is { } n && n.StartsWith("Play ") && mix.Files.Any(f => "Play " + f.Title == n)).Select(NameOf).ToList();
        var want = mix.Files.Select(f => "Play " + f.Title).ToList();
        Assert.True(want.SequenceEqual(rows), "Error rows: " + string.Join(" | ", rows) + " Error want: " + string.Join(" | ", want));
        // after the songs you added, it goes on in saved order
        Click(win, "Clear the songs you added");
        Click(win, "Next");
        Assert.Same(mix.Files[1], s.P.Cur);
        win.Close();
    }

    // ------------------------------------------------------------ footer

    [AvaloniaFact]
    public void FooterTransportButtons()
    {
        var (s, win) = Open();
        var ir = Al(s, "In Rainbows");
        Assert.True(s.P.Playing);
        Click(win, "Pause");
        Assert.False(s.P.Playing);
        Assert.NotNull(TryNamed(win, "Play"));
        Click(win, (Control)All(win).First(c => NameOf(c) == "Play" && c.FindAncestorOfType<Border>() is { } && Centre(win, c).Y > 800), "footer Play");
        Assert.True(s.P.Playing);

        var uq0 = s.P.UserQ[0];
        Click(win, "Next");
        Assert.Same(uq0, s.P.Cur); // songs you added go first
        Assert.Single(s.P.UserQ);
        Click(win, "Previous");
        Assert.Same(ir.Tracks[2], s.P.Cur); // back in the album, before Weird Fishes

        Click(win, "Shuffle");
        Assert.True(s.P.Shuffle);
        Assert.NotNull(s.P.Order);
        Click(win, "Shuffle");
        Assert.False(s.P.Shuffle);

        Assert.Equal("all", s.P.Repeat);
        Click(win, "Repeat: all"); Assert.Equal("one", s.P.Repeat);
        Click(win, "Repeat: one"); Assert.Equal("off", s.P.Repeat);
        Click(win, "Repeat: off"); Assert.Equal("all", s.P.Repeat);

        Assert.Equal("album", s.P.Scope);
        Click(win, "Play scope: Album"); Assert.Equal("artist", s.P.Scope); Assert.Equal("Radiohead", s.P.Ctx.Name);
        Click(win, "Play scope: Artist"); Assert.Equal("all", s.P.Scope); Assert.Equal("All music", s.P.Ctx.Name);
        Click(win, "Play scope: All"); Assert.Equal("song", s.P.Scope); Assert.Single(s.P.Ctx.Refs);
        Click(win, "Play scope: Song"); Assert.Equal("album", s.P.Scope); Assert.Equal("In Rainbows", s.P.Ctx.Name);
        win.Close();
    }

    [AvaloniaFact]
    public void VolumeClickSetsVolume()
    {
        var (s, win) = Open();
        var bar = Named(win, "Volume");
        var pt = AtFraction(win, bar, 0.25);
        AssertReachable(win, bar, pt, "volume bar");
        ClickAt(win, pt);
        Assert.InRange(s.P.Volume, 22, 28);
        win.Close();
    }

    [AvaloniaFact]
    public void VolumeDragFollowsPointer()
    {
        var (s, win) = Open();
        var bar = Named(win, "Volume");
        var a = AtFraction(win, bar, 0.2); var b = AtFraction(win, bar, 0.8);
        win.MouseMove(a, RawInputModifiers.None);
        win.MouseDown(a, MouseButton.Left, RawInputModifiers.None); H.Pump();
        win.MouseMove(new Point((a.X + b.X) / 2, a.Y), RawInputModifiers.LeftMouseButton); H.Pump();
        win.MouseMove(b, RawInputModifiers.LeftMouseButton); H.Pump();
        win.MouseUp(b, MouseButton.Left, RawInputModifiers.None); H.Pump();
        Assert.True(s.P.Volume is >= 75 and <= 85, "Error: volume after dragging from 20% to 80%: " + s.P.Volume);
        win.Close();
    }

    [AvaloniaFact]
    public void SeekBarClickSeeks()
    {
        var (s, win) = Open();
        var bar = Named(win, "Seek");
        var pt = AtFraction(win, bar, 0.5);
        AssertReachable(win, bar, pt, "seek bar");
        ClickAt(win, pt);
        var len = s.P.Cur!.Seconds;
        Assert.InRange(s.P.Pos, len * 0.45, len * 0.55);
        win.Close();
    }

    [AvaloniaFact]
    public void HeartInFooterAndRows()
    {
        var (s, win) = Open();
        var cur = s.P.Cur!;
        Assert.True(s.P.IsFav(cur));
        Click(win, "Remove from Favourites");
        Assert.False(s.P.IsFav(cur));
        Assert.NotNull(TryNamed(win, "Add to Favourites"));
        Assert.NotNull(TryNamed(win, "Add " + cur.Title + " to Favourites")); // the row follows
        Click(win, "Add to Favourites");
        Assert.True(s.P.IsFav(cur));

        var t0 = Al(s, "In Rainbows").Tracks[0];
        Click(win, "Add " + t0.Title + " to Favourites");
        Assert.True(s.P.IsFav(t0));
        Click(win, "Remove " + t0.Title + " from Favourites");
        Assert.False(s.P.IsFav(t0));
        win.Close();
    }

    [AvaloniaFact]
    public void FavouritesUnheartHoldsUntilRevisit()
    {
        var (s, win) = Open();
        Click(win, "Favourites");
        var t = Al(s, "Mezzanine").Tracks[2];
        Click(win, "Remove " + t.Title + " from Favourites");
        Assert.False(s.P.IsFav(t));
        Assert.Contains(All(win), c => c.Classes.Contains("srow") && NameOf(c) == "Play " + t.Title); // still listed
        Assert.NotNull(TryNamed(win, "Add " + t.Title + " to Favourites"));
        Click(win, "Songs");
        Click(win, "Favourites");
        Assert.DoesNotContain(All(win), c => c.Classes.Contains("srow") && NameOf(c) == "Play " + t.Title);
        win.Close();
    }

    // ------------------------------------------------------------ menus

    [AvaloniaFact]
    public void FolderMenuPlayNext()
    {
        var (s, win) = Open();
        RightClick(win, "Massive Attack");
        Assert.NotNull(s.Menu);
        Assert.Equal("Massive Attack", s.Menu!.Title);
        ClickMenuItem(win, "Play next");
        Assert.Null(s.Menu);
        var all = Top(s, "Massive Attack").AllList();
        Assert.Equal(all, s.P.UserQ.Take(all.Count));
        Assert.Equal("Playing next", s.Toast?.Title);
        Assert.True(ShowsText(win, "Playing next"));
        win.Close();
    }

    [AvaloniaFact]
    public void AlbumMenuAddToUpNextDedupes()
    {
        var (s, win) = Open();
        Click(win, "Massive Attack");
        RightClick(win, "Mezzanine");
        Assert.Equal("Mezzanine", s.Menu?.Title);
        ClickMenuItem(win, "Add to Up Next");
        var mez = Al(s, "Mezzanine");
        Assert.Equal("Added to Up Next", s.Toast?.Title);
        Assert.EndsWith("· 1 already there", s.Toast!.Body);
        Assert.Equal(2 + mez.Tracks.Count - 1, s.P.UserQ.Count);
        RightClick(win, "Mezzanine");
        ClickMenuItem(win, "Add to Up Next");
        Assert.Equal("Already in Up Next", s.Toast?.Title);
        win.Close();
    }

    [AvaloniaFact]
    public void SongMenuPlayNowAndAdd()
    {
        var (s, win) = Open();
        var t = Al(s, "In Rainbows").Tracks[6];
        var row = Named(win, "Play " + t.Title).GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("trow"));
        Click(win, row, "song row", MouseButton.Right);
        Assert.Equal(t.Title, s.Menu?.Title);
        ClickMenuItem(win, "Add to Up Next");
        Assert.Same(t, s.P.UserQ[^1]);
        Click(win, row = Named(win, "Play " + t.Title).GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("trow")), "song row", MouseButton.Right);
        ClickMenuItem(win, "Play");
        Assert.Same(t, s.P.Cur);
        win.Close();
    }

    [AvaloniaFact]
    public void EscapeClosesMenu()
    {
        var (s, win) = Open();
        RightClick(win, "Radiohead");
        Assert.NotNull(s.Menu);
        Key(win, Avalonia.Input.Key.Escape);
        Assert.Null(s.Menu);
        Assert.False(ShowsText(win, "Folder type"));
        win.Close();
    }

    [AvaloniaFact]
    public void ClickOutsideClosesMenu()
    {
        var (s, win) = Open();
        RightClick(win, "Radiohead");
        Assert.NotNull(s.Menu);
        ClickAt(win, new Point(win.Bounds.Width - 30, 30));
        Assert.Null(s.Menu);
        win.Close();
    }

    // ------------------------------------------------------------ queue panel

    [AvaloniaFact]
    public void QueuePanelOpenCloseTabsAndRows()
    {
        var (s, win) = Open();
        Assert.True(s.ShowQueue); // docked at 1440
        Click(win, "Close queue");
        Assert.False(s.ShowQueue);
        Click(win, "Up next and history");
        Assert.True(s.ShowQueue);

        Click(win, "History");
        Assert.Equal("history", s.Tab);
        var h0 = s.P.Hist[0].T;
        Click(win, "Play " + h0.Title + " again");
        Assert.Same(h0, s.P.Cur);
        Click(win, "Up Next");
        Assert.Equal("next", s.Tab);

        var uq = s.P.UserQ.ToList();
        Click(win, "Play " + uq[1].Title);
        Assert.Same(uq[1], s.P.Cur);
        Assert.DoesNotContain(uq[1], s.P.UserQ);
        Click(win, "Remove " + uq[0].Title + " from Up Next");
        Assert.Empty(s.P.UserQ);

        s.P.Enqueue(Al(s, "Dummy").Tracks.Take(3), false, "x"); H.Pump();
        Click(win, "Clear the songs you added");
        Assert.Empty(s.P.UserQ);
        win.Close();
    }

    [AvaloniaFact]
    public void QueueContextRowPlays()
    {
        var (s, win) = Open();
        var ir = Al(s, "In Rainbows");
        var panel = Named(win, "Close queue").GetVisualAncestors().OfType<DockPanel>().First();
        var t = ir.Tracks[6];
        var row = panel.GetVisualDescendants().OfType<Control>().First(c => c.IsEffectivelyVisible && NameOf(c) == "Play " + t.Title);
        Click(win, row, "queue row " + t.Title);
        Assert.Same(t, s.P.Cur);
        Assert.Equal(6, s.P.Ci);
        Assert.Equal(2, s.P.UserQ.Count); // songs you added stay
        win.Close();
    }

    // ------------------------------------------------------------ search

    [AvaloniaFact]
    public void SearchKeepsFocusWhileTyping()
    {
        var (s, win) = Open();
        var box = All(win).OfType<TextBox>().First(t => t.Classes.Contains("search"));
        Click(win, box, "search box");
        Assert.True(box.IsFocused, "search box not focused after click");
        foreach (var ch in "fish")
        {
            win.KeyTextInput(ch.ToString()); H.Pump();
            box = All(win).OfType<TextBox>().First(t => t.Classes.Contains("search"));
            Assert.True(box.IsFocused, "focus left the search box after typing '" + ch + "'");
        }
        Assert.Equal("fish", s.Query);
        Assert.Equal("fish", box.Text);
        Assert.Equal(4, box.CaretIndex);
        // Escape clears
        Key(win, Avalonia.Input.Key.Escape);
        Assert.Equal("", s.Query);
        // and the second one leaves the box, so that the letters are shortcuts again
        Key(win, Avalonia.Input.Key.Escape);
        Assert.False(All(win).OfType<TextBox>().First(t => t.Classes.Contains("search")).IsFocused);
        win.Close();
    }

    [AvaloniaFact]
    public void SearchResultsClick()
    {
        var (s, win) = Open();
        var box = All(win).OfType<TextBox>().First(t => t.Classes.Contains("search"));
        Click(win, box, "search box");
        win.KeyTextInput("weird"); H.Pump();
        var t = Al(s, "In Rainbows").Tracks[3];
        Click(win, "Play " + t.Title);
        Assert.Equal("weird", s.Query); // the results stay, for the next song
        Assert.Same(t, s.P.Cur);
        Key(win, Avalonia.Input.Key.Escape); Assert.Equal("", s.Query);

        box = All(win).OfType<TextBox>().First(x => x.Classes.Contains("search"));
        Click(win, box, "search box");
        win.KeyTextInput("portis"); H.Pump();
        Click(win, "Open Portishead");
        Assert.Equal("folders", s.View);
        Assert.Equal("Portishead", s.Sel?.Name);
        Assert.Equal("", s.Query);
        Assert.Equal("", All(win).OfType<TextBox>().First(x => x.Classes.Contains("search")).Text);
        win.Close();
    }

    // ------------------------------------------------------------ songs

    [AvaloniaFact]
    public void SongsHeaderClickSorts()
    {
        var (s, win) = Open();
        Click(win, "Songs");
        Click(win, "Sort by Name");
        Assert.Equal("title", s.S.SortKey);
        Assert.Equal(1, s.S.SortDir);
        var first = s.SortRows(s.Lib.Tracks.ToList(), "title", 1)[0];
        var firstRow = All(win).Where(c => c.Classes.Contains("srow")).OrderBy(c => Centre(win, c).Y).First();
        Assert.Equal("Play " + first.Title, NameOf(firstRow));
        Click(win, "Sort by Name");
        Assert.Equal(-1, s.S.SortDir);
        Click(win, "Sort by Time");
        Assert.Equal("time", s.S.SortKey);
        win.Close();
    }

    [AvaloniaFact]
    public void SongsRowClickPlays()
    {
        var (s, win) = Open();
        Click(win, "Songs");
        var row = All(win).Where(c => c.Classes.Contains("srow")).OrderBy(c => Centre(win, c).Y).Skip(2).First();
        var name = NameOf(row)!;
        Click(win, row, name);
        Assert.Equal(name, "Play " + s.P.Cur!.Title);
        win.Close();
    }

    // ------------------------------------------------------------ cover flow

    [AvaloniaFact]
    public void CoverFlowArrowsSliderAndFlip()
    {
        var (s, win) = Open();
        Click(win, "Albums");
        Click(win, "Cover Flow view");
        var start = s.Cf;
        Click(win, "Next album");
        Assert.Equal(start + 1, s.Cf);
        Assert.True(ShowsText(win, s.Lib.Albums[s.Cf].Name));
        Click(win, "Previous album");
        Assert.Equal(start, s.Cf);

        var bar = Named(win, "Scroll through albums");
        ClickAt(win, AtFraction(win, bar, 0.005));
        Assert.Equal(0, s.Cf);
        ClickAt(win, AtFraction(win, Named(win, "Scroll through albums"), 0.995));
        Assert.Equal(s.Lib.Albums.Count - 1, s.Cf);

        // keyboard left/right in Cover Flow
        Key(win, Avalonia.Input.Key.Left);
        Assert.Equal(s.Lib.Albums.Count - 2, s.Cf);

        // the centre cover flips
        var stage = All(win).First(c => c.GetType().Name == "Stage");
        ClickAt(win, stage.TranslatePoint(new Point(stage.Bounds.Width / 2, stage.Bounds.Height * 0.4), win)!.Value);
        Assert.True(s.CfFlip, "centre click should flip the cover");
        Assert.NotNull(TryNamed(win, "Play album"));
        Click(win, "Close");
        Assert.False(s.CfFlip);
        win.Close();
    }

    // ------------------------------------------------------------ mini player

    [AvaloniaFact]
    public void MiniPlayerRoundTrip()
    {
        var (s, win) = Open();
        Click(win, "Switch to the mini player");
        Assert.True(s.Mini);
        Assert.Equal(380, win.Width);
        Assert.Equal(420, win.Height);
        Click(win, "Hide album art");
        Assert.False(s.MiniArt);
        Assert.Equal(236, win.Height);
        Click(win, "Show album art");
        Assert.True(s.MiniArt);
        Assert.Equal(420, win.Height);
        // transport works in mini
        Click(win, "Pause");
        Assert.False(s.P.Playing);
        Click(win, "Back to the full player");
        Assert.False(s.Mini);
        Assert.Equal(1440, win.Width);
        Assert.Equal(900, win.Height);
        Assert.NotNull(TryNamed(win, "Folders"));
        win.Close();
    }

    // ------------------------------------------------------------ keyboard

    [AvaloniaFact]
    public void KeyboardShortcuts()
    {
        var (s, win) = Open();
        Assert.True(s.P.Playing);
        Key(win, Avalonia.Input.Key.Space);
        Assert.False(s.P.Playing);
        Key(win, Avalonia.Input.Key.Space);
        Assert.True(s.P.Playing);

        var uq0 = s.P.UserQ[0];
        Key(win, Avalonia.Input.Key.Right, RawInputModifiers.Control);
        Assert.Same(uq0, s.P.Cur);

        var fav = s.P.IsFav(s.P.Cur);
        Key(win, Avalonia.Input.Key.L);
        Assert.NotEqual(fav, s.P.IsFav(s.P.Cur));
        win.Close();
    }

    [AvaloniaFact]
    public void SpaceAfterClickingAButtonDoesNotDoubleFire()
    {
        var (s, win) = Open();
        Click(win, "Shuffle"); // focus now on a footer button
        Assert.True(s.P.Shuffle);
        Key(win, Avalonia.Input.Key.Space);
        Assert.False(s.P.Playing);
        Assert.True(s.P.Shuffle, "Space must not also click the focused button");
        win.Close();
    }

    // ------------------------------------------------------------ window sizes

    internal static void WalkEverything(AppState s, Window win)
    {
        foreach (var v in new[] { "Albums", "Songs", "Favourites", "Folders" })
        {
            Click(win, v);
            foreach (var b in new[] { "Previous", "Next", "Shuffle", "Up next and history" })
                AssertReachable(win, Named(win, b), Centre(win, Named(win, b)), b + " in " + v);
        }
        Click(win, "Tree");
        Click(win, "Columns");
        Click(win, "Live recordings");
        Click(win, "Open Radiohead");
        Click(win, "Settings");
        Click(win, "Settings");
        Click(win, "Albums");
        Click(win, "Cover Flow view");
        Click(win, "Next album");
        Click(win, "Grid");
        Click(win, "Folders");
        // queue opens as an overlay and closes again
        if (!s.ShowQueue) Click(win, "Up next and history");
        Assert.True(s.ShowQueue);
        Click(win, "Close queue");
        Assert.False(s.ShowQueue);
    }

    [AvaloniaFact]
    public void Resize1024x800StaysUsable()
    {
        var (s, win) = Open();
        win.Width = 1024; win.Height = 800; H.Pump();
        Assert.Equal(1024, s.W);
        Assert.False(s.Wide);
        WalkEverything(s, win);
        win.Close();
    }

    [AvaloniaFact]
    public void Resize960x540StaysUsable()
    {
        var (s, win) = Open();
        win.Width = 960; win.Height = 540; H.Pump();
        Assert.True(s.Compact);
        WalkEverything(s, win);
        win.Close();
    }

    // ------------------------------------------------------------ tag editor

    [AvaloniaFact]
    public void TagEditorOpensFromFolderMenu()
    {
        var (s, win) = Open();
        RightClick(win, "YT Chill Mix");
        ClickMenuItem(win, "Edit tags");
        Assert.Equal("tags", s.View);
        Assert.Equal(Top(s, "YT Chill Mix").AllList().Count, s.TagTracks.Count);
        Assert.Contains(Texts(win), t => t.Contains("Apply"));
        // leaving through the sidebar works
        Click(win, "Folders");
        Assert.Equal("folders", s.View);
        win.Close();
    }

    // ------------------------------------------------------------ more flows

    [AvaloniaFact]
    public void AlbumGridCardOpensAndPlays()
    {
        var (s, win) = Open();
        Click(win, "Albums");
        var disc = Al(s, "Discovery");
        Click(win, "Discovery by Daft Punk");
        Assert.Same(disc, s.OpenAlbum);
        Click(win, "Play " + disc.Tracks[2].Title);
        Assert.Same(disc.Tracks[2], s.P.Cur);
        Assert.Equal("Discovery", s.P.Ctx.Name);
        Click(win, "Discovery by Daft Punk");
        Assert.Null(s.OpenAlbum);
        win.Close();
    }

    [AvaloniaFact]
    public void FooterSubtitleGoesToPlayingAlbum()
    {
        var (s, win) = Open();
        Click(win, "Songs");
        var sub = Named(win, "Show the playing album");
        Click(win, sub, "footer artist · album");
        Assert.Equal("folders", s.View);
        Assert.Equal("Radiohead", s.Sel?.Name);
        Assert.Equal("In Rainbows", s.Album?.Name);
        win.Close();
    }

    [AvaloniaFact]
    public void MuteButtonToggles()
    {
        var (s, win) = Open();
        Click(win, "Mute");
        Assert.True(s.P.Muted);
        Click(win, "Unmute");
        Assert.False(s.P.Muted);
        win.Close();
    }

    [AvaloniaFact]
    public void CtrlFFocusesSearchAndSpaceTypesThere()
    {
        var (s, win) = Open();
        Key(win, Avalonia.Input.Key.F, RawInputModifiers.Control);
        var box = All(win).OfType<TextBox>().First(t => t.Classes.Contains("search"));
        Assert.True(box.IsFocused, "Ctrl+F should focus the search box");
        win.KeyTextInput("in"); H.Pump();
        win.KeyPress(Avalonia.Input.Key.Space, RawInputModifiers.None); win.KeyTextInput(" "); win.KeyRelease(Avalonia.Input.Key.Space, RawInputModifiers.None); H.Pump();
        win.KeyTextInput("r"); H.Pump();
        Assert.True(s.P.Playing, "Error: Space typed in the search box toggled playback");
        Assert.Equal("in r", s.Query);
        win.Close();
    }

    [AvaloniaFact]
    public void SongMenuGoToAlbum()
    {
        var (s, win) = Open();
        Click(win, "Songs");
        var ms = Al(s, "Moon Safari");
        var row = All(win).First(c => c.Classes.Contains("srow") && NameOf(c) == "Play " + ms.Tracks[1].Title);
        Click(win, row, "Moon Safari row", MouseButton.Right);
        Assert.NotNull(s.Menu);
        var title = s.Menu!.Title;
        ClickMenuItem(win, "Go to album");
        Assert.Equal("folders", s.View);
        Assert.NotNull(s.Album);
        Assert.Same(ms, s.Album);
        Assert.Equal("Air", s.Sel?.Name);
        win.Close();
    }

    [AvaloniaFact]
    public void FavouritesHeaderPlay()
    {
        var (s, win) = Open();
        Click(win, "Favourites");
        Click(win, "Play favourites");
        Assert.Equal("Favourites", s.P.Ctx.Name);
        Assert.Equal(s.P.Favs().Count, s.P.Ctx.Refs.Count);
        win.Close();
    }

    [AvaloniaFact]
    public void RescanLibraryButtonDoesNotThrow()
    {
        var (s, win) = Open();
        s.S.NavRescan = true; s.Touch(); H.Pump();
        Click(win, "Rescan library");
        for (int i = 0; i < 200 && s.Scanning; i++) { Thread.Sleep(30); H.Pump(); }
        Assert.False(s.Scanning);
        Assert.Equal("Library is up to date", s.Side?.Title);
        win.Close();
    }

    [AvaloniaFact]
    public void RescanLibraryButtonDoesNotThrowWhenNarrow()
    {
        // below 1200 px the sidebar shows only an icon for status; the spinning icon is the same
        var (s, win) = Open(1024, 800);
        s.S.NavRescan = true; s.Touch(); H.Pump();
        Click(win, "Rescan library");
        for (int i = 0; i < 200 && s.Scanning; i++) { Thread.Sleep(30); H.Pump(); }
        Assert.False(s.Scanning);
        win.Close();
    }

    [AvaloniaFact]
    public void FolderMenuChangeTypeOnCopy()
    {
        var lib = H.CopyLib();
        try
        {
            var (s, win) = Open(lib: lib);
            RightClick(win, "YT Road Trip");
            ClickMenuItem(win, "Folder type");
            ClickMenuItem(win, "Plain folder");
            for (int i = 0; i < 100 && s.Toast == null; i++) { Thread.Sleep(30); H.Pump(); }
            Assert.Equal(FolderType.Other, Top(s, "YT Road Trip").Type);
            Assert.Equal("YT Road Trip is now a plain folder", s.Toast?.Title);
            Assert.Equal("YT Road Trip", s.Sel?.Name);
            win.Close();
        }
        finally { try { Directory.Delete(lib, true); } catch { } }
    }

    internal static void AssertMenuFits(Window win, string what)
    {
        var card = All(win).OfType<Border>().Last(b => b.Width == 250);
        var tl = card.TranslatePoint(new Point(0, 0), win)!.Value;
        Assert.True(tl.Y + card.Bounds.Height <= win.Bounds.Height && tl.X + card.Bounds.Width <= win.Bounds.Width,
            "Error: " + what + " menu runs off the window: top " + tl.Y + ", height " + card.Bounds.Height + ", window " + win.Bounds.Height);
        var last = card.GetVisualDescendants().OfType<Button>().Last();
        AssertReachable(win, last, Centre(win, last), "last item of the " + what + " menu");
    }

    [AvaloniaFact]
    public void MenusFitInSmallWindow()
    {
        var (s, win) = Open(960, 540);
        RightClick(win, "YT Road Trip");
        AssertMenuFits(win, "folder");
        Key(win, Avalonia.Input.Key.Escape);
        var t = Al(s, "In Rainbows").Tracks[9];
        var row = Named(win, "Play " + t.Title).GetVisualAncestors().OfType<Border>().First(b => b.Classes.Contains("trow"));
        Click(win, row, "song row", MouseButton.Right);
        AssertMenuFits(win, "song");
        win.Close();
    }

    [AvaloniaFact]
    public void TreeAlbumRowPicksAlbum()
    {
        var (s, win) = Open();
        Click(win, "Tree");
        Click(win, "OK Computer");
        Assert.Equal("OK Computer", s.Album?.Name);
        Assert.Equal("Radiohead", s.Sel?.Name);
        Click(win, "Play " + Al(s, "OK Computer").Tracks[0].Title);
        Assert.Same(Al(s, "OK Computer").Tracks[0], s.P.Cur);
        win.Close();
    }
}
