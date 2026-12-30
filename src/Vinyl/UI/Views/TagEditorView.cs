using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The tag editor page: file list with status chips on the left,
/// the picked file's fields on the right, each a text box with what will be saved. Suggestions are local only (file name, folders, the library).</summary>
public static class TagEditorView
{
    const string Spark = "M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M5.6 18.4l2.1-2.1M16.3 7.7l2.1-2.1";

    // ---- pending choices, kept across rebuilds (keyed by file path)
    static readonly Dictionary<string, HashSet<int>> Off = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, Dictionary<int, string>> Edits = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Something was typed and not saved yet.</summary>
    public static bool HasEdits => Edits.Count > 0;
    /// <summary>The text box that has the focus, to give it back when the page is drawn again.</summary>
    static (string Path, int K)? editing;
    /// <summary>Follow the typing without drawing the page again: the Apply button and the picked file's line in the list.</summary>
    static Action? typed;

    // ---- caches: tags read from disk (by path + modified time) and guesses (per library scan)
    static readonly Dictionary<string, (long Ticks, string[] Now)> NowCache = new(StringComparer.OrdinalIgnoreCase);
    static readonly Dictionary<string, (Library Lib, long Ticks, TagGuess G)> GuessCache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The list chip for each guess status.</summary>
    static readonly Dictionary<string, (string Label, string Bg, string Fg)> Chip = new()
    {
        ["Tagged"] = ("Tagged", "#268AD6A4", C.Green), ["From file name"] = ("Suggestion", "#26E9CB8E", C.Yellow), ["No info"] = ("Needs you", "#26F2707A", C.Red),
    };

    /// <summary>The browser keeps the list's fractional row pitch (55.56 px rows + 2 px gap); row i starts here.</summary>
    static double RowTop(int i) => Math.Floor(i * 57.56 + 0.4);

    static long Ticks(string path) { try { return File.GetLastWriteTimeUtc(path).Ticks; } catch { return 0; } }

    /// <summary>What the file holds now. Tagged tracks already carry their real tags; others are read from disk.</summary>
    static string[] NowOf(Track t, long ticks)
    {
        if (t.TagStatus == "Tagged")
            return new[] { t.Title, t.Artist, t.AlbumName, t.Year > 0 ? t.Year.ToString() : "", t.TrackNo > 0 ? t.TrackNo.ToString() : "" };
        if (NowCache.TryGetValue(t.Path, out var c) && c.Ticks == ticks) return c.Now;
        var now = TagWriter.ReadNow(t.Path);
        NowCache[t.Path] = (ticks, now);
        return now;
    }

    public static TagGuess GuessOf(AppState s, Track t)
    {
        var ticks = Ticks(t.Path);
        if (GuessCache.TryGetValue(t.Path, out var c) && c.Lib == s.Lib && c.Ticks == ticks) return c.G;
        var g = TagGuesser.Guess(t, NowOf(t, ticks), s.Lib);
        GuessCache[t.Path] = (s.Lib, ticks, g);
        return g;
    }

    /// <summary>What field k will hold: what was typed, else the suggestion unless it was turned down, else what is in the file.</summary>
    static string Value(TagGuess g, Track t, int k)
        => Edits.TryGetValue(t.Path, out var e) && e.TryGetValue(k, out var v) ? v.Trim()
            : g.Sug[k].Length > 0 && !(Off.TryGetValue(t.Path, out var o) && o.Contains(k)) ? g.Sug[k] : g.Now[k];
    static bool Valid(string v, int k) => !TagFields.IsNumber(k) || v.Length == 0 || v.Length <= 4 && uint.TryParse(v, out _);
    static bool Changed(TagGuess g, Track t, int k) { var v = Value(g, t, k); return v != g.Now[k] && Valid(v, k); }
    static bool AnyChange(TagGuess g, Track t) => Enumerable.Range(0, TagFields.Count).Any(k => Changed(g, t, k));

    /// <summary>What a file will be renamed to, or null: renaming is off, the name is right already, or it can't be done now.</summary>
    static string? NewName(AppState s, Track t, TagGuess g)
        => s.S.RenameOnSave && t != s.P.Cur && NameFor(s, t, g).Name is { } n && n != t.FileName && !FileRenamer.Taken(t, n) ? n : null;
    static (string? Name, string? Problem) NameFor(AppState s, Track t, TagGuess g)
        => FileRenamer.NameFor(s.S.RenamePattern, k => Valid(Value(g, t, k), k) ? Value(g, t, k) : g.Now[k], Path.GetExtension(t.FileName));

