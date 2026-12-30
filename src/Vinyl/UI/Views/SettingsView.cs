using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Settings: topics on the left, one line per setting on the right.</summary>
public static class SettingsView
{
    static readonly Dictionary<string, string> ColNames = new() { ["time"] = "Time", ["artist"] = "Artist", ["album"] = "Album", ["genre"] = "Genre", ["format"] = "Format", ["fav"] = "Favourite", ["plays"] = "Plays" };

    public static readonly (string Key, string Name, string Icon)[] Topics =
    {
        ("general", "General", "gear"), ("library", "Library", "library"), ("playback", "Playback", "play"), ("look", "Appearance", "palette"),
        ("sidebar", "Sidebar", "sidebar"), ("history", "History", "clock"), ("keys", "Shortcuts", "keyboard"), ("about", "About", "info"),
    };

    public static Control Build(AppState s)
    {
        var nav = Ui.Col(2); nav.Width = 184;
        foreach (var (key, name, icon) in Topics)
        {
            var on = s.SettingsTab == key || key == "library" && s.SettingsTab is ("folders" or "covers");
            var b = Ui.Btn(Ui.HGrid("Auto,*", 11, Ui.Icon(icon, 17, on ? C.Accent : null, 1.7), Ui.TI(name, 14, on ? FontWeight.SemiBold : FontWeight.Normal)),
                () => { s.SettingsTab = key; s.Touch(); }, on ? C.Sel : null, 6, new Thickness(11, 8), on ? C.Text : C.Dim2, on ? null : "row").Name(name + " settings");
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            nav.Children.Add(b);
        }
        var col = new StackPanel { Spacing = 0, MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(24, 0, 32, 32) };
        foreach (var c in s.SettingsTab switch
        {
            "library" => LibraryRows(s), "folders" => FolderRows(s), "covers" => CoversView.Rows(s), "playback" => PlaybackRows(s), "look" => LookRows(s), "sidebar" => SidebarRows(s),
            "history" => HistoryRows(s), "keys" => KeyRows(), "about" => AboutRows(s), _ => GeneralRows(s),
        }) col.Children.Add(c);
        col.Width = Math.Min(720, Math.Max(360, s.MainW - 184 - 16 - 56));
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        nav.Margin = new Thickness(16, 0, 0, 0); nav.VerticalAlignment = VerticalAlignment.Top;
        var sv = Ui.Scroll(col, "set-" + s.SettingsTab); Grid.SetColumn(sv, 1);
        g.Children.Add(nav); g.Children.Add(sv);
        return g;
    }

    // ------------------------------------------------------------ topics

