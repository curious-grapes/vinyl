using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Missing covers: looks for them online, shows what was found, and puts the ticked ones into the files.</summary>
public static class CoversView
{
    /// <summary>The search that runs or ran last.</summary>
    sealed class Job
    {
        public required AppState S; public required string Root; public required List<CoverWant> List;
        public readonly CancellationTokenSource Stop = new(); public readonly Dictionary<CoverWant, Bitmap?> Pics = new();
        public bool Looking = true, Writing; public int Written; public string? Problem;
        public int Asked => List.Count(w => w.State != "wait");
    }
    static Job? job;
    static Job? Of(AppState s) => job is { } j && j.S == s && j.Root == s.LibraryRoot ? j : null;
    public static bool Writing(AppState s) => Of(s) is { Writing: true };
    public static bool Busy(AppState s) => Of(s) is { } j && (j.Looking || j.Writing);

    // counting goes through the whole library, so it is kept until that changes
    static (Library? Lib, List<CoverWant> List) missing;
    static List<CoverWant> Missing(AppState s) { if (missing.Lib != s.Lib) missing = (s.Lib, CoverFinder.Missing(s.Lib)); return missing.List; }

    static string Count(List<CoverWant> l)
    {
        int al = l.Count(w => !w.IsSong), so = l.Count(w => w.IsSong);
        return string.Join(" and ", new[] { al > 0 ? Fmt.Plural(al, "album", "albums") : null, so > 0 ? Fmt.Plural(so, "single song", "single songs") : null }.OfType<string>());
    }

    /// <summary>The line in Settings, Library.</summary>
    public static Control Entry(AppState s)
    {
        var l = Missing(s); var j = Of(s); var busy = Busy(s);
        var b = Ui.Secondary(busy || j is { Looking: false } && j.List.Any(w => w.State == "found") ? "Show" : "Find", () => { if (!Busy(s) && !(Of(s)?.List.Any(w => w.State == "found") ?? false)) Start(s); s.SettingsTab = "covers"; s.Touch(); }, "image", 13).Name("Find missing covers");
        b.IsEnabled = l.Count > 0 || busy;
        return SettingsView.Row("Find missing covers", l.Count == 0 ? "Every song with a known artist has one"
            : "Looks for " + Count(l) + " at Deezer and iTunes. They get the artist and album or song name, nothing else. You choose what goes into your files.", b);
    }

    public static void Start(AppState s)
    {
        job?.Stop.Cancel();
        var j = job = new Job { S = s, Root = s.LibraryRoot, List = CoverFinder.Missing(s.Lib) };
        s.Touch();
        _ = Look(j);
    }