    static (Track T, Dictionary<int, string> Vals, string? Name)? PendingOf(AppState s, Track t)
    {
        var g = GuessOf(s, t);
        var vals = new Dictionary<int, string>();
        for (int k = 0; k < TagFields.Count; k++) if (Changed(g, t, k)) vals[k] = Value(g, t, k);
        var name = NewName(s, t, g);
        return vals.Count > 0 || name != null ? (t, vals, name) : null;
    }

    /// <summary>The accepted changes, and the new name if there is one, for every ticked file on the page.</summary>
    public static List<(Track T, Dictionary<int, string> Vals, string? Name)> Pending(AppState s)
        => s.TagTracks.Where(t => !s.TagSkip.Contains(t.Path)).Select(t => PendingOf(s, t)).Where(p => p != null).Select(p => p!.Value).ToList();
    static int Count(List<(Track T, Dictionary<int, string> Vals, string? Name)> todo) => todo.Sum(p => p.Vals.Count + (p.Name != null ? 1 : 0));

    /// <summary>The clean-up rules changed: every suggestion is made anew.</summary>
    public static void Forget() => GuessCache.Clear();

    // ------------------------------------------------------------ order of the list

    static readonly (string Key, string Name)[] Sorts = { ("own", "List order"), ("need", "Needs you first"), ("name", "File name"), ("artist", "Artist"), ("title", "Title"), ("folder", "Folder"), ("added", "Date added") };

    /// <summary>Puts the list in the chosen order; the picked file stays picked. It is not sorted again after each save, so files don't jump away.</summary>
    static void Sort(AppState s)
    {
        var cur = s.TagTracks.ElementAtOrDefault(s.TagPick);
        var back = s.S.TagSort.StartsWith('-'); var key = s.S.TagSort.TrimStart('-');
        var cc = StringComparer.CurrentCultureIgnoreCase;
        int Own(Track t) => s.TagOrder.GetValueOrDefault(t.Key, int.MaxValue);
        int Need(Track t) { var g = GuessOf(s, t); return g.Status switch { "No info" => 0, "Tagged" => AnyChange(g, t) ? 2 : 3, _ => 1 }; }
        IOrderedEnumerable<Track> By<T>(Func<Track, T> f, IComparer<T>? c = null) => back ? s.TagTracks.OrderByDescending(f, c) : s.TagTracks.OrderBy(f, c);
        var q = key switch
        {
            "need" => By(Need), "name" => By(t => t.FileName, cc), "artist" => By(t => Value(GuessOf(s, t), t, TagFields.Artist), cc),
            "title" => By(t => Value(GuessOf(s, t), t, TagFields.Title), cc), "folder" => By(t => t.FolderPath, cc), "added" => By(t => t.Added), _ => By(Own),
        };
        s.TagTracks = (key == "own" ? q : q.ThenBy(t => t.FileName, cc)).ToList();
        if (cur != null) s.TagPick = Math.Max(0, s.TagTracks.IndexOf(cur));
    }

    /// <summary>What can be done with the whole list: ticks, order, clear.</summary>
    static Control ListHead(AppState s)
    {
        var n = s.TagTracks.Count; var on = s.TagTracks.Count(t => !s.TagSkip.Contains(t.Path));
        void All() { if (on == n) s.TagSkip.UnionWith(s.TagTracks.Select(t => t.Path)); else s.TagSkip.Clear(); s.Touch(); }
        var tick = Ui.Btn(Ui.HGrid("Auto,*", 10, Tick(on == n ? true : on == 0 ? false : null), Ui.T(on == n ? "All " + n : on + " of " + n, 13, C.Dim2)), All, null, 6, new Thickness(8, 6), null, "row")
            .Name(on == n ? "Untick all files" : "Tick all files");
        var key = s.S.TagSort.TrimStart('-'); var back = s.S.TagSort.StartsWith('-');
        var sort = SettingsView.Drop(s, "Sort files", Sorts.FirstOrDefault(x => x.Key == key).Name ?? Sorts[0].Name, Sorts.Select(x => (x.Name, x.Key == key ? "Choose it again to turn it round" : "", x.Key == key, (Action)(() =>
        {
            s.S.TagSort = x.Key == key && !back ? "-" + key : x.Key; s.S.Save(); Sort(s);
        }))));
        var clear = Ui.Secondary("Clear", () => Clear(s), null, 13).Name("Clear the list").Tip("Takes the files off this list. The files stay as they are.");
        return Ui.HGrid("Auto,*,Auto,Auto", 6, tick, null, sort, clear).M(10, 10, 14, 0);
    }