    static IEnumerable<Control> GeneralRows(AppState s)
    {
        if (Startup.Available) yield return Switch(s, OperatingSystem.IsWindows() ? "Start with Windows" : "Start when I log in", null, Startup.On, v => Startup.On = v);
        yield return Switch(s, "Keep playing when I close the window", "The close button hides Vinyl in the tray. Quit from the tray icon's menu.", s.S.CloseToTray, v => s.S.CloseToTray = v);
        yield return Switch(s, "Minimize to tray", null, s.S.MinimizeToTray, v =>
        {
            s.S.MinimizeToTray = v;
            // there must be a click that brings the window back
            if (v && s.S.TrayClick != "show" && s.S.TrayDouble != "show" && s.S.TrayMiddle != "show") s.S.TrayClick = "show";
        });
        if (OperatingSystem.IsWindows()) yield return Switch(s, "Check for updates", "At start and once a day, on GitHub. A new version puts a button next to the settings button.", s.S.CheckUpdates, v => { s.S.CheckUpdates = v; if (v) _ = s.Updates?.Check(); });
        yield return Row("Page at start", null, Drop(s, "Page at start", AppState.Pages.FirstOrDefault(p => p.Key == s.S.StartPage)?.Name ?? "Last opened",
            AppState.Pages.Select(p => (p.Name, "", s.S.StartPage == p.Key, (Action)(() => { s.S.StartPage = p.Key; s.S.Save(); }))).Prepend(("Last opened", "", s.S.StartPage == "last", () => { s.S.StartPage = "last"; s.S.Save(); }))));
        yield return Head("Tray icon");
        Control Tray(string name, string now, Action<string> set) => Drop(s, name, AppState.TrayActions.FirstOrDefault(a => a.Key == now).Name ?? "Nothing", AppState.TrayActions.Select(a => (a.Name, "", a.Key == now, (Action)(() => { set(a.Key); s.S.Save(); }))));
        yield return Row("Click", s.S.TrayDouble != "none" && s.S.TrayClick is "next" or "prev" or "mini" ? "Waits a moment, in case a second click follows" : null, Tray("Tray click", s.S.TrayClick, v => s.S.TrayClick = v));
        yield return Row("Double click", null, Tray("Tray double click", s.S.TrayDouble, v => s.S.TrayDouble = v));
        yield return Row("Middle click", null, Tray("Tray middle click", s.S.TrayMiddle, v => s.S.TrayMiddle = v));
        yield return Row("Right click", "Always opens the menu, which has all of these", null);
        yield return Switch(s, "Black and white icon", OperatingSystem.IsWindows() ? "Black on a light Windows taskbar, white on a dark one" : "White, for a dark panel", s.S.TrayMono, v => s.S.TrayMono = v);
        yield return Head("When the song changes");
        yield return Switch(s, "Show a banner on the screen", "For three seconds. It moves away when you point at it.", s.S.Banner, v => s.S.Banner = v);
        if (s.S.Banner) yield return Row("Banner size", null, Ui.Segmented(("Large", s.S.BannerStyle != "compact", () => { s.S.BannerStyle = "full"; Save(s); }), ("Small", s.S.BannerStyle == "compact", () => { s.S.BannerStyle = "compact"; Save(s); })));
    }

    static IEnumerable<Control> LibraryRows(AppState s)
    {
        Button change = null!;
        change = Ui.Secondary("Change", () => PickFolder(s, change), null, 13).Name("Change music folder");
        yield return Row("Music folder", s.LibraryRoot + "\n" + Menus.Songs(s.Lib.Tracks.Count) + ", " + Fmt.Plural(s.Lib.Albums.Count, "album", "albums"), change, () => s.ShowInFileManager(s.LibraryRoot));
        var rescan = Ui.Secondary(s.Scanning ? "Looking…" : "Rescan", () => s.Rescan(), "rescan", 13).Name("Rescan library"); rescan.IsEnabled = !s.Scanning;
        yield return Row("Look for changes now", null, rescan);
        yield return Switch(s, "Look for changes at start", null, s.S.ScanOnStart, v => s.S.ScanOnStart = v);
        yield return Switch(s, "Watch the folder", "New files show up by themselves while Vinyl runs", s.S.Watch, v => { s.S.Watch = v; s.Watch(v); });
        var skipped = s.S.SkipFolders.Count;
        yield return Row("Folders to include", skipped == 0 ? "All of them" : Fmt.Plural(skipped, "folder", "folders") + " left out", Ui.Secondary("Choose", () => { s.SettingsTab = "folders"; s.Touch(); }, "folder", 13).Name("Choose folders"));
        yield return Head("Covers");
        yield return CoversView.Entry(s);
        yield return Head("Tags");
        var node = s.Node; var files = node.Files.Count > 0 ? node.Files : s.Lib.Tracks.ToList(); var title = node.Files.Count > 0 ? node.Name : "All songs";
        var open = Ui.Secondary("Open", () => { if (files.Count > 0) s.EditTags(files, title); }, null, 13).Name("Open the tag editor"); open.IsEnabled = files.Count > 0;
        yield return Row("Tag editor", "Fix titles, artists and covers of many files at once", open);

        yield return Head("Where Vinyl keeps its own files");
        var dir = System.IO.Path.GetDirectoryName(s.S.FilePath) ?? "";
        yield return Row("Settings, history and the song index", dir, Ui.Secondary("Open", () => s.ShowInFileManager(dir), null, 13).Name("Open the settings folder"));
        var side = System.IO.Path.Combine(s.LibraryRoot, ".vinyl"); var there = Directory.Exists(side);
        yield return Row("Favourites, play counts and equalizer", side + "\nInside the music folder, so they follow it when you sync or copy it." + (there ? "" : " Made with the first favourite or play."), there ? Ui.Secondary("Open", () => s.ShowInFileManager(side), null, 13).Name("Open the favourites folder") : null);
    }