    static async Task Look(Job j)
    {
        var todo = new Queue<CoverWant>(j.List); var bad = 0; DateTime shown = default;
        async Task Worker()
        {
            while (todo.TryDequeue(out var w) && !j.Stop.IsCancellationRequested)
            {
                try { await CoverFinder.Find(w, j.Stop.Token); bad = 0; }
                catch (OperationCanceledException) { w.State = "wait"; return; }
                catch (Exception e)
                {
                    w.State = "failed";
                    if (++bad < 4) continue;
                    Log.Error("covers", e); j.Problem = "Deezer and iTunes can't be reached. Check the internet connection."; j.Stop.Cancel(); return;
                }
                if (w.Image is { } img)
                {
                    try { using var m = new MemoryStream(img); j.Pics[w] = Bitmap.DecodeToWidth(m, 112); } catch { w.Image = null; w.State = "none"; }
                }
                if ((DateTime.UtcNow - shown).TotalMilliseconds > 400) { shown = DateTime.UtcNow; Show(j); }
            }
        }
        // everything here runs on the window's thread between the waits, so nothing needs a lock
        await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Worker()));
        j.Looking = false; Log.Note("covers: " + j.List.Count(w => w.State == "found") + " of " + j.List.Count + " found"); Show(j);
    }
    static void Show(Job j) { if (job == j && j.S.View == "settings" && j.S.SettingsTab is "covers" or "library") j.S.Touch(); }

    // ------------------------------------------------------------ writing

    /// <summary>Puts the ticked covers into the files. The song that plays waits until it is over: changing its file could be heard.</summary>
    public static async Task Write(AppState s)
    {
        if (Of(s) is not { Looking: false, Writing: false } j) return;
        var todo = j.List.Where(w => w is { State: "found", On: true, Image: not null }).ToList();
        if (todo.Count == 0) return;
        j.Writing = true; j.Written = 0; s.Touch();
        var playing = s.P.Cur?.Path; var failed = 0; byte[]? later = null;
        foreach (var w in todo)
        {
            var paths = w.Files.Select(f => f.Path).ToList(); var img = w.Image!;
            if (paths.Contains(playing!)) { later = img; paths.Remove(playing!); }
            var (ok, no) = await Task.Run(() =>
            {
                int a = 0, b = 0;
                foreach (var p in paths) try { if (TagWriter.AddCover(p, img)) a++; } catch (Exception e) { b++; Log.Error("add cover", e); }
                return (a, b);
            });
            j.Written += ok; failed += no; w.State = no > 0 && ok == 0 && paths.Count > 0 ? "failed" : "done";
            Show(j);
        }
        j.Writing = false;
        if (later != null)
        {
            void Then() { if (s.P.Cur?.Path == playing) return; s.TrackStarted -= Then; Task.Run(() => { try { TagWriter.AddCover(playing!, later); } catch (Exception e) { Log.Error("add cover", e); } }).ContinueWith(_ => Dispatcher.UIThread.Post(() => s.Rescan(quiet: true))); }
            s.TrackStarted += Then;
        }
        s.Rescan(quiet: true);
        s.ShowToast(failed > 0 ? new Notice("miss", "Couldn't write " + Fmt.Plural(failed, "file", "files"), "They may be open in another program or read-only")
            : new Notice("ok", "Covers added to " + Fmt.Plural(j.Written + (later != null ? 1 : 0), "file", "files"), later != null ? "The song that plays gets its cover when it is over" : ""));
        s.Touch();
    }

    // ------------------------------------------------------------ page

    public static IEnumerable<Control> Rows(AppState s)
    {
        yield return SettingsView.BackRow(s);
        var j = Of(s);
        if (j == null)
        {
            yield return Entry(s);
            yield break;
        }
        var found = j.List.Where(w => w.State is "found").ToList(); var on = found.Where(w => w.On).ToList(); var files = on.Sum(w => w.Files.Count);
        var none = j.List.Count(w => w.State is "none" or "failed"); var done = j.List.Count(w => w.State == "done");
        Control button = j.Looking ? Ui.Secondary("Stop", () => { j.Stop.Cancel(); }, null, 13).Name("Stop looking")
            : found.Count == 0 && !j.Writing ? Ui.Secondary("Look again", () => Start(s), "rescan", 13).Name("Look again")
            : Ui.Primary("Add to " + Fmt.Plural(files, "file", "files"), () => _ = Write(s), null, 13).Name("Add covers to the files");
        if (!j.Looking && (j.Writing || found.Count > 0 && files == 0)) { button.IsEnabled = false; button.Opacity = 0.5; }
        var line = j.Problem ?? (j.Looking ? "Asked for " + j.Asked + " of " + j.List.Count + ", found " + found.Count
            : j.Writing ? "Writing… " + Fmt.Plural(j.Written, "file", "files") + " done"
            : string.Join(", ", new[] { found.Count > 0 ? found.Count + " found" : null, done > 0 ? done + " added" : null, none > 0 ? none + " not found" : null }.OfType<string>()) is { Length: > 0 } x ? x : "Nothing is missing");
        yield return SettingsView.Row("Missing covers", line + (found.Count > 0 && !j.Looking && !j.Writing ? ". Untick what is wrong, the rest goes into the files." : ""), button);
        if (j.Looking || j.Writing)
        {
            var part = j.Looking ? j.Asked / (double)Math.Max(1, j.List.Count) : done / (double)Math.Max(1, done + found.Count);
            yield return new Grid { ColumnDefinitions = new ColumnDefinitions($"{(part * 1000 + 1):0}*,{((1 - part) * 1000 + 1):0}*"), Height = 4, Children = { new Border { Background = Ui.B(C.Track), CornerRadius = new CornerRadius(2), [Grid.ColumnSpanProperty] = 2 }, new Border { Background = Ui.B(C.Accent), CornerRadius = new CornerRadius(2) } } }.M(0, 4, 0, 8);
        }
        var shown = j.List.Where(w => w.State != "wait").OrderBy(w => w.State switch { "found" => 0, "done" => 1, _ => 2 }).ToList();
        yield return new VirtualRows(shown.Count, 68, i => Line(s, j, shown[i])).M(-8, 8, 0, 0);
    }

    static Control Line(AppState s, Job j, CoverWant w)
    {
        var good = w.State is "found" or "done"; var pick = w.State == "found" && !j.Writing;
        var box = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.5), BorderBrush = Ui.B(w.On ? C.Accent : C.Dim), Background = Ui.B(w.On ? C.Accent : "#00000000"), Child = w.On ? Ui.Center(Ui.Icon("tick", 12, C.AccentText, 3.2)) : null, Opacity = w.State == "found" ? 1 : 0, VerticalAlignment = VerticalAlignment.Center };
        var art = new Border { Width = 52, Height = 52, CornerRadius = new CornerRadius(4), ClipToBounds = true, Background = Ui.B(C.Btn), Child = j.Pics.GetValueOrDefault(w) is { } b ? new Image { Source = b, Stretch = Stretch.UniformToFill } : Ui.Center(Ui.Icon("noimage", 18, C.Faint, 1.6)) };
        if (good) ToolTip.SetTip(art, w.FoundAs);
        var sub = w.Artist + ", " + Menus.Songs(w.Files.Count);
        var right = Ui.T(w.State switch { "found" => w.Source, "done" => "Added", "failed" => "Couldn't look", _ => "Not found" }, 13, w.State == "done" ? C.Green : C.Dim, trim: false);
        var g = Ui.HGrid("Auto,Auto,*,Auto", 14, box, art, Ui.Col(1, Ui.T(w.Name, 14, good ? C.Text : C.Dim2, FontWeight.Medium), Ui.T(sub, 13, C.Dim)).VA(VerticalAlignment.Center), right.VA(VerticalAlignment.Center));
        var row = Ui.Btn(g, pick ? () => { w.On = !w.On; s.Touch(); } : null, null, 6, new Thickness(8, 6), null, pick ? "row" : null).Name((w.State == "found" ? w.On ? "Use cover: " : "Leave out: " : right.Text + ": ") + w.Name);
        row.HorizontalAlignment = HorizontalAlignment.Stretch;
        return row.Hgt(64);
    }
}
