using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>The player bar. Rebuilt on state changes; the clock and seek bar update in place.</summary>
public sealed class Footer
{
    readonly AppState s;
    TextBlock? posText;
    RangeBar? seek, volBar;
    Button? mute;
    /// <summary>The line is 4 px, what takes the pointer is this high: right up to the buttons above it, never over them.</summary>
    public const double SeekHeight = 22;

    public Footer(AppState s) { this.s = s; }

    public void UpdatePos()
    {
        var t = s.P.Cur;
        if (posText == null || seek == null || t == null) return;
        posText.Text = Fmt.Time(s.P.Pos);
        seek.Maximum = Math.Max(1, t.Seconds);
        seek.SetValue(s.P.Pos);
    }

    /// <summary>Volume and mute changed: nothing else on the page has to be drawn for that.</summary>
    public void UpdateVolume()
    {
        if (volBar == null) return;
        volBar.SetValue(s.P.Muted ? 0 : s.P.Volume);
        ShowVolume();
    }
    void ShowVolume()
    {
        var vol = s.P.Muted ? 0 : s.P.Volume;
        var spk = new Canvas { Width = 24, Height = 24 };
        void Add(string d) => spk.Children.Add(new Avalonia.Controls.Shapes.Path { Data = Icons.Geo(Icons.Get(d)), StrokeThickness = 1.7, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round, Stroke = Ui.B(C.Dim2) });
        Add("speaker");
        if (vol > 0) Add("wave1"); if (vol > 33) Add("wave2"); if (vol > 66) Add("wave3"); if (vol == 0) Add("mutex");
        mute!.Content = Ui.Center(new Viewbox { Width = 19, Height = 19, Child = spk });
        mute.Name(s.P.Muted ? "Unmute" : "Mute"); ToolTip.SetTip(mute, vol + "%");
    }

