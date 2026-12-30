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

/// <summary>Tray icon in one colour, the tag editor's list, renaming, clean-up rules, Page Up and Page Down.</summary>
public class Round6Tests
{
    static (AppState s, MainWindow win) Open(string? lib = null, double w = 1440, double h = 900) { var s = H.State(lib == null, lib); s.Immediate = true; return (s, H.Window(s, w, h)); }
    static async Task Until(Func<bool> ok, int ms = 20000) { var end = DateTime.UtcNow.AddMilliseconds(ms); while (!ok() && DateTime.UtcNow < end) { await Task.Delay(15); H.Pump(); } Assert.True(ok(), "timed out"); }
    static async Task Copy(Func<string, Task> body) { var dir = H.CopyLib(); try { await body(dir); } finally { try { Directory.Delete(dir, true); } catch { } } }
    static List<string> Names(AppState s) => s.TagTracks.Select(t => t.FileName).ToList();
    static FolderNode Mix(AppState s) => s.Lib.Top.First(f => f.Name == "YT Chill Mix");

    // ------------------------------------------------------------ tray icon

    [AvaloniaFact]
    public void TrayIconInOneColour()
    {
        var was = TaskbarTheme.Light;
        try
        {
            var set = new Settings(); Assert.Null(AppIcon.TrayLook(set));
            set.TrayMono = true;
            TaskbarTheme.Light = () => true; Assert.Equal("#000000", AppIcon.TrayLook(set));
            TaskbarTheme.Light = () => false; Assert.Equal("#FFFFFF", AppIcon.TrayLook(set));
        }
        finally { TaskbarTheme.Light = was; }
        foreach (var (hex, v) in new[] { ("#000000", 0), ("#FFFFFF", 255) })
            foreach (var n in new[] { 16, 24, 32 })
            {
                using var b = Avalonia.Media.Imaging.WriteableBitmap.Decode(new MemoryStream(AppIcon.Png(n, hex))); using var fb = b.Lock();
                int solid = 0, clear = 0;
                for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                {
                    var p = System.Runtime.InteropServices.Marshal.ReadInt32(fb.Address, y * fb.RowBytes + x * 4); var a = (p >> 24) & 255;
                    if (a < 8) { clear++; continue; }
                    if (a > 200) { solid++; for (int c = 0; c < 3; c++) Assert.InRange((p >> (8 * c)) & 255, Math.Max(0, v - 60), Math.Min(255, v + 60)); }
                }
                Assert.True(solid > n * n * 0.15 && clear > n * n * 0.25, $"{hex} {n}: {solid} solid, {clear} clear of {n * n}");
            }
        var (s, win) = Open(); s.ToggleSettings(); H.Pump();
        Click(win, "Black and white icon"); Assert.True(s.S.TrayMono);
        win.Close();
    }

    // ------------------------------------------------------------ the list in the tag editor

    [AvaloniaFact]
    public void TagListIsSortedTickedAndCleared()
    {
        var (s, win) = Open(); var own = Mix(s).Files.Select(f => f.FileName).ToList();
        s.EditTags(Mix(s).Files, "YT Chill Mix"); H.Pump(); Assert.Equal(own, Names(s));
        void SortBy(string n) { Click(win, "Sort files"); ClickMenuItem(win, n); }
        var picked = s.TagTracks[4]; Click(win, All(win).OfType<Button>().First(b => (NameOf(b) ?? "").StartsWith(picked.FileName)), "row");
        SortBy("Needs you first");
        Assert.Equal(new[] { "track_07.flac", "videoplayback (3).flac" }, Names(s).Take(2)); Assert.Equal(3, s.TagTracks.TakeLast(3).Count(t => TagEditorView.GuessOf(s, t).Status == "Tagged"));
        Assert.Same(picked, s.TagTracks[s.TagPick]); // the same file stays picked
        SortBy("File name"); Assert.Equal(own.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase), Names(s));
        SortBy("File name"); Assert.Equal(own.OrderByDescending(x => x, StringComparer.CurrentCultureIgnoreCase), Names(s));
        s.EditTags(Mix(s).Files, "again"); H.Pump(); Assert.Equal(own.OrderByDescending(x => x, StringComparer.CurrentCultureIgnoreCase), Names(s)); Assert.Equal(0, s.TagPick); // remembered
        SortBy("List order"); Assert.Equal(own, Names(s));