    /// <summary>true: ticked, null: some of them.</summary>
    static Border Tick(bool? on) => new()
    {
        Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), BorderBrush = Ui.B(on == false ? C.Dim : C.Accent), Background = Ui.B(on == true ? C.Accent : "#00000000"),
        VerticalAlignment = VerticalAlignment.Center,
        Child = on == true ? Ui.Center(Ui.Icon("tick", 12, C.AccentText, 3.2)) : on == null ? new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = Ui.B(C.Accent), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } : null,
    };

    static void Clear(AppState s)
    {
        var was = s.TagTracks; var pick = s.TagPick; var skip = s.TagSkip.ToList(); var order = s.TagOrder;
        var edits = was.Where(t => Edits.ContainsKey(t.Path)).Select(t => (t.Path, Edits[t.Path])).ToList(); var off = was.Where(t => Off.ContainsKey(t.Path)).Select(t => (t.Path, Off[t.Path])).ToList();
        s.TagTracks = new(); s.TagPick = 0; s.TagSkip.Clear(); editing = null;
        foreach (var t in was) { Edits.Remove(t.Path); Off.Remove(t.Path); }
        s.ShowToast(new Notice("ok", "List cleared", "The files stay as they are", "Undo", () =>
        {
            if (s.TagTracks.Count > 0) return; // something else is being edited by now
            s.TagTracks = was; s.TagPick = pick; s.TagSkip.UnionWith(skip); s.TagOrder = order;
            foreach (var (p, e) in edits) Edits[p] = e;
            foreach (var (p, o) in off) Off[p] = o;
            s.Touch();
        }, Ms: 7000));
        s.Touch();
    }

    // ------------------------------------------------------------ page

    public static Control Build(AppState s)
    {
        Remap(s);
        if (!s.TagSorted) { s.TagSorted = true; if (s.S.TagSort != "own") { Sort(s); s.TagPick = 0; } }
        var files = s.TagTracks;
        var guesses = files.Select(t => GuessOf(s, t)).ToList();
        var pick = files.Count == 0 ? -1 : Math.Clamp(s.TagPick, 0, files.Count - 1);
        typed = null;

        var dock = new DockPanel { LastChildFill = true };
        dock.Children.Add(Bar(s, guesses).Dock(Avalonia.Controls.Dock.Top));
        if (pick < 0)
        {
            var bad = s.Lib.Tracks.Where(t => t.TagStatus != "Tagged").ToList();
            dock.Children.Add(Parts.Empty("tag", "No files here", bad.Count > 0 ? Fmt.Plural(bad.Count, "file in your library has", "files in your library have") + " no artist or title yet." : "To edit files, right-click a song, an album or a folder and choose Edit tags.",
                bad.Count > 0 ? Ui.Primary("Show them", () => s.EditTags(bad, "Files without tags")).Name("Show files without tags") : null));
            return dock;
        }

        var list = new VirtualRows(Enumerable.Range(0, files.Count).Select(i => RowTop(i + 1) - RowTop(i)).ToList(), i => FileRow(s, files[i], guesses[i], i, i == pick).M(0, 0, 0, 2));
        // a 470 px list leaves too little room for the table when the queue is docked: shrink it then
        var avail = s.W - (s.ShowSide ? (s.Wide ? 220 : 64) : 0) - (s.Docked ? 340 : 0);
        var left = new Border
        {
            Width = avail >= 1150 ? 490 : Math.Max(300, Math.Round(avail * 0.4)), // 470 + padding BorderBrush = Ui.B(C.Line), BorderThickness = new Thickness(0, 0, 1, 0),
            Child = Ui.VGrid("Auto,*", 0, ListHead(s), Ui.Scroll(new Border { Padding = new Thickness(10), Child = list }, "taglist")),
        };
        var right = Ui.Scroll(Detail(s, files[pick], guesses[pick], avail - left.Width < 640), "main");
        var split = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(right, 1);
        split.Children.Add(left); split.Children.Add(right);
        dock.Children.Add(split);
        shown = list;
        return dock;
    }

    /// <summary>After a rescan the page still holds the old Track objects: swap in the new ones (same library key).</summary>
    static void Remap(AppState s)
    {
        if (s.TagTracks.All(t => s.Lib.Find(t.Key) == t)) return;
        s.TagTracks = s.TagTracks.Select(t => s.Lib.Find(t.Key) ?? t).Where(t => File.Exists(t.Path)).ToList();
    }

    static Control Bar(AppState s, List<TagGuess> gs)
    {
        var n = gs.Count;
        var sub = Fmt.Plural(n, "file", "files") + ", " + gs.Count(g => g.Status == "Tagged") + " tagged, "
            + gs.Count(g => g.Status == "From file name") + " with suggestions, " + gs.Count(g => g.Status == "No info") + " need you";
        var head = Ui.Col(2, Ui.H(n == 0 || s.TagTitle == "" ? "Tags" : "Tags of " + s.TagTitle, 22), Ui.T(n == 0 ? "The list is empty" : sub, 13, C.Dim));

        var auto = Ui.Secondary("Auto-tag folder", () => AutoTag(s), Spark).Tip("Add the rest of the folder and use every suggestion");
        auto.Padding = new Thickness(14, 9);
        var label = Ui.TI("", 14, FontWeight.SemiBold);
        var apply = Ui.Primary("", () => Apply(s)).Name("Save all changes"); apply.Content = label;
        apply.Padding = new Thickness(16, 9);
        void Show()
        {
            var todo = Pending(s); var c = Count(todo);
            label.Text = c == 0 ? "No changes" : "Apply " + Fmt.Plural(c, "change", "changes") + (todo.Count > 1 ? " in " + todo.Count + " files" : "");
            apply.IsEnabled = c > 0; apply.Opacity = c > 0 ? 1 : 0.5;
        }
        Show(); typed += Show;
        return new Border
        {
            Padding = new Thickness(24, 16), BorderBrush = Ui.B(C.Line), BorderThickness = new Thickness(0, 0, 0, 1),
            Child = n == 0 ? head : Ui.HGrid("*,Auto", 20, head, Ui.Row(8, auto, apply)),
        };
    }

    static Control FileRow(AppState s, Track t, TagGuess g, int i, bool sel)
    {
        string Hint() => AnyChange(g, t) ? "→ " + Value(g, t, TagFields.Artist) + " — " + Value(g, t, TagFields.Title)
            : g.Status == "Tagged" ? g.Now[TagFields.Artist] + " — " + g.Now[TagFields.Title] : g.Source;
        var hint = Ui.T(Hint(), 12, C.Dim);
        if (sel) typed += () => hint.Text = Hint();
        var (clabel, cbg, cfg) = Chip[g.Status];
        var chip = Ui.Box(Ui.T(clabel, 12, cfg, FontWeight.SemiBold), cbg, 10, new Thickness(8, 3));
        var text = Ui.Col(3, Ui.TI(t.FileName, 14, FontWeight.Medium), hint);
        var b = Ui.Btn(Ui.HGrid("*,Auto", 12, text, chip), () => { s.TagPick = i; editing = null; s.Touch(); },
            sel ? C.Sel : null, 8, new Thickness(11, 9), sel ? C.Strong : C.Text, sel ? null : "row");
        var on = !s.TagSkip.Contains(t.Path); if (!on) b.Opacity = 0.5;
        b.HorizontalAlignment = HorizontalAlignment.Stretch;
        b.BorderThickness = new Thickness(1);
        b.BorderBrush = sel ? Ui.B(C.SelEdge) : Brushes.Transparent;
        var tick = Ui.Btn(Tick(on), () => { if (!s.TagSkip.Remove(t.Path)) s.TagSkip.Add(t.Path); s.Touch(); }, null, 6, new Thickness(8, 0), null, "row").Name((on ? "Ticked: " : "Not ticked: ") + t.FileName);
        tick.VerticalAlignment = VerticalAlignment.Stretch;
        return Ui.HGrid("Auto,*", 2, tick, b.Name(t.FileName + ", " + clabel));
    }

    // ------------------------------------------------------------ the picked file

    static Control Detail(AppState s, Track t, TagGuess g, bool narrow)
    {
        var col = new StackPanel { Spacing = 20, Margin = new Thickness(28, 24) };

        // cover + file name + source + match bar
        Control cover = g.Match?.Album != null ? Ui.Cover(g.Match.Album, 112, 6)
            : t.Album != null ? Ui.Cover(t, 112, 6)
            : Ui.Cover(null, 112, 6, color: g.Status == "No info" ? C.Ghost : t.Color);
        var conf = g.Confidence;
        var confCol = conf >= 85 ? C.Green : conf >= 65 ? C.Yellow : C.Red;
        var bar = new Border
        {
            Width = 160, Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.B(C.Edge),
            Child = new Border { Width = 160 * conf / 100.0, Height = 6, CornerRadius = new CornerRadius(3), Background = Ui.B(confCol), HorizontalAlignment = HorizontalAlignment.Left },
        };
        var info = Ui.Col(6,
            Ui.Eyebrow("Selected file"),
            Ui.T(t.FileName, 17, C.Text, FontWeight.SemiBold, wrap: true),
            Ui.T(g.Source, 13, C.Dim2, wrap: true),
            Ui.Row(10, bar, Ui.T(conf + "% match", 13, C.Dim2)).M(0, 4, 0, 0));
        col.Children.Add(Ui.HGrid("Auto,*", 20, cover.VA(VerticalAlignment.Top), info.VA(VerticalAlignment.Top)));

        col.Children.Add(Table(s, t, g));

        // info cards
        var rename = RenameCard(s, t, g); var clean = RulesCard(s);
        if (narrow) { col.Children.Add(rename); col.Children.Add(clean); return col; }
        var cards = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 16 };
        Grid.SetColumn(clean, 1); cards.Children.Add(rename); cards.Children.Add(clean);
        col.Children.Add(cards);
        return col;
    }

    const int PatternBox = 99;

    /// <summary>The pattern for new file names. Files are only renamed when the switch is on, together with saving their tags.</summary>
    static Control RenameCard(AppState s, Track t, TagGuess g)
    {
        var tb = Field(s.S.RenamePattern, FileRenamer.Default).Name("File name pattern");
        tb.FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New, monospace"); tb.FontSize = 13; tb.VerticalContentAlignment = VerticalAlignment.Center;
        var preview = Ui.T("", 13, C.Dim, wrap: true);
        var reset = Link("Back to " + FileRenamer.Default, "Use the usual pattern", () => tb.Text = FileRenamer.Default); reset.HorizontalAlignment = HorizontalAlignment.Left;
        void Show()
        {
            var (name, problem) = NameFor(s, t, g); var taken = name != null && FileRenamer.Taken(t, name);
            preview.Text = problem ?? (name == t.FileName ? "This file has that name already" : taken ? "There is already a file called " + name
                : t == s.P.Cur && s.S.RenameOnSave ? "→ " + name + "\nNot while this song is in the player" : "→ " + name);
            preview.Foreground = Ui.B(problem != null || taken ? C.Red : name == t.FileName ? C.Dim : C.AccentLite);
            reset.IsVisible = s.S.RenamePattern != FileRenamer.Default;
        }
        Show(); typed += Show;
        tb.TextChanged += (_, _) => { if (tb.Text == s.S.RenamePattern) return; s.S.RenamePattern = tb.Text ?? ""; typed?.Invoke(); };
        tb.LostFocus += (_, _) => s.S.Save();
        Keep(tb, t.Path, PatternBox);
        var words = Ui.Wrap(6, 6, FileRenamer.Words.Select(w => (Control)Ui.Btn(Ui.TI(w, 12), () =>
        {
            var at = Math.Clamp(tb.CaretIndex, 0, (tb.Text ?? "").Length); tb.Text = (tb.Text ?? "").Insert(at, w); tb.Focus(); tb.CaretIndex = at + w.Length;
        }, C.Btn, 6, new Thickness(8, 4), C.Dim2, "ghost").Name("Insert " + w)).ToArray());
        var on = Ui.HGrid("*,Auto", 10, Ui.T("Rename when saving", 13, C.Text).VA(VerticalAlignment.Center), Ui.Switch(s.S.RenameOnSave, () => { s.S.RenameOnSave = !s.S.RenameOnSave; s.S.Save(); s.Touch(); }, "Rename when saving"));
        return Card("Rename file", tb, words, reset, preview, on);
    }

    /// <summary>The clean-up rules, each with a cross, and one to add another.</summary>
    static Control RulesCard(AppState s)
    {
        var rules = s.S.CleanRules;
        var chips = rules.Select(r => (Control)Ui.Box(Ui.Row(2, Ui.T(r, 12, C.Dim2).VA(VerticalAlignment.Center),
            Ui.Btn(Ui.Icon("close", 10, C.Dim, 2.4), () => s.SetCleanRules(rules.Where(x => x != r).ToList()), null, 4, new Thickness(5), null, "ghost").Name("Remove rule " + r)), C.Btn, 6, new Thickness(8, 1, 2, 1))).ToList();
        chips.Add(Ui.Btn(Ui.TI("+ Add", 12), () =>
        {
            s.Menu = null;
            s.Ask = new AppState.NameCard { Title = "New clean-up rule", Box = Shell.NameBox("Text to leave out, like (Live) or by Uploader"), Ok = "Add", Done = v =>
            {
                v = v.Trim(); if (v.Length == 0) return;
                s.CloseCard();
                if (!rules.Contains(v, StringComparer.OrdinalIgnoreCase)) s.SetCleanRules(rules.Append(v).ToList());
            } };
            s.TouchOver();
        }, null, 6, new Thickness(8, 5), C.Accent, "ghost").Name("Add a clean-up rule"));
        var body = new List<Control> { Ui.T("Left out of titles that Vinyl suggests", 13, C.Dim, wrap: true), Ui.Wrap(6, 6, chips.ToArray()) };
        if (!rules.SequenceEqual(NameRules.Default)) { var back = Link("Back to the usual rules", "Use the usual rules", () => s.SetCleanRules(NameRules.Default.ToList())); back.HorizontalAlignment = HorizontalAlignment.Left; body.Add(back); }
        return Card("Clean-up rules", body.ToArray());
    }

    static Button Link(string text, string aria, Action go) => Ui.Btn(Ui.TI(text, 12, FontWeight.SemiBold), go, null, 4, new Thickness(6, 2), C.Accent, "ghost").Name(aria);

    static TextBox Field(string text, string hint) => new() { Text = text, Watermark = hint, FontSize = 14, Padding = new Thickness(10, 7), MinHeight = 36, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = Ui.B(C.Edge), Background = Ui.B(C.Field), Foreground = Ui.B(C.Text) };

    /// <summary>A text box gets its focus and the place in the text back when the page is drawn again.</summary>
    static void Keep(TextBox tb, string path, int k)
    {
        tb.GotFocus += (_, _) => editing = (path, k);
        // the page being drawn again also takes the focus away; then it comes back below
        tb.LostFocus += (_, _) => Dispatcher.UIThread.Post(() => { if (editing == (path, k) && TopLevel.GetTopLevel(tb) != null && !tb.IsFocused) editing = null; });
        if (editing == (path, k)) tb.AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => { tb.Focus(); if (all) { all = false; tb.SelectAll(); } else tb.CaretIndex = Math.Min(caret, tb.Text?.Length ?? 0); }, DispatcherPriority.Loaded);
        tb.PropertyChanged += (_, e) => { if (e.Property == TextBox.CaretIndexProperty && tb.IsFocused) caret = tb.CaretIndex; };
    }

    static Control Card(string title, params Control[] body)
    {
        var c = Ui.Col(8, new Control[] { Ui.T(title, 14, C.Text, FontWeight.SemiBold) }.Concat(body).ToArray());
        return Ui.Box(c, C.Card, 10, new Thickness(16, 14), C.Line);
    }

    /// <summary>One text box per field. Under it stands what changes, with a way back.</summary>
    static Control Table(AppState s, Track t, TagGuess g)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("70,*"), ColumnSpacing = 14, RowSpacing = 12 };
        for (int i = 0; i < TagFields.Count; i++)
        {
            var k = i;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = Ui.T(TagFields.Names[k], 14, C.Dim).M(0, 9, 0, 0); name.VerticalAlignment = VerticalAlignment.Top; Grid.SetRow(name, k);
            var tb = Field(Edits.TryGetValue(t.Path, out var ed) && ed.TryGetValue(k, out var raw) ? raw : Value(g, t, k), "Empty").Name(TagFields.Names[k]);
            if (TagFields.IsNumber(k)) { tb.Width = 110; tb.HorizontalAlignment = HorizontalAlignment.Left; }
            var note = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(11, 2, 0, 0) };
            var cell = Ui.Col(0, tb, note); Grid.SetRow(cell, k); Grid.SetColumn(cell, 1);
            grid.Children.Add(name); grid.Children.Add(cell);

            Button Use(string text, string aria, string value) => Link(text, aria, () => { tb.Text = value; Set(value); });
            void Note()
            {
                note.Children.Clear();
                var v = Value(g, t, k); var changed = Changed(g, t, k); var ok = Valid(v, k);
                tb.BorderBrush = Ui.B(!ok ? C.Red : changed ? C.Accent : C.Edge);
                if (!ok) note.Children.Add(Ui.T("Numbers only", 12, C.Red));
                if (v != g.Now[k])
                {
                    note.Children.Add(Ui.T(g.Now[k].Length > 0 ? "Now: " + g.Now[k] : "Empty now", 12, C.Dim).VA(VerticalAlignment.Center));
                    note.Children.Add(Use(g.Now[k].Length > 0 ? "Keep it" : "Leave empty", "Keep the old " + TagFields.Names[k].ToLowerInvariant(), g.Now[k]));
                }
                if (g.Sug[k].Length > 0 && g.Sug[k] != g.Now[k] && v != g.Sug[k])
                {
                    note.Children.Add(Ui.T("Suggested: " + g.Sug[k], 12, C.Dim).VA(VerticalAlignment.Center));
                    note.Children.Add(Use("Use it", "Use the suggested " + TagFields.Names[k].ToLowerInvariant(), g.Sug[k]));
                }
            }
            void Set(string value) { SetEdit(t, g, k, value); Note(); typed?.Invoke(); }
            Note();
            tb.TextChanged += (_, _) => { if ((tb.Text ?? "").Trim() != Value(g, t, k)) Set(tb.Text ?? ""); };
            tb.KeyDown += (_, e) =>
            {
                // Enter goes on to the next field, and after the last one to the next file; with Ctrl it saves and goes on
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) { SaveAndNext(s, t, focus: true); return; }
                if (k + 1 < TagFields.Count) { var next = grid.Children.OfType<StackPanel>().Select(c => c.Children[0]).OfType<TextBox>().ElementAt(k + 1); next.Focus(); next.SelectAll(); }
                else Step(s, 1, focus: true);
            };
            Keep(tb, t.Path, k);
        }

        var both = Ui.Primary("Save and next", () => SaveAndNext(s, t), null, 13).Name("Save and next").Tip("Ctrl + Enter while typing");
        var save = Ui.Secondary("Save this file", () => Apply(s, t), null, 13).Name("Save this file");
        var prev = Ui.Secondary("Previous file", () => Step(s, -1), null, 13).Name("Previous file"); var nextFile = Ui.Secondary("Next file", () => Step(s, 1), null, 13).Name("Next file");
        static void Can(Button b, bool on) { b.IsEnabled = on; b.Opacity = on ? 1 : 0.5; }
        void Show() { var any = PendingOf(s, t) != null; Can(save, any); Can(both, any || Next(s, 1) >= 0); }
        Show(); typed += Show;
        Can(prev, Next(s, -1) >= 0); Can(nextFile, Next(s, 1) >= 0);
        var many = s.TagTracks.Count > 1;
        return Ui.Col(18, grid, Ui.Wrap(8, 8, many ? both : null, save, many ? prev : null, many ? nextFile : null).M(84, 0, 0, 0));
    }
    static int caret; static bool all;

    /// <summary>The next (or previous) ticked file, or -1.</summary>
    static int Next(AppState s, int d)
    {
        for (int i = s.TagPick + d; i >= 0 && i < s.TagTracks.Count; i += d) if (!s.TagSkip.Contains(s.TagTracks[i].Path)) return i;
        return -1;
    }

    static void Step(AppState s, int d, bool focus = false)
    {
        var i = Next(s, d); if (i < 0) return;
        s.TagPick = i; editing = focus ? (s.TagTracks[i].Path, 0) : null; all = focus; s.Touch();
        // the list follows
        MainWindow.AfterRestore = () => shown?.Reveal(s.TagPick);
        if (s.Immediate) { MainWindow.AfterRestore?.Invoke(); MainWindow.AfterRestore = null; }
    }
    static VirtualRows? shown;

    /// <summary>Saves this file and goes on to the next ticked one. Stays when it couldn't be saved.</summary>
    static void SaveAndNext(AppState s, Track t, bool focus = false) { if (Apply(s, t)) Step(s, 1, focus); }

    static void SetEdit(Track t, TagGuess g, int k, string value)
    {
        if (!Off.TryGetValue(t.Path, out var o)) Off[t.Path] = o = new();
        if (!Edits.TryGetValue(t.Path, out var e)) Edits[t.Path] = e = new();
        e.Remove(k); o.Remove(k);
        // the same as in the file or as suggested needs no note of its own
        if (value.Trim() == g.Now[k]) { if (g.Sug[k] != g.Now[k]) o.Add(k); }
        else if (value.Trim() != g.Sug[k]) e[k] = value;
        if (e.Count == 0) Edits.Remove(t.Path);
        if (o.Count == 0) Off.Remove(t.Path);
    }

    // ------------------------------------------------------------ actions

    /// <summary>Adds the other files of the same folders and turns every suggestion on.</summary>
    static void AutoTag(AppState s)
    {
        var folders = s.TagTracks.Select(t => t.Folder).Where(f => f != null).Distinct().ToList();
        var all = s.TagTracks.ToList();
        foreach (var f in folders) foreach (var t in f.Files) if (!all.Contains(t)) all.Add(t);
        var cur = s.TagTracks.Count > 0 ? s.TagTracks[Math.Clamp(s.TagPick, 0, s.TagTracks.Count - 1)] : null;
        s.TagTracks = all;
        s.TagPick = cur != null ? Math.Max(0, all.IndexOf(cur)) : 0;
        foreach (var t in all) Off.Remove(t.Path);
        s.TagSkip.ExceptWith(all.Select(t => t.Path));
        var n = Count(Pending(s));
        s.ShowToast(n > 0
            ? new Notice("info", "Using every suggestion", Fmt.Plural(n, "change", "changes") + " ready in " + Fmt.Plural(all.Count, "file", "files"))
            : new Notice("ok", "Nothing to suggest", "These files are tagged as well as their names and folders allow"));
    }

    /// <summary>Writes the changes of all ticked files, or of one, renames them if that is on, then rescans quietly. False when something failed.</summary>
    public static bool Apply(AppState s, Track? only = null)
    {
        var todo = only == null ? Pending(s) : PendingOf(s, only) is { } one ? new() { one } : new();
        if (todo.Count == 0) return true;
        int files = 0, fields = 0;
        var failed = new List<string>(); var renamed = new List<(string Key, string Old)>();
        foreach (var (t, vals, name) in todo)
        {
            var was = t.Path;
            try
            {
                if (vals.Count > 0) { TagWriter.Write(t.Path, vals); files++; fields += vals.Count; }
                Off.Remove(was); Edits.Remove(was);
                if (name != null) { var old = t.FileName; Rename(s, t, name); renamed.Add((t.Key, old)); }
            }
            catch (Exception e) { failed.Add(t.FileName + ": " + e.Message); }
            NowCache.Remove(was); GuessCache.Remove(was);
        }
        if (renamed.Count > 0) s.P.Data.Save();
        editing = null;
        s.Rescan(quiet: true);
        var done = string.Join(", ", new[] { fields > 0 ? Fmt.Plural(fields, "field", "fields") + " written" : null, renamed.Count > 0 ? Fmt.Plural(renamed.Count, "file", "files") + " renamed" : null }.OfType<string>());
        if (failed.Count == 0)
            s.ShowToast(new Notice("ok", files > 0 ? "Saved tags in " + Fmt.Plural(files, "file", "files") : "Saved", done, renamed.Count > 0 ? "Undo renaming" : null, renamed.Count > 0 ? () => Unrename(s, renamed) : null, Ms: renamed.Count > 0 ? 9000 : 3200));
        else
            s.ShowToast(new Notice("miss", "Couldn't save " + Fmt.Plural(failed.Count, "file", "files"), failed[0] + (done.Length > 0 ? " · " + done : ""), Ms: 7000));
        return failed.Count == 0;
    }

    static void Rename(AppState s, Track t, string name)
    {
        var was = t.Path; var key = t.Key;
        FileRenamer.Rename(t, name, s.Lib, s.P.Data);
        s.FilesMoved++;
        if (s.TagSkip.Remove(was)) s.TagSkip.Add(t.Path);
        if (s.TagOrder.Remove(key, out var i)) s.TagOrder[t.Key] = i;
    }

    static void Unrename(AppState s, List<(string Key, string Old)> list)
    {
        var bad = 0;
        foreach (var (key, old) in list)
            try { if (s.Lib.Find(key) is { } t && t != s.P.Cur) Rename(s, t, old); else bad++; } catch (Exception e) { bad++; Log.Error("undo renaming", e); }
        s.P.Data.Save(); s.Rescan(quiet: true);
        s.ShowToast(bad == 0 ? new Notice("ok", "Old names are back", Fmt.Plural(list.Count, "file", "files")) : new Notice("miss", "Couldn't rename " + Fmt.Plural(bad, "file", "files") + " back", "Moved, or in the player now"));
        s.Touch();
    }
}
