using Avalonia.Controls;
using Avalonia;
using Avalonia.Headless.XUnit;
using Vinyl.Core;
using Vinyl.UI;
using Xunit;

namespace Vinyl.Tests;

/// <summary>Renders every screen to shots/app/*.png.
/// Run one: set VINYL_SHOT=main,flow (comma list) before dotnet test --filter Shots.</summary>
public class Shots
{
    public static readonly (string Name, double W, double H, Action<AppState> Setup)[] All =
    {
        ("main", 1440, 900, s => { }),
        ("tree", 1440, 900, s => { s.S.FolderMode = "tree"; }),
        ("albums", 1440, 900, s => { s.View = "albums"; }),
        ("flow", 1440, 900, s => { s.View = "flow"; s.S.AlbumMode = "flow"; }),
        ("songs", 1440, 900, s => { s.View = "songs"; }),
        ("favs", 1440, 900, s => { s.View = "favs"; }),
        ("settings", 1440, 900, s => { s.View = "settings"; }),
        ("tablet", 1024, 800, s => { }),
        ("top", 1440, 900, s => { s.S.Layout = "top"; }),
        ("mini", 360, 360, s => { s.Mini = true; }),
        ("mininoart", 360, 236, s => { s.Mini = true; s.MiniArt = false; }),
        ("eq", 1440, 900, s => { s.View = "eq"; }),
        ("tags", 1440, 900, s =>
        {
            var mix = s.Lib.Top.First(f => f.Name == "YT Chill Mix");
            s.EditTags(mix.Files, mix.Name);
        }),
        ("tagstall", 1440, 1150, s => { s.S.RenameOnSave = true; var mix = s.Lib.Top.First(f => f.Name == "YT Chill Mix"); s.EditTags(mix.Files, mix.Name); s.TagPick = 1; s.TagSkip.Add(mix.Files[3].Path); }),
        ("tagsnarrow", 960, 540, s => { var mix = s.Lib.Top.First(f => f.Name == "YT Chill Mix"); s.EditTags(mix.Files, mix.Name); s.TagPick = 1; }),
        ("tagsnarrowtall", 960, 1200, s => { var mix = s.Lib.Top.First(f => f.Name == "YT Chill Mix"); s.EditTags(mix.Files, mix.Name); s.TagPick = 1; s.TagSkip.Add(mix.Files[3].Path); }),
        ("tagsempty", 960, 540, s => { s.View = "tags"; }),
        ("compact", 960, 540, s => { }),
        ("compactflow", 960, 540, s => { s.View = "flow"; s.S.AlbumMode = "flow"; }),
        ("search", 1440, 900, s => { s.Query = "in"; s.SearchPick = 2; }),
        ("newlist", 1440, 900, s => { s.AskNewPlaylist(); }),
        ("playlist", 1440, 900, s => { s.Sel = s.Lib.Top.First(f => f.Name == "YT Chill Mix"); s.Level = 1; }),
        ("other", 1440, 900, s => { s.Sel = s.Lib.Top.First(f => f.Name == "Live recordings"); s.FPath = new() { 1 }; s.Level = 2; }),
        ("treeopen", 1440, 900, s =>
        {
            s.S.FolderMode = "tree";
            var live = s.Lib.Top.First(f => f.Name == "Live recordings");
            s.Open.Add(live.Path); s.Open.Add(live.Kids[1].Path); s.Open.Add(live.Kids[1].Kids[1].Path);
            s.Sel = live; s.FPath = new() { 1, 1 }; s.Level = 2;
        }),
        ("menu", 1440, 900, s => { s.OpenMenu(Menus.Folder(s, s.Sel!), new Avalonia.Point(300, 200), 470); }),
        ("history", 1440, 900, s => { s.Tab = "history"; }),
        ("albumopen", 1440, 900, s => { s.View = "albums"; s.OpenAlbum = s.Lib.Albums.First(a => a.Name == "Discovery"); }),
        ("flowflip", 1440, 900, s => { s.View = "flow"; s.CfFlip = true; }),
        ("setlibrary", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "library"; }),
        ("setfolders", 1440, 900, s => { s.S.SkipFolders = new() { Path.Combine(s.LibraryRoot, "Radiohead", "OK Computer"), Path.Combine(s.LibraryRoot, "Air") }; s.IndexOpen.Add(Path.Combine(s.LibraryRoot, "Radiohead")); s.View = "settings"; s.SettingsTab = "folders"; }),
        ("setplayback", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "playback"; }),
        ("setlook", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "look"; s.S.Accent = "#AE9BEA"; }),
        ("setsidebar", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "sidebar"; }),
        ("sethistory", 960, 540, s => { s.View = "settings"; s.SettingsTab = "history"; }),
        ("setkeys", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "keys"; }),
        ("setaboutsmall", 960, 540, s => { s.View = "settings"; s.SettingsTab = "about"; }),
        ("setabout", 1440, 900, s => { s.View = "settings"; s.SettingsTab = "about"; }),
        ("recent", 1440, 900, s => { s.View = "recent"; }),
        ("sidebar", 1440, 900, s => { s.OpenMenu(Menus.Sidebar(s, AppState.Pages[3]), new Avalonia.Point(120, 150), 420); }),
        ("songmenu", 1440, 900, s => { s.View = "songs"; s.OpenMenu(Menus.Song(s, s.Lib.Tracks[20]), new Avalonia.Point(500, 260), 420); }),
        ("info", 1440, 900, s => { s.View = "songs"; s.ShowInfo(s.Lib.Tracks[20]); }),
        ("artist", 1280, 760, s => { s.Sel = s.Lib.Top.First(f => f.Name == "Tame Impala"); s.Album = s.Lib.Albums.First(a => a.Name == "Currents"); s.P.PlayCtx("Currents", s.Album.Tracks.ToList(), 2); }),
        ("toast", 1440, 900, s => { s.ShowToast(new Notice("info", "Added to Up Next", "Nude")); }),
    };

    [AvaloniaFact]
    public void Render()
    {
        var only = (Environment.GetEnvironmentVariable("VINYL_SHOT") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // "main@light" is the same screen in the light theme
        var errors = new List<string>();
        foreach (var (name, w, h, setup, light) in All.Select(a => (a.Name, a.W, a.H, a.Setup, false)).Concat(only.Where(o => o.EndsWith("@light")).Select(o => { var a = All.First(a => a.Name == o[..^6]); return (o, a.W, a.H, a.Setup, true); })))
        {
            if (only.Length > 0 && !only.Contains(name)) continue;
            try
            {
                var s = H.State();
                s.W = w; s.H = h;
                if (light) { s.S.Ambient = false; s.SetTheme("light"); }
                setup(s);
                var win = H.Window(s, w, h);
                H.Shot(win, name.Replace('@', '-'));
                win.Close();
            }
            catch (Exception e) { errors.Add(name + ": " + e); }
            finally { if (light) ThemeService.Apply("dark"); }
        }
        Assert.True(errors.Count == 0, string.Join("\n\n", errors));
    }

    /// <summary>The tray icon in every small size, large pixels, on both taskbars.</summary>
    [AvaloniaFact]
    public void TrayIcons()
    {
        var rows = new StackPanel();
        foreach (var (hex, back) in new[] { ("#FFFFFF", "#1C1C1C"), ("#000000", "#EEEEEE") })
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 20, Background = Avalonia.Media.Brush.Parse(back), Height = 250 };
            foreach (var n in new[] { 16, 20, 24, 32 })
                foreach (var k in new[] { 1, 192 / n })
                {
                    var im = new Image { Source = new Avalonia.Media.Imaging.Bitmap(new MemoryStream(AppIcon.Png(n, hex))), Width = n * k, Height = n * k, Margin = new Thickness(10) };
                    Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(im, Avalonia.Media.Imaging.BitmapInterpolationMode.None); row.Children.Add(im);
                }
            rows.Children.Add(row);
        }
        var win = new Window { Width = 1200, Height = 500, Content = rows }; win.Show(); H.Pump(); H.Shot(win, "trayicons"); win.Close();
    }

    /// <summary>What a release user sees on first launch: nothing playing, empty Up Next and History.</summary>
    [AvaloniaFact]
    public void FreshStart()
    {
        foreach (var (name, w, h, setup) in new (string, double, double, Action<AppState>)[]
        {
            ("empty", 1440, 900, s => { }),
            ("emptyhistory", 1440, 900, s => { s.Tab = "history"; }),
            ("emptycompact", 960, 540, s => { }),
            ("emptymini", 360, 360, s => { s.Mini = true; }),
        })
        {
            var s = H.State(demo: false, lib: H.CopyLib());
            Assert.Null(s.P.Cur);
            Assert.Empty(s.P.UserQ);
            Assert.Empty(s.P.Hist);
            Assert.Empty(s.P.Data.Favs);
            Assert.Null(s.P.NextUp());
            s.W = w; s.H = h;
            setup(s);
            var win = H.Window(s, w, h);
            H.Shot(win, name);
            win.Close();
        }
    }
}
