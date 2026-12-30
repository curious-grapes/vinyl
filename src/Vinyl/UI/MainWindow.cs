using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vinyl.Core;
using Vinyl.UI.Views;

namespace Vinyl.UI;

public sealed class MainWindow : Window
{
    public AppState S { get; }
    readonly Footer footer;
    readonly TextBox search;
    // the page, and what floats above it: opening a menu leaves the page alone
    readonly Panel host = new(), over = new();
    readonly Ambient ambient = new();
    readonly DispatcherTimer clock;
    string lastPage = "", lastTab = "";
    readonly Placement place;

    public MainWindow(AppState s)
    {
        S = s;
        Title = "Vinyl";
        ThemeService.Apply(s.S.Theme);
        FontFamily = Ui.Font;
        FontSize = 15;
        MinWidth = 960; MinHeight = 540;
        Width = s.S.WinW; Height = s.S.WinH;
        // started in mini mode: no full-size minimum (Boot re-enters mini to size the window)
        if (s.Mini) { MinWidth = 0; MinHeight = 0; }
        var root = new Panel { Children = { ambient, host, over } };
        Content = root;
        // Vinyl draws its own title bar; Windows still does resizing, snapping and the shadow
        ExtendClientAreaToDecorationsHint = true;
        ExtendClientAreaChromeHints = Avalonia.Platform.ExtendClientAreaChromeHints.NoChrome;
        ExtendClientAreaTitleBarHeightHint = -1;
        if (OperatingSystem.IsLinux()) Linux.OwnFrame(this, root, () => !s.Mini);
        footer = new Footer(s);
        search = Shell.MakeSearchBox(s);
        place = new Placement(this, s);
        Paint();

        s.Changed += Rebuild;
        s.OverChanged += RebuildOver;
        s.BarChanged += () => footer.UpdateVolume();
        s.ThemeChanged += () => { ThemeService.Apply(s.S.Theme); Paint(); Rebuild(); };
        s.PosChanged += () => footer.UpdatePos();
        s.MiniChanged += (mini, art) => place.Fit(mini, art);
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(s.W - e.NewSize.Width) < 0.5 && Math.Abs(s.H - e.NewSize.Height) < 0.5) return;
            s.W = e.NewSize.Width; s.H = e.NewSize.Height; s.Touch();
            Dispatcher.UIThread.Post(s.FlushNow, DispatcherPriority.Send); // before the next frame
        };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            S.Mods = e.KeyModifiers;
            // a click elsewhere leaves the search box, so Space is play and pause again
            if (search.IsFocused && e.Source is Visual v && !v.GetSelfAndVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains("field"))) FocusManager?.ClearFocus();
            usedScroller = (e.Source as Visual)?.GetSelfAndVisualAncestors().OfType<ScrollViewer>().FirstOrDefault(v => v.Tag is string)?.Tag as string ?? usedScroller;
            var k = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
            if (k == PointerUpdateKind.XButton1Pressed) { S.Back(); e.Handled = true; }
            else if (k == PointerUpdateKind.XButton2Pressed) { S.Forward(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
        PropertyChanged += (_, e) =>
        {
            // a maximized window reaches a few pixels past the screen edges
            if (e.Property == OffScreenMarginProperty || e.Property == WindowStateProperty) { root.Margin = OffScreenMargin; if (e.Property == WindowStateProperty) S.Touch(); }
        };
        s.Copy = async text => { try { if (Clipboard is { } cb) await cb.SetTextAsync(text); } catch { } };

        clock = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => Tick());
        clock.Start();
        Opened += (_, _) => DarkTitleBar();
        Closing += (_, e) =>
        {
            SaveWindow();
            if (s.S.CloseToTray && !Quitting && HideToTray != null && e.CloseReason == WindowCloseReason.WindowClosing) { e.Cancel = true; HideToTray(); }
        };
        Rebuild();
    }

    /// <summary>Set by the tray: hides the window there. Null when there is no tray icon.</summary>
    public Action? HideToTray;
    /// <summary>Set by the tray: brings the window back from there.</summary>
    public Action? ShowFromTray;
    /// <summary>To the front, from wherever it is.</summary>
    public void ComeBack()
    {
        if (ShowFromTray != null) { ShowFromTray(); return; }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
    /// <summary>Ctrl+Q: ends Vinyl, whatever the close button does.</summary>
    public void Quit() { Quitting = true; Close(); }
    /// <summary>Ctrl+W: the window goes, the music stays.</summary>
    public void Away() { SaveWindow(); if (HideToTray != null) HideToTray(); else WindowState = WindowState.Minimized; }
    public bool Quitting;

    public void Tick()
    {
        if (S.P.Tick()) { footer.UpdatePos(); S.FirePos(); }
    }

    // ------------------------------------------------------------ building

    public void Rebuild()
    {
        S.NoteVisit();
        var pal = S.S.Ambient || S.S.Accent == "cover" ? Palette.Of(S.P.Cur) : null;
        AccentService.UseCover(S, pal);
        ambient.Show(S.S.Ambient ? pal : null, !Covers.Sync);
        ambient.IsVisible = !S.Mini;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var offsets = Remember();
        var page = S.PageKey; var tab = S.Tab;
        var keepMain = page == lastPage; var keepQ = tab == lastTab;
        lastPage = page; lastTab = tab;
        var typing = search.IsFocused; var caret = search.CaretIndex;
        host.Children.Clear();
        if (S.Mini) host.Children.Add(MiniView.Build(S));
        else host.Children.Add(Frame());
        if (!keepMain && page != "" && !Covers.Sync && content != null && !S.Mini) FadeIn(content);
        RebuildOver();
        Restore(offsets, keepMain, keepQ);
        if (S.Ask == null && S.Menu == null && typing && search.GetVisualRoot() != null) { search.Focus(); search.CaretIndex = Math.Min(caret, search.Text?.Length ?? 0); }
        AfterRestore?.Invoke(); AfterRestore = null;
        Log.Time("draw " + S.View + (S.Mini ? " (mini)" : ""), clock.Elapsed.TotalMilliseconds);
    }

    /// <summary>Set by a page while it is built: runs once its scrollers are back at their place, before anything is on screen.</summary>
    public static Action? AfterRestore;

    (object? Toast, object? Info, object? Ask, object? Menu, bool Mini, double W, double H, bool Light) shownOver;
    /// <summary>Menu, toast and cards.</summary>
    void RebuildOver()
    {
        var now = (S.Toast, S.Info, S.Ask, S.Menu, S.Mini, S.W, S.H, C.Light);
        if (now.Equals(shownOver) && S.Menu?.Again == null) return;
        shownOver = now;
        over.Children.Clear();
        if (S.Toast != null && !S.Mini) over.Children.Add(Shell.Toast(S));
        if (S.Info != null && !S.Mini) over.Children.Add(Shell.InfoCard(S));
        if (S.Ask != null) over.Children.Add(Shell.NameCard(S));
        if (S.Menu != null) over.Children.Add(Menus.Overlay(S));
        if (S.Ask is { } ask && S.Menu == null) ask.Box.Focus();
    }

    /// <summary>The parts that are made once and live as long as the window.</summary>
    void Paint()
    {
        Background = Ui.B(C.Bg); Foreground = Ui.B(C.Text); search.Foreground = Ui.B(C.Text);
        DarkTitleBar();
    }

    Control? content;

    /// <summary>A new page comes in with a short fade and rise.</summary>
    static void FadeIn(Control c)
    {
        var y = new TranslateTransform(0, 8); c.RenderTransform = y; c.Opacity = 0;
        var t0 = DateTime.UtcNow;
        void Step(TimeSpan _)
        {
            var k = Math.Min(1, (DateTime.UtcNow - t0).TotalSeconds / 0.18); var e = 1 - Math.Pow(1 - k, 3);
            c.Opacity = e; y.Y = 8 * (1 - e);
            if (k < 1) { if (TopLevel.GetTopLevel(c) is { } top) top.RequestAnimationFrame(Step); else { c.Opacity = 1; y.Y = 0; } }
            else c.RenderTransform = null;
        }
        Dispatcher.UIThread.Post(() => { if (TopLevel.GetTopLevel(c) is { } top) top.RequestAnimationFrame(Step); else { c.Opacity = 1; c.RenderTransform = null; } }, DispatcherPriority.Loaded);
    }

    static Border Panel_(Control? child) => new() { Background = Ui.B(C.Panel), CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = child };

    Control Frame()
    {
        var g = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions(S.SideW + ",*" + (S.Docked ? "," + (AppState.QueueW + 8) : ",0")),
            RowDefinitions = new RowDefinitions(AppState.TitleH + ",*," + S.FootH),
        };
        void Put(Control c, int col, int row, int span = 1) { Grid.SetColumn(c, col); Grid.SetRow(c, row); Grid.SetColumnSpan(c, span); g.Children.Add(c); }
        Put(Shell.TitleBar(S, search, this), 0, 0, 3);
        if (S.ShowSide) Put(Shell.Sidebar(S), 0, 1);

        content = BuildContent();
        var main = new DockPanel { LastChildFill = true };
        if (Shell.StatusStrip(S) is { } strip) main.Children.Add(strip.Dock(Avalonia.Controls.Dock.Top));
        if (Shell.Header(S) is { } head) main.Children.Add(head.Dock(Avalonia.Controls.Dock.Top));
        main.Children.Add(content);
        Put(Panel_(main).M(0, 0, 8, 0), 1, 1);
        if (S.ShowQueue)
        {
            var q = QueuePanel.Build(S);
            if (S.Docked) Put(Panel_(q).M(0, 0, 8, 0), 2, 1);
            else Put(new Border
            {
                Width = 360, Margin = new Thickness(0, 8, 16, 8), HorizontalAlignment = HorizontalAlignment.Right, Background = Ui.B(C.Pop), BorderBrush = Ui.B(C.PopEdge), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), BoxShadow = Ui.Sh("0 14 40 0 #80000000"), Child = q, ClipToBounds = true,
            }, 1, 1);
        }
        Put(footer.Build(), 0, 2, 3);
        return g;
    }

    Control BuildContent()
    {
        if (S.Q.Length > 0) return SearchView.Build(S);
        return S.View switch
        {
            "folders" => FoldersView.Build(S),
            "albums" => AlbumsView.Build(S),
            "flow" => CoverFlowView.Build(S),
            "songs" or "favs" or "recent" or "most" => SongsView.Build(S),
            "settings" => SettingsView.Build(S),
            "eq" => EqualizerView.Build(S),
            "tags" => TagEditorView.Build(S),
            _ => FoldersView.Build(S),
        };
    }

    // ------------------------------------------------------------ scroll positions survive rebuilds of the same page

    List<(string tag, Vector off)> Remember()
    {
        var list = new List<(string, Vector)>();
        foreach (var sv in host.GetVisualDescendants().OfType<ScrollViewer>())
            if (sv.Tag is not string t) continue;
            else if (t.StartsWith("sr:")) list.Add((t, sv.Offset));
            else if (t.StartsWith("fv:")) sideOffsets[t] = sv.Offset;
        return list;
    }

    /// <summary>Folder columns ("fv:" and a name) keep their place also while another page is open.</summary>
    readonly Dictionary<string, Vector> sideOffsets = new();

    /// <summary>Lays the new page out and scrolls it to where the old one was, before the first frame of it is drawn. Doing this
    /// after that frame made lists jump to the top and back.</summary>
    void Restore(List<(string tag, Vector off)> offsets, bool keepMain, bool keepQ)
    {
        VirtualRows.Hold();
        try
        {
            host.UpdateLayout();
            Put();
            host.UpdateLayout();
        }
        finally { VirtualRows.Release(); }

        void Put()
        {
            var seen = new Dictionary<string, int>();
            var olds = offsets.GroupBy(o => o.tag).ToDictionary(g => g.Key, g => g.Select(x => x.off).ToList());
            foreach (var sv in host.GetVisualDescendants().OfType<ScrollViewer>())
            {
                if (sv.Tag is not string t) continue;
                if (t.StartsWith("fv:")) { if (sideOffsets.TryGetValue(t, out var side)) sv.Offset = side; continue; }
                if (!t.StartsWith("sr:")) continue;
                // a new page resets only its main scroller (and a new tab the queue); other scrollers keep their place
                var keep = t == "sr:q" ? keepQ : t == "sr:main" ? keepMain : true;
                if (!keep || !olds.TryGetValue(t, out var list)) continue;
                var i = seen.TryGetValue(t, out var n) ? n : 0; seen[t] = i + 1;
                if (i < list.Count) sv.Offset = list[i];
            }
        }
    }

    // ------------------------------------------------------------ keys

    string? usedScroller;
    /// <summary>The list that Page Up and Page Down move: the one under the pointer, else the one with the focus or the last click, else the biggest.</summary>
    ScrollViewer? PageScroller(Visual? focused)
    {
        static bool Can(ScrollViewer v) => v.IsEffectivelyVisible && v.Extent.Height > v.Viewport.Height + 1;
        if (S.Menu != null) return over.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault(Can);
        var all = host.GetVisualDescendants().OfType<ScrollViewer>().Where(v => v.Tag is string && Can(v)).ToList();
        var pages = all.Where(v => (string)v.Tag! != "sr:side").ToList(); // the sidebar only when there is nothing else
        if (S.View == "flow" && S.Q.Length == 0 && !S.Mini) // the covers turn, unless a list is clearly meant
            return pages.FirstOrDefault(v => v.IsPointerOver) ?? pages.FirstOrDefault(v => focused != null && v.IsVisualAncestorOf(focused)) ?? pages.FirstOrDefault(v => (string)v.Tag! == "sr:cfback");
        return pages.FirstOrDefault(v => v.IsPointerOver)
            ?? pages.FirstOrDefault(v => focused != null && v.IsVisualAncestorOf(focused))
            ?? pages.FirstOrDefault(v => (string)v.Tag! == usedScroller)
            ?? pages.MaxBy(v => v.Bounds.Width * v.Bounds.Height) ?? all.FirstOrDefault();
    }

    void OnKey(object? sender, KeyEventArgs e)
    {
        S.Mods = KeyModifiers.None; // Enter on a focused row always plays
        var focused = FocusManager?.GetFocusedElement();
        var inText = focused is TextBox;
        var ctrl = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (ctrl && !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (e.Key == Key.Q) { e.Handled = true; Quit(); return; }
            if (e.Key == Key.W) { e.Handled = true; Away(); return; }
        }
        if (S.Ask is { } ask && S.Menu == null)
        {
            if (e.Key == Key.Escape) { S.CloseCard(); e.Handled = true; }
            else if (e.Key == Key.Enter && focused == ask.Box) { ask.Done(ask.Box.Text ?? ""); e.Handled = true; }
            return;
        }
        // search results: Up and Down pick, Enter and Space play. Left and Right stay with the text; Space types until a result was picked
        if (S.Q.Length > 0 && S.Menu == null && S.Info == null && !ctrl && (focused == search || !inText))
        {
            switch (e.Key)
            {
                case Key.Down: SearchView.Move(S, 1); e.Handled = true; return;
                case Key.Up: SearchView.Move(S, -1); e.Handled = true; return;
                case Key.PageDown: SearchView.Move(S, 8); e.Handled = true; return;
                case Key.PageUp: SearchView.Move(S, -8); e.Handled = true; return;
                case Key.Enter when focused == search || focused is not Button: SearchView.Enter(S); if (S.Q.Length == 0) FocusManager?.ClearFocus(); e.Handled = true; return;
                case Key.Space when S.SearchNav: SearchView.Space(S); e.Handled = true; return;
                case Key.Left or Key.Right or Key.Home or Key.End when focused == search: S.SearchNav = false; return;
            }
        }
        // lists: a screen up or down, also while a text box has the keys
        if (S.Info == null && !ctrl && !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && (e.Key is Key.PageDown or Key.PageUp || e.Key is Key.Home or Key.End && !inText && focused is not RangeBar))
        {
            var down = e.Key is Key.PageDown or Key.End; var far = e.Key is Key.Home or Key.End;
            if (PageScroller(focused as Visual) is { } sv)
            {
                var step = far ? sv.Extent.Height : Math.Max(40, sv.Viewport.Height - 50); // a row or so stays in sight
                sv.Offset = sv.Offset.WithY(Math.Clamp(sv.Offset.Y + (down ? step : -step), 0, Math.Max(0, sv.Extent.Height - sv.Viewport.Height)));
                e.Handled = true; return;
            }
            if (S.View == "flow" && S.Q.Length == 0 && S.Menu == null && !S.Mini) { CoverFlowView.Go(S, far ? down ? int.MaxValue : 0 : S.Cf + (down ? 5 : -5)); e.Handled = true; return; }
        }
        if (inText)
        {
            if (e.Key == Key.Escape) { if (focused == search && string.IsNullOrEmpty(search.Text)) FocusManager?.ClearFocus(); /* the second one leaves the box */ S.SetQuery(""); search.Text = ""; e.Handled = true; }
            return;
        }
        var p = S.P;
        if (S.Menu != null && e.Key != Key.Escape) return; // the open menu has the keys
        if (S.Info != null) { if (e.Key == Key.Escape) { S.CloseCard(); e.Handled = true; } return; }
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        switch (e.Key)
        {
            // Windows sends these to MediaControls; here only when that isn't there
            case Key.MediaPlayPause when !MediaControls.Active && S.S.MediaKeys: p.TogglePlay(); e.Handled = true; break;
            case Key.MediaNextTrack when !MediaControls.Active && S.S.MediaKeys: p.Next(); e.Handled = true; break;
            case Key.MediaPreviousTrack when !MediaControls.Active && S.S.MediaKeys: p.Prev(); e.Handled = true; break;
            case Key.Left when alt: S.Back(); e.Handled = true; break;
            case Key.Right when alt: S.Forward(); e.Handled = true; break;
            case Key.BrowserBack: S.Back(); e.Handled = true; break;
            case Key.BrowserForward: S.Forward(); e.Handled = true; break;
            case Key.OemComma when ctrl: S.ToggleSettings(); e.Handled = true; break;
            case Key.Up when ctrl: p.SetVolume(Math.Min(100, p.Volume + 5)); e.Handled = true; break;
            case Key.Down when ctrl: p.SetVolume(Math.Max(0, p.Volume - 5)); e.Handled = true; break;
            case Key.A when ctrl && S.IsListView && S.Q.Length == 0: S.Picked.UnionWith(S.ListRows()); S.Touch(); e.Handled = true; break;
            case Key.Q when !ctrl: S.ToggleQueue(); e.Handled = true; break;
            case Key.M when !ctrl: if (S.Mini) S.ExitMini(); else S.ToMini(); e.Handled = true; break;
            case Key.S when !ctrl: p.ToggleShuffle(); e.Handled = true; break;
            case Key.R when !ctrl: p.CycleRepeat(); e.Handled = true; break;
            case >= Key.D1 and <= Key.D7 when ctrl: var pages = S.NavPages.ToList(); if (e.Key - Key.D1 < pages.Count) S.GoView(pages[e.Key - Key.D1].Key); e.Handled = true; break;
            case Key.Space: p.TogglePlay(); e.Handled = true; break;
            case Key.Enter when S.View == "flow" && S.Q.Length == 0 && focused is not Button: CoverFlowView.Flip(S); e.Handled = true; break;
            case Key.Right when S.View == "flow" && S.Q.Length == 0 && !ctrl: CoverFlowView.Go(S, S.Cf + 1); e.Handled = true; break;
            case Key.Left when S.View == "flow" && S.Q.Length == 0 && !ctrl: CoverFlowView.Go(S, S.Cf - 1); e.Handled = true; break;
            case Key.Right when ctrl: p.Next(); e.Handled = true; break;
            case Key.Left when ctrl: p.Prev(); e.Handled = true; break;
            case Key.Right when focused is not RangeBar: p.Seek(Math.Min((p.Cur?.Seconds ?? 1) - 1, p.Pos + 5)); e.Handled = true; break;
            case Key.Left when focused is not RangeBar: p.Seek(Math.Max(0, p.Pos - 5)); e.Handled = true; break;
            case Key.F when ctrl: search.Focus(); e.Handled = true; break;
            case Key.L when !ctrl: if (p.Cur != null) S.ToggleFav(p.Cur); e.Handled = true; break;
            case Key.Escape: if (S.Menu != null) { S.CloseMenu(); e.Handled = true; break; } if (S.Q.Length > 0) S.SetQuery(""); else { S.CfFlip = false; S.OpenAlbum = S.View == "albums" ? null : S.OpenAlbum; S.Picked.Clear(); } S.Touch(); e.Handled = true; break;
        }
    }

    void SaveWindow()
    {
        place.Save();
        S.S.LastView = AppState.Pages.Any(x => x.Key == S.View) ? S.View : S.S.LastView;
        S.S.FlowAlbum = S.FlowAlbum ?? S.S.FlowAlbum;
        S.P.SaveTo(S.S);
        S.S.Save();
    }

    /// <summary>Position, size and state the full window has or will come back to.</summary>
    public Placement Place => place;

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    void DarkTitleBar()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            var h = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (h == IntPtr.Zero) return;
            int on = C.Light ? 0 : 1;
            if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
        }
        catch { }
    }
}