        // ticks: what is not ticked is left alone by the big button and by Next
        var all = TagEditorView.Pending(s); Assert.True(all.Count > 2);
        s.TagPick = 0; s.Touch(); H.Pump();
        Click(win, "Ticked: " + own[1]); Assert.Contains(s.TagTracks[1].Path, s.TagSkip); Assert.True(ShowsText(win, "9 of 10"));
        Assert.DoesNotContain(TagEditorView.Pending(s), p => p.T.FileName == own[1]);
        Click(win, "Next file"); Assert.Equal(2, s.TagPick); Click(win, "Previous file"); Assert.Equal(0, s.TagPick);
        Click(win, "Tick all files"); Assert.Empty(s.TagSkip); Assert.Equal(all.Count, TagEditorView.Pending(s).Count);
        Click(win, "Untick all files"); Assert.Empty(TagEditorView.Pending(s)); Assert.True(ShowsText(win, "No changes"));
        Click(win, "Not ticked: " + own[1]); Assert.Single(TagEditorView.Pending(s));

        Click(win, "Clear the list"); Assert.Empty(s.TagTracks); Assert.NotNull(TryNamed(win, "Show files without tags")); Assert.Null(TryNamed(win, "Save all changes")); Assert.True(ShowsText(win, "The list is empty"));
        Assert.All(own, n => Assert.True(File.Exists(Path.Combine(H.TestLib, "YT Chill Mix", n))));
        Click(win, "Undo"); Assert.Equal(own, Names(s)); Assert.Equal(9, s.TagSkip.Count);
        Click(win, "Clear the list"); Click(win, "Show files without tags"); Assert.NotEmpty(s.TagTracks); Assert.All(s.TagTracks, t => Assert.NotEqual("Tagged", t.TagStatus));
        win.Close();
    }

    [AvaloniaFact]
    public Task SaveAndNextSavesOneFileAndGoesOn() => Copy(async dir =>
    {
        var (s, win) = Open(dir); s.EditTags(Mix(s).Files, "mix"); H.Pump();
        var i = s.TagTracks.FindIndex(t => t.FileName.StartsWith("Portishead")); string p = s.TagTracks[i].Path, q = s.TagTracks[i + 1].Path; var before = TagWriter.ReadNow(q);
        s.TagPick = i; s.Touch(); H.Pump();
        Click(win, "Save and next"); Assert.Equal(i + 1, s.TagPick); await Until(() => !s.Scanning);
        Assert.Equal("Glory Box", TagWriter.ReadNow(p)[0]); Assert.Equal(before, TagWriter.ReadNow(q)); Assert.Equal(q, s.TagTracks[s.TagPick].Path);
        // with Ctrl + Enter from a field, the next file's title gets the focus
        var box = (TextBox)Named(win, "Title"); box.Focus(); H.Pump(); Key(win, Avalonia.Input.Key.Enter, RawInputModifiers.Control); await Until(() => !s.Scanning); await Task.Delay(30); H.Pump();
        Assert.Equal(i + 2, s.TagPick); Assert.NotEqual("", TagWriter.ReadNow(q)[0]); Assert.True(((TextBox)Named(win, "Title")).IsFocused);
        win.Close();
    });

    // ------------------------------------------------------------ renaming

    [Fact]
    public void NamesFromAPattern()
    {
        var v = new[] { "What? / \"Why\": <x>", "AC/DC", "", "1980", "3" };
        string? N(string pattern) => FileRenamer.NameFor(pattern, k => v[k], ".mp3").Name; string? Bad(string pattern) => FileRenamer.NameFor(pattern, k => v[k], ".mp3").Problem;
        Assert.Equal("AC-DC - What - 'Why' - x.mp3", N("%artist% - %title%"));
        Assert.Equal("03. AC-DC (1980).mp3", N("%track%. %ARTIST% (%year%)"));
        Assert.Null(N("%album% - %title%")); Assert.Contains("album", Bad("%album% - %title%"));
        Assert.Null(N("%foo%")); Assert.Contains("%foo%", Bad("%foo%")); Assert.Null(N("same")); Assert.Null(N(" "));
        v[0] = "con"; Assert.Equal("_con.mp3", N("%title%")); v[0] = "..\\..\\up"; Assert.Equal("-..-up.mp3", N("%title%")); // never out of the folder
        v[0] = new string('a', 400); Assert.True(N("%title%")!.Length < 200);
    }

    [AvaloniaFact]
    public Task RenamingKeepsEverythingAttached() => Copy(async dir =>
    {
        var (s, win) = Open(dir); var mix = Mix(s); var order = Path.Combine(mix.Path, ".player-order"); var place = File.ReadAllLines(order).ToList().FindIndex(l => l.StartsWith("Portishead"));
        var t = mix.Files.First(f => f.FileName.StartsWith("Portishead")); var old = t.FileName; var oldPath = t.Path;
        s.P.ToggleFav(t); s.P.Data.Plays[t.Key] = 7;
        s.NewPlaylist("Mine", new() { t }); await Until(() => s.Lib.Top.Any(f => f.Name == "Mine")); t = s.Lib.Tracks.First(x => x.Path == oldPath);
        s.P.PlayScoped(s.Lib.Albums[0].Tracks[0]); s.P.Enqueue(new[] { t }, false, "x");
        s.EditTags(Mix(s).Files, "mix"); s.TagPick = s.TagTracks.IndexOf(t); s.Touch(); H.Pump();

        Assert.True(ShowsText(win, "→ Portishead - Glory Box.flac"));
        Click(win, "Save this file"); await Until(() => !s.Scanning); Assert.True(File.Exists(oldPath)); // off: only the tags
        Click(win, "Rename when saving"); Assert.True(s.S.RenameOnSave);
        var box = (TextBox)Named(win, "File name pattern"); box.Text = "%track% "; box.Focus(); H.Pump(); box.CaretIndex = 8; Click(win, "Insert %title%"); Assert.Equal("%track% %title%", box.Text); Assert.Equal("%track% %title%", s.S.RenamePattern);
        Assert.True(ShowsText(win, "→ 11 Glory Box.flac"));
        Click(win, "Save this file"); await Until(() => !s.Scanning); await Until(() => s.Lib.Tracks.Any(x => x.FileName == "11 Glory Box.flac"));

        var now = Path.Combine(mix.Path, "11 Glory Box.flac"); Assert.True(File.Exists(now)); Assert.False(File.Exists(oldPath));
        var n = s.Lib.Tracks.First(x => x.Path == now); Assert.True(s.P.IsFav(n)); Assert.Equal(7, s.P.PlaysOf(n)); Assert.Same(n, Assert.Single(s.P.UserQ));
        Assert.Same(n, s.TagTracks[s.TagPick]); Assert.Contains(n, s.Lib.Top.First(f => f.Name == "Mine").All());
        Assert.Equal("11 Glory Box.flac", File.ReadAllLines(order)[place]); Assert.Contains(n.Key, LibraryData.Load(dir).Favs); // on disk too
        Assert.Same(n, Library.Scan(dir).Find(n.Key) is { } x2 && x2.Path == now ? n : null);

        Click(win, "Undo renaming"); await Until(() => !s.Scanning && File.Exists(oldPath)); Assert.False(File.Exists(now));
        n = s.Lib.Tracks.First(x => x.FileName == old); Assert.True(s.P.IsFav(n)); Assert.Equal(7, s.P.PlaysOf(n)); Assert.Contains(n, s.Lib.Top.First(f => f.Name == "Mine").All());

        // never over another file, and not the song in the player
        File.WriteAllText(now, "other"); s.Touch(); H.Pump(); Assert.True(ShowsText(win, "There is already a file called 11 Glory Box.flac"));
        Assert.Throws<IOException>(() => FileRenamer.Rename(n, "11 Glory Box.flac", s.Lib, s.P.Data)); Assert.Equal("other", File.ReadAllText(now)); Assert.True(File.Exists(oldPath)); File.Delete(now);
        s.P.PlayScoped(n); H.Pump(); Assert.Null(TagEditorView.Pending(s).FirstOrDefault(p => p.T == n).Name);
        win.Close();
    });

    [AvaloniaFact]
    public Task AScanFromBeforeARenameIsDoneAgain() => Copy(async dir =>
    {
        var s = H.State(false, dir); var t = Mix(s).Files[1]; s.P.PlayScoped(s.Lib.Albums[0].Tracks[0]); s.P.Enqueue(new[] { t }, false, "x");
        var go = new ManualResetEventSlim(); var scans = 0; var real = s.Scanner;
        s.Scanner = r => { var l = real(r); if (Interlocked.Increment(ref scans) == 1) go.Wait(5000); return l; };
        s.Rescan(quiet: true); FileRenamer.Rename(t, "New name.flac", s.Lib, s.P.Data); s.FilesMoved++; go.Set();
        await Until(() => scans == 2 && !s.Scanning); Assert.Equal("New name.flac", Assert.Single(s.P.UserQ).FileName); Assert.NotSame(t, s.P.UserQ[0]);
    });

    // ------------------------------------------------------------ clean-up rules

    [AvaloniaFact]
    public async Task CleanUpRulesWork()
    {
        try
        {
            foreach (var (from, to) in new[] { ("A - B (Official Video)", "A - B"), ("A - B [official   music video]", "A - B"), ("A - B (Lyric) [4k]", "A - B"), ("Video Games", "Video Games"), ("(Audio)", "(Audio)") }) Assert.Equal(to, NameRules.Clean(from));
            await Copy(async dir =>
            {
                File.Move(Path.Combine(dir, "YT Chill Mix", "Bonobo - Kerala (Official Video).flac"), Path.Combine(dir, "YT Chill Mix", "Bonobo - Kerala (Live) by Upl.flac"));
                var (s, win) = Open(dir); s.EditTags(Mix(s).Files, "mix"); H.Pump();
                Track T() => s.TagTracks.First(t => t.FileName.StartsWith("Bonobo")); string Title() => TagEditorView.GuessOf(s, T()).Sug[0];
                Assert.Equal("Kerala (Live) by Upl", Title());
                async Task Add(string rule) { Click(win, "Add a clean-up rule"); s.Ask!.Box.Text = rule; Click(win, "Add"); Assert.Null(s.Ask); await Until(() => !s.Scanning); }
                await Add("[live]"); Assert.Equal("Kerala by Upl", Title());
                await Add("by upl"); Assert.Equal("Kerala", Title()); await Until(() => s.Lib.Tracks.First(t => t.FileName.StartsWith("Bonobo")).Title == "Kerala"); // also in the library's lists
                Assert.Equal(NameRules.Default.Length + 2, Settings.Load(Path.GetDirectoryName(s.S.FilePath)).CleanRules.Count);
                Click(win, "Remove rule by upl"); await Until(() => !s.Scanning); Assert.Equal("Kerala by Upl", Title());
                // a finished tag with such text gets a suggestion, which can be turned down
                var tagged = s.TagTracks.First(t => t.FileName.StartsWith("Nujabes")); TagWriter.Write(tagged.Path, new Dictionary<int, string> { [0] = "Aruarian Dance (Official Audio)" });
                s.Rescan(quiet: true); await Until(() => !s.Scanning && s.TagTracks.First(t => t.FileName.StartsWith("Nujabes")).Title.EndsWith("Audio)"));
                Assert.Equal("Aruarian Dance", TagEditorView.GuessOf(s, s.TagTracks.First(t => t.FileName.StartsWith("Nujabes"))).Sug[0]);
                Click(win, "Use the usual rules"); await Until(() => !s.Scanning); Assert.Equal(NameRules.Default, s.S.CleanRules); Assert.Equal("Kerala (Live) by Upl", Title());
                win.Close();
            });
        }
        finally { NameRules.Set(NameRules.Default); }
    }

    // ------------------------------------------------------------ Page Up and Page Down

    [AvaloniaFact]
    public void PageKeysMoveEveryList()
    {
        var (s, win) = Open(w: 1100, h: 620);
        ScrollViewer Sv(string tag) => All(win).OfType<ScrollViewer>().Where(v => v.Tag as string == tag).MaxBy(v => v.Extent.Height - v.Viewport.Height)!;
        void Keys(string page, string tag)
        {
            var sv = Sv(tag); Assert.True(sv.Extent.Height > sv.Viewport.Height + 1, page + " doesn't need to scroll");
            win.MouseMove(sv.TranslatePoint(new Point(sv.Bounds.Width / 2, sv.Bounds.Height / 2), win)!.Value); H.Pump();
            Key(win, Avalonia.Input.Key.PageDown); var y = Sv(tag).Offset.Y; Assert.True(y > 20, page + ": Page Down did nothing"); Assert.True(y <= sv.Viewport.Height, page + " skipped rows");
            Key(win, Avalonia.Input.Key.End); Assert.Equal(Sv(tag).Extent.Height - Sv(tag).Viewport.Height, Sv(tag).Offset.Y, 0);
            Key(win, Avalonia.Input.Key.PageUp); Assert.True(Sv(tag).Offset.Y < Sv(tag).Extent.Height - Sv(tag).Viewport.Height || Sv(tag).Offset.Y == 0, page + ": Page Up did nothing");
            Key(win, Avalonia.Input.Key.Home); Assert.Equal(0, Sv(tag).Offset.Y);
        }
        s.GoView("songs"); H.Pump(); Keys("Songs", "sr:main");
        s.S.AlbumMode = "grid"; s.GoView("albums"); H.Pump(); Keys("Albums", "sr:main");
        s.EditTags(s.Lib.Tracks.Take(40), "x"); H.Pump(); Keys("Tag editor", "sr:taglist");
        ((TextBox)Named(win, "Title")).Focus(); H.Pump(); Key(win, Avalonia.Input.Key.PageDown); Assert.True(Sv("sr:taglist").Offset.Y > 20); // while typing too
        s.GoView("settings"); s.SettingsTab = "about"; s.Touch(); H.Pump(); Keys("Settings", "sr:set-about");
        s.GoView("folders"); H.Pump(); var fv = All(win).OfType<ScrollViewer>().First(v => (v.Tag as string ?? "").StartsWith("fv:") && v.Extent.Height > v.Viewport.Height + 1); Keys("Folders", (string)fv.Tag!);
        s.QueueOpen = true; s.Touch(); H.Pump(); if (All(win).OfType<ScrollViewer>().Any(v => v.Tag as string == "sr:q")) Keys("Up Next", "sr:q");
        // without the pointer over a list, the biggest one moves
        s.GoView("songs"); H.Pump(); win.MouseMove(new Point(500, 610)); H.Pump(); Key(win, Avalonia.Input.Key.PageDown); Assert.True(Sv("sr:main").Offset.Y > 20);
        s.S.AlbumMode = "flow"; s.GoView("albums"); H.Pump(); var at = s.Cf; Key(win, Avalonia.Input.Key.Home); Assert.Equal(0, s.Cf); Key(win, Avalonia.Input.Key.PageDown); Assert.Equal(5, s.Cf); Key(win, Avalonia.Input.Key.End); Assert.Equal(s.AlbumList().Count - 1, s.Cf);
        win.Close();
    }
}