    /// <summary>A mode button: accent and a dot under it when on.</summary>
    static Button Mode(string icon, bool on, Action go, string name, string tip, string? badge = null)
    {
        var p = new Panel { Children = { Ui.Center(Ui.Icon(icon, 17, null, 1.7)) } };
        if (on) p.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = Ui.B(C.Accent), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
        if (badge != null) p.Children.Add(new TextBlock { Text = badge, FontSize = 9.5, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 4, 0) });
        return Ui.Btn(p, go, null, 17, null, on ? C.Accent : C.Dim2, "ghost", tip).Name(name).W(34).Hgt(34);
    }

    public Control Build()
    {
        var p = s.P; var t = p.Cur; var wide = s.W >= 1100; var coverPx = s.Compact ? 48 : 60;

        // ---- left: cover (to the mini player), title, artist, heart
        var cover = Ui.Btn(Ui.Cover(t, coverPx, 6), s.ToMini, null, 6, null, null, null, "Mini player").Name("Switch to the mini player");
        cover.Width = coverPx; cover.Height = coverPx;
        var title = Ui.T(t?.Title ?? "Nothing playing", 14, C.Text, FontWeight.SemiBold);
        var sub = Ui.Btn(Ui.T(t == null ? "Pick a song to start" : t.Artist, 13, C.Dim), s.GoPlaying, null, 0, null, null, null, t == null ? null : "Show " + (t.Album?.Name ?? t.Folder.Name)).Name("Show the playing album");
        sub.HorizontalAlignment = HorizontalAlignment.Left;
        var fav = p.IsFav(t);
        var heart = Ui.Btn(Ui.Center(Ui.Heart(fav, 17, C.Dim2)), () => { if (t != null) s.ToggleFav(t); }, null, 16, null, null, "heart").Name(fav ? "Remove from Favourites" : "Add to Favourites").W(32).Hgt(32);
        heart.IsVisible = t != null;
        var left = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), ColumnSpacing = 12 };
        var names = Ui.Col(1, title, sub); names.MaxWidth = wide ? 200 : 130; names.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(names, 1); Grid.SetColumn(heart, 2); heart.Margin = new Thickness(-4, 0, 0, 0);
        left.Children.Add(cover); left.Children.Add(names); left.Children.Add(heart);
        left.HorizontalAlignment = HorizontalAlignment.Left;

        // ---- centre: shuffle, transport, repeat, and the seek bar
        Button Skip(string icon, Action go, string name) => Ui.Btn(Ui.Center(Ui.Icon(icon, 18, null, 0, fill: true)), go, null, 18, null, C.Text, "ghost").Name(name).W(36).Hgt(36);
        var play = Ui.Btn(Ui.Center(Ui.Icon(p.Playing ? "pause" : "playfill", 18, null, 0, fill: true)), p.TogglePlay, C.Accent, 20, null, C.AccentText, "primary").Name(p.Playing ? "Pause" : "Play").W(40).Hgt(40);
        var transport = Ui.Row(8,
            Mode("shuffle", p.Shuffle, p.ToggleShuffle, "Shuffle", p.Shuffle ? "Shuffle is on" : "Shuffle"),
            Skip("prevmini", p.Prev, "Previous"), play, Skip("nextmini", () => p.Next(), "Next"),
            Mode("repeat", p.Repeat != "off", p.CycleRepeat, "Repeat: " + p.Repeat, p.Repeat switch { "one" => "Repeating this song", "all" => "Repeating all", _ => "Repeat is off" }, p.Repeat == "one" ? "1" : null));
        transport.HorizontalAlignment = HorizontalAlignment.Center;
        TextBlock Time(double v, TextAlignment a) { var x = Ui.T(Fmt.Time(v), 12, C.Dim, trim: false).Tnum(); x.Width = 40; x.TextAlignment = a; return x; }
        posText = Time(p.Pos, TextAlignment.Right);
        seek = new RangeBar { Maximum = Math.Max(1, t?.Seconds ?? 1), Value = p.Pos, Height = SeekHeight }.Name("Seek").After(seek);
        seek.Changed += v => posText!.Text = Fmt.Time(v);
        seek.Committed += v => p.Seek(v);
        var seekRow = Ui.HGrid("Auto,*,Auto", 8, posText, seek, Time(t?.Seconds ?? 0, TextAlignment.Left));
        seekRow.MaxWidth = 600;
        var centre = Ui.Col(1, transport, seekRow);
        centre.VerticalAlignment = VerticalAlignment.Center;

        // ---- right: what a click plays, volume, panels
        var sc = Scopes.Of(p.Scope);
        var scope = Ui.Btn(Ui.Row(6, Ui.Icon(sc.Icon, 17, null, 1.7), wide ? Ui.TI(sc.Name, 13) : null), p.CycleScope, null, 6, new Thickness(8, 0), C.Dim2, "ghost", "Clicking a song plays " + sc.Text + ". Click to change.").Name("Play scope: " + sc.Name);
        scope.Height = 34;

        mute = Ui.Btn(new Panel(), p.ToggleMute, null, 6, null, null, "ghost").W(34).Hgt(34);
        volBar = new RangeBar { Maximum = 100, Width = wide ? 100 : 72, Step = 1, Fill = Ui.B(C.Dim2) }.Name("Volume").After(volBar);
        volBar.Changed += v => { p.SetVolume((int)v, notify: false); ShowVolume(); };
        volBar.Committed += v => p.SetVolume((int)v);
        UpdateVolume();
        var volBox = Ui.Row(2, mute, volBar);
        volBox.Background = Brushes.Transparent;
        volBox.PointerWheelChanged += (_, e) => { p.SetVolume((p.Muted ? 0 : p.Volume) + (e.Delta.Y > 0 ? 5 : -5)); e.Handled = true; };

        var qOn = s.ShowQueue;
        var queue = Ui.IconBtn("queue", 34, 18, s.ToggleQueue, qOn ? C.Accent : C.Dim2, null, 6, "ghost", "Up Next and History  Q", 1.7).Name("Up next and history");
        var eq = Ui.IconBtn("sliders", 34, 18, () => { if (s.View == "eq") s.Back(); else s.OpenEq(); }, s.View == "eq" ? C.Accent : C.Dim2, null, 6, "ghost", "Equalizer", 1.7).Name("Equalizer");
        var right = Ui.Row(4, scope, wide ? eq : null, queue, volBox);
        right.HorizontalAlignment = HorizontalAlignment.Right;

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*," + Math.Clamp(s.W * 0.4, 330, 620).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",*"), ColumnSpacing = 12 };
        Grid.SetColumn(centre, 1); Grid.SetColumn(right, 2);
        left.VerticalAlignment = VerticalAlignment.Center; right.VerticalAlignment = VerticalAlignment.Center;
        g.Children.Add(left); g.Children.Add(centre); g.Children.Add(right);
        return new Border { Background = Brushes.Transparent, Padding = new Thickness(16, 0, 16, 2), Child = g }.Name("Player bar").OnContext(pt => s.OpenMenu(Menus.Player(s), pt, 480));
    }
}