    static IEnumerable<Control> FolderRows(AppState s)
    {
        yield return BackRow(s);
        yield return Row("Folders to include", "Only ticked folders are read. New folders are ticked by themselves. Your files stay as they are.", null);
        yield return IndexTree(s);
    }

    /// <summary>The folders on disk with a tick each; a square means only a part of the folder is read.</summary>
    static Control IndexTree(AppState s)
    {
        var filter = new FolderFilter(s.S.SkipFolders);
        var list = Ui.Col(1);
        void Add(string dir, string name, int depth, bool open, Action? toggle)
        {
            var state = filter.State(dir);
            var box = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), BorderBrush = Ui.B(state == false ? C.Dim : C.Accent), Background = Ui.B(state == true ? C.Accent : "#00000000"),
                Child = state == true ? Ui.Center(Ui.Icon("tick", 12, C.AccentText, 3.2)) : state == null ? new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
            };
            // as in Windows: a click on a partly ticked folder ticks all of it
            var tick = Ui.Btn(Ui.HGrid("Auto,*", 10, box, Ui.T(name, 14, state == false ? C.Dim : C.Text)), () => s.SetIndexed(dir, state != true), null, 6, new Thickness(7, 6), null, "row")
                .Name((state == true ? "Included: " : state == null ? "Partly included: " : "Left out: ") + name);
            tick.HorizontalAlignment = HorizontalAlignment.Stretch;
            Control lead = Ui.Gap(28);
            if (toggle != null)
            {
                var ic = Ui.Icon("chev", 12, C.Dim, 2.2); if (open) { ic.RenderTransformOrigin = RelativePoint.Center; ic.RenderTransform = new RotateTransform(90); }
                lead = Ui.Btn(Ui.Center(ic), toggle, null, 6, null, null, "ghost").W(28).Hgt(28).Name((open ? "Close " : "Open ") + name);
            }
            list.Children.Add(Ui.HGrid("Auto,*", 2, lead, tick).M(depth * 22, 0, 0, 0));
        }
        void Walk(string dir, int depth)
        {
            foreach (var d in Library.SafeDirs(dir))
            {
                var open = s.IndexOpen.Contains(d); var kids = Library.SafeDirs(d).Count > 0;
                Add(d, System.IO.Path.GetFileName(d), depth, open, kids ? () => { if (!s.IndexOpen.Remove(d)) s.IndexOpen.Add(d); s.Touch(); } : null);
                if (open && kids) Walk(d, depth + 1);
            }
        }
        var name = System.IO.Path.GetFileName(s.LibraryRoot.TrimEnd('\\', '/'));
        Add(s.LibraryRoot, name.Length > 0 ? name : s.LibraryRoot, 0, true, null);
        Walk(s.LibraryRoot, 1);
        return list.M(-28, 0, 0, 0);
    }

    static IEnumerable<Control> PlaybackRows(AppState s)
    {
        yield return Row("Play songs with", null, Ui.Segmented(("One click", s.S.OneClick, () => { s.S.OneClick = true; Save(s); }), ("Double click", !s.S.OneClick, () => { s.S.OneClick = false; Save(s); })));
        yield return Row("A song starts", "What keeps playing after it", Drop(s, "What a click plays", Scopes.Of(s.P.Scope).Name, Scopes.All.Select(x => (x.Name, x.Text, s.P.Scope == x.Key, (Action)(() => s.P.SetScope(x.Key))))));
        yield return Switch(s, "Media keys", "Play, pause and skip from the keyboard or headphones, also while Vinyl is in the background", s.S.MediaKeys, v => { s.S.MediaKeys = v; s.MediaKeysChanged?.Invoke(); });
        yield return Head("Sound");
        var cur = EqService.CurrentName(s); var eq = EqService.Get(s, cur);
        yield return Row("Output device", null, Drop(s, "Output device", cur, EqService.Devices(s).Where(d => d.Present).Select(d => (d.Name, "Equalizer: " + EqService.Get(s, d.Name).Preset, d.Name == cur, (Action)(() => EqService.Pick(s, d))))));
        yield return Row("Equalizer", null, Ui.Row(8, Drop(s, "Equalizer preset", eq.Preset, EqService.Presets.Select(p => (p.Name, "", eq.Preset == p.Name, (Action)(() => EqService.SetPreset(s, cur, p.Name))))), Ui.Secondary("Adjust", s.OpenEq, "sliders", 13).Name("Open the full equalizer")));
        yield return Switch(s, "Separate equalizer for each device", "Headphones and speakers keep their own", s.S.EqAuto, v => s.S.EqAuto = v);
    }

    static IEnumerable<Control> LookRows(AppState s)
    {
        yield return Row("Theme", s.S.Ambient ? "The cover's colour comes in a dark or a pale version" : null, Ui.Segmented(("Dark", s.S.Theme != "light", () => s.SetTheme("dark")), ("Light", s.S.Theme == "light", () => s.SetTheme("light"))));
        yield return Switch(s, "Colour the window from the cover", null, s.S.Ambient, v => s.S.Ambient = v);
        var own = s.S.Accent is not ("cover" or "system");
        yield return Row("Accent colour", null, Ui.Segmented(("From the cover", s.S.Accent == "cover", () => AccentService.Set(s, "cover")), (OperatingSystem.IsWindows() ? "Windows" : "System", s.S.Accent == "system", () => AccentService.Set(s, "system")), ("My own", own, () => { if (!own) AccentService.Set(s, C.DefaultAccent); })));
        if (own)
        {
            var row = Ui.Row(6);
            foreach (var (name, hex) in AccentService.Swatches)
            {
                var on = string.Equals(s.S.Accent, hex, StringComparison.OrdinalIgnoreCase);
                var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Ui.B(hex), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(Ui.Btn(new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), BorderBrush = Ui.B(on ? C.Text : "#00000000"), BorderThickness = new Thickness(2), Child = dot }, () => AccentService.Set(s, hex), null, 15).Tip(name).Name(name));
            }
            yield return Row("Colour", null, row);
        }
        yield return Row("Pages are listed", null, Ui.Segmented(("On the left", !s.TopLayout, () => { s.S.Layout = "side"; Save(s); }), ("At the top", s.TopLayout, () => { s.S.Layout = "top"; Save(s); })));
        yield return Head("Graphics");
        yield return Switch(s, "Use the graphics card", "Off: the processor draws instead, and big animations are less smooth. Changes when Vinyl starts again.", s.S.Hardware, v => s.S.Hardware = v);
        if (s.S.Hardware != App.Hardware) yield return Row("Start again to change it", "The music stops for a moment", Ui.Primary("Restart Vinyl", App.Restart, null, 13).Name("Restart Vinyl"));
        yield return Head("Song table");
        yield return Row("Columns", "Drag them into the order you want. The same menu opens with a right click on the table's header.", null);
        yield return Columns(s).M(0, 0, 0, 8);
    }

    static IEnumerable<Control> SidebarRows(AppState s)
    {
        yield return Row("Pages", "Turn off what you don't use. A right click on the sidebar opens the same list, and pages can be dragged there too.", null);
        var order = s.NavPages.Concat(AppState.Pages.Where(p => !s.S.Nav.Contains(p.Key))).ToList();
        foreach (var p in order)
        {
            var i = s.S.Nav.IndexOf(p.Key);
            var up = Ui.IconBtn("chevdown", 28, 14, () => s.MoveNav(p.Key, i - 1), C.Dim2, null, 6, "ghost", "Move up").Name("Move " + p.Name + " up"); up.Content = Flip(up.Content as Control); up.IsVisible = i > 0 && p.Key != "favs";
            var down = Ui.IconBtn("chevdown", 28, 14, () => s.MoveNav(p.Key, i + 2), C.Dim2, null, 6, "ghost", "Move down").Name("Move " + p.Name + " down"); down.IsVisible = i >= 0 && i < s.S.Nav.Count - 1 && s.S.Nav[i + 1] != "favs";
            var tools = Ui.Row(4, up, down, Ui.Gap(4), Ui.Switch(i >= 0, () => s.ToggleNav(p.Key), "Show " + p.Name));
            yield return Row(p.Name, p.About, tools, null, p.Icon);
        }
        yield return Head("Also in the sidebar");
        yield return Switch(s, "Playlist folders", null, s.S.NavPlaylists, v => s.S.NavPlaylists = v);
        yield return Switch(s, "Rescan button", null, s.S.NavRescan, v => s.S.NavRescan = v);
        yield return Switch(s, "Icons only", null, s.S.NavSlim, v => s.S.NavSlim = v);
        var pins = s.Pinned();
        yield return Head("Pinned folders");
        if (pins.Count == 0) yield return Ui.T("None yet. Right-click a folder or an album and choose Pin to sidebar.", 13, C.Dim, wrap: true).M(0, 6, 0, 0);
        foreach (var f in pins) yield return Row(f.Name, null, Ui.Secondary("Unpin", () => s.TogglePin(f), null, 13).Name("Unpin " + f.Name));
    }
    static Control? Flip(Control? c) { if (c != null) { c.RenderTransformOrigin = RelativePoint.Center; c.RenderTransform = new ScaleTransform(1, -1); } return c; }

    static IEnumerable<Control> HistoryRows(AppState s)
    {
        yield return Switch(s, "Remember what I play", "The last 200 songs, on this computer only", s.S.KeepHistory, v => Menus.SetKeep(s, v));
        var clear = Ui.Secondary("Clear", s.ClearHistory, null, 13).Name("Clear history"); clear.IsEnabled = s.P.Hist.Count > 0;
        yield return Row("History", s.P.Hist.Count == 0 ? "Empty" : Menus.Songs(s.P.Hist.Count), clear);
        var n = s.P.Data.Plays.Values.Sum();
        var reset = Ui.Secondary("Reset", s.ResetPlays, null, 13).Name("Reset play counts"); reset.IsEnabled = n > 0;
        yield return Row("Play counts", n == 0 ? "None yet" : n.ToString("N0") + (n == 1 ? " play counted" : " plays counted") + ". Used by Most played.", reset);
    }

    static IEnumerable<Control> KeyRows()
    {
        foreach (var (head, keys) in new (string, (string, string)[])[]
        {
            ("Playing", new[] { ("Play or pause", "Space"), ("Next, previous song", "Ctrl + →, Ctrl + ←"), ("Forward, back 5 seconds", "→, ←"), ("Volume", "Ctrl + ↑, Ctrl + ↓"), ("Shuffle", "S"), ("Repeat", "R"), ("Favourite the playing song", "L") }),
            ("Lists", new[] { ("A screen up or down", "Page Up, Page Down"), ("Start, end", "Home, End") }),
            ("Getting around", new[] { ("Search", "Ctrl + F"), ("Pick a search result", "↑, ↓"), ("Play the picked result", "Enter or Space"), ("Back, forward", "Alt + ←, Alt + → or the mouse's side buttons"), ("Open a sidebar page", "Ctrl + 1 to 7"), ("Up Next and History", "Q"), ("Mini player", "M"), ("Close the window, keep playing", "Ctrl + W"), ("Quit", "Ctrl + Q"), ("Settings", "Ctrl + ,"), ("Close a menu or a card", "Esc") }),
            ("Lists", new[] { ("Select several songs", "Ctrl + click, Shift + click"), ("Select all", "Ctrl + A"), ("Cover Flow", "→, ←, Enter turns the cover") }),
        })
        {
            yield return Head(head);
            foreach (var (what, key) in keys) yield return Ui.HGrid("*,Auto", 16, Ui.T(what, 14), Ui.T(key, 13, C.Dim, trim: false)).M(0, 7, 0, 7);
        }
    }

    static IEnumerable<Control> AboutRows(AppState s)
    {
        var v = typeof(SettingsView).Assembly.GetName().Version;
        var top = Ui.Col(2, Ui.H("Vinyl", 34), Ui.T("Version " + v?.ToString(3), 14, C.Dim)); top.VerticalAlignment = VerticalAlignment.Center;
        yield return Ui.Row(18, new Logo(76), top).M(0, 6, 0, 18);
        if (Packages.NoSound) yield return Row("No sound", "LibVLC, which plays the sound, couldn't start. Putting all files of Vinyl back in its folder usually helps.", null);
        Button dump = null!;
        dump = Ui.Secondary("Make the file", async () =>
        {
            if (await Diagnostics.Save(s, TopLevel.GetTopLevel(dump) as Window) is { } file) s.ShowInFileManager(file);
        }, null, 13).Name("Make a debug file");
        yield return Row("Debug file", "When something is wrong: make this file and send it with your question. It has the version, settings, timings and errors, but no names of songs, folders or devices, no paths and no user name. It is plain text.", dump);
        yield return Head("Made with");
        foreach (var p in Packages.All)
            yield return Row((p.Name + " " + Packages.VersionOf(p)).Trim(), p.What + ". Licence: " + p.Licence + ".", Ui.Secondary("Website", () => Packages.OpenSite(p), null, 13).Name("Website of " + p.Name));
    }

    static async void PickFolder(AppState s, Control anchor)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top?.StorageProvider is not { CanPickFolder: true } sp) { s.ShowToast(new Notice("miss", "Can't pick a folder here", "No folder picker on this system")); return; }
        try
        {
            IStorageFolder? start = Directory.Exists(s.LibraryRoot) ? await sp.TryGetFolderFromPathAsync(s.LibraryRoot) : null;
            var res = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Choose your music folder", AllowMultiple = false, SuggestedStartLocation = start });
            var path = res.FirstOrDefault()?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;
            s.SwitchLibrary(path);
        }
        catch (Exception e) { s.ShowToast(new Notice("miss", "Couldn't open the folder", e.Message)); }
    }

    // column chips: click shows/hides, drag reorders (like the Songs page)
    static string? dragKey;
    static Point dragFrom;
    static bool dragMoved;

    static Control Columns(AppState s)
    {
        var wrap = Ui.Wrap(6, 6);
        var chips = new List<(string Key, Button B)>();
        foreach (var k in s.S.ColOrder.Where(k => k != "time" && ColNames.ContainsKey(k)))
        {
            var on = s.S.Cols.TryGetValue(k, out var v) && v;
            var b = Ui.Btn(Ui.Row(6, Ui.Icon(on ? "tick" : "plus", 12, null, 2.4), Ui.TI(ColNames[k], 13)), () =>
            {
                if (dragMoved) return;
                s.S.Cols[k] = !on; Save(s);
            }, on ? C.Sel : C.Card, 6, new Thickness(11, 6), on ? C.Text : C.Dim, on ? null : "ghost").Name("Column " + ColNames[k]);
            b.Cursor = new Cursor(StandardCursorType.SizeAll);
            ToolTip.SetTip(b, "Click to show or hide, drag to reorder");
            var key = k;
            b.AddHandler(InputElement.PointerPressedEvent, (_, e) => { dragKey = key; dragFrom = e.GetPosition(wrap); dragMoved = false; }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            b.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
            {
                if (dragKey != key) return;
                var p = e.GetPosition(wrap);
                if (!dragMoved && Math.Abs(p.X - dragFrom.X) + Math.Abs(p.Y - dragFrom.Y) > 6) { dragMoved = true; b.Opacity = 0.4; }
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            b.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
            {
                if (dragKey != key) return;
                var moved = dragMoved; dragKey = null;
                if (!moved) return;
                var p = e.GetPosition(wrap);
                var target = chips.FirstOrDefault(c => c.B.Bounds.Contains(p));
                if (target.Key == null || target.Key == key) { s.Touch(); return; }
                var after = p.X > target.B.Bounds.Center.X;
                var order = s.S.ColOrder.Where(x => x != key).ToList();
                order.Insert(order.IndexOf(target.Key) + (after ? 1 : 0), key);
                s.S.ColOrder = order; Save(s);
            }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, true);
            chips.Add((k, b));
            wrap.Children.Add(b);
        }
        return wrap;
    }

    // ------------------------------------------------------------ pieces

    /// <summary>From a page inside Library back to it.</summary>
    internal static Control BackRow(AppState s) => Ui.Btn(Ui.Row(6, Ui.Icon("back", 14, null, 2), Ui.TI("Library", 13)), () => { s.SettingsTab = "library"; s.Touch(); }, null, 6, new Thickness(8, 6), C.Dim2, "ghost").Name("Back to Library").HA(HorizontalAlignment.Left).M(-8, 0, 0, 6);

    static void Save(AppState s) { s.S.Save(); s.Touch(); }

    static Control Head(string t) => Ui.T(t, 13, C.Dim, FontWeight.SemiBold).M(0, 22, 0, 4);

    /// <summary>One setting: what it is on the left, its control on the right.</summary>
    internal static Control Row(string title, string? sub, Control? control, Action? subClick = null, string? icon = null)
    {
        Control? second = sub == null ? null : Ui.T(sub, 13, C.Dim, wrap: true);
        if (subClick != null && second != null) second = Ui.Btn(second, subClick, tip: "Open in " + AppState.FileManager).HA(HorizontalAlignment.Left);
        var text = Ui.Col(1, Ui.T(title, 14, wrap: true), second);
        if (control != null) control.VerticalAlignment = VerticalAlignment.Center;
        var g = Ui.HGrid("Auto,*,Auto", 0, icon != null ? Ui.Icon(icon, 18, C.Dim, 1.7).M(0, 0, 14, 0) : null, text, control?.M(24, 0, 0, 0));
        return new Border { Padding = new Thickness(0, 10), MinHeight = 48, Child = g };
    }

    /// <summary>A setting that is on or off; the whole row takes the click.</summary>
    static Control Switch(AppState s, string title, string? sub, bool on, Action<bool> set)
    {
        void Go() { set(!on); Save(s); }
        var sw = Ui.Switch(on, Go, title);
        var row = Row(title, sub, sw); ((Border)row).Background = Brushes.Transparent; row.Cursor = new Cursor(StandardCursorType.Hand);
        row.Tapped += (_, e) => { if (!e.Handled && !(e.Source is Visual v && (v == sw || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(sw, v)))) Go(); };
        return row;
    }

    /// <summary>The current choice; a click lists the others.</summary>
    internal static Button Drop(AppState s, string name, string now, IEnumerable<(string Name, string Sub, bool On, Action Go)> items)
    {
        Button b = null!;
        b = Ui.Btn(Ui.HGrid("*,Auto", 10, Ui.TI(now, 13), Ui.Icon("chevdown", 12, C.Dim, 2.2)), () =>
        {
            var m = new MenuSpec { Title = name };
            foreach (var it in items) m.Items.Add(new() { Kind = "radio", Text = it.Name, Sub = it.Sub.Length > 0 ? it.Sub : null, On = it.On, Go = () => { s.Menu = null; it.Go(); s.Touch(); } });
            var top = TopLevel.GetTopLevel(b); var at = top == null ? null : b.TranslatePoint(new Point(b.Bounds.Width - 250, b.Bounds.Height + 4), top);
            s.OpenMenu(m, at ?? new Point(500, 200), 200);
        }, C.Btn, 6, new Thickness(12, 7), C.Text, "ghost").Name(name);
        b.MinWidth = 150; b.MaxWidth = 280;
        return b;
    }
}
