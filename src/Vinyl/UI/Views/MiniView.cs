using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The mini player: art (or giant initials) breathing behind the title, transport and seek.</summary>
public static class MiniView
{
    const string PrevD = "M6 5h2.5v14H6zM20 5 9.5 12 20 19z", NextD = "M15.5 5H18v14h-2.5zM4 5l10.5 7L4 19z", ExpandD = "M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7";

    /// <summary>Starts moving the window. Null on Windows, which does it by itself (replaced in tests).</summary>
    public static Action<Window, Control, PointerPressedEventArgs>? MoveWindow { get; set; } = OperatingSystem.IsLinux() ? Linux.MoveLater : null;

    public static Control Build(AppState s)
    {
        // on a picture the text is white in both themes
        using var _ = s.MiniArt ? C.AlwaysDark() : null;
        var p = s.P; var t = p.Cur;
        var root = new Panel { Background = Ui.B(s.MiniArt ? Ui.ColorOf(t) : C.Pop), ClipToBounds = true };
        var anim = new Anim(s);

        if (s.MiniArt)
        {
            root.Children.Add(Art(s, t, anim));
            root.Children.Add(new Border
            {
                IsHitTestVisible = false,
                Background = new LinearGradientBrush
                {
                    StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                    GradientStops =
                    {
                        new GradientStop(Color.FromArgb(115, 0, 0, 0), 0), new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.3),
                        new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.4), new GradientStop(Color.FromArgb(224, 0, 0, 0), 1),
                    },
                },
            });
        }

        var top = TopBar(s, anim);
        top.VerticalAlignment = VerticalAlignment.Top;
        var bottom = Bottom(s, anim);
        bottom.VerticalAlignment = VerticalAlignment.Bottom;
        root.Children.Add(top);
        root.Children.Add(bottom);
        anim.Attach(root);
        // it has no title bar: hold it anywhere but on a button or slider
        if (MoveWindow is { } move)
            root.PointerPressed += (_, e) => { if (!e.Handled && e.GetCurrentPoint(root).Properties.IsLeftButtonPressed && TopLevel.GetTopLevel(root) is Window w) move(w, root, e); };
        return root;
    }

    // ------------------------------------------------------------ art

    static Control Art(AppState s, Track? t, Anim anim)
    {
        var bmp = Covers.Get(t); // also songs without an album: their own picture
        Control content = bmp != null
            ? new Image { Source = bmp, Stretch = Stretch.UniformToFill }
            : new TextBlock
            {
                Text = t?.Album?.Ini ?? t?.Ini ?? "♪", FontFamily = Ui.HeadFont, FontWeight = FontWeight.Bold,
                FontSize = Math.Max(40, Math.Min(s.W, s.H) * 0.46), Foreground = Ui.B("rgba(255,255,255,0.22)"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
        if (t == null && content is TextBlock note)
        {
            // nothing playing: a smaller note in the free space above the title, so it doesn't run into it
            note.FontSize = Math.Max(32, Math.Min(s.W, s.H) * 0.26);
            note.VerticalAlignment = VerticalAlignment.Top;
            note.Margin = new Thickness(0, Math.Max(44, s.H * 0.16), 0, 0);
        }
        var box = new Border { Child = content, IsHitTestVisible = false, RenderTransformOrigin = RelativePoint.Center, ClipToBounds = false };
        anim.Breathe = new ScaleTransform(anim.BreatheScale(), anim.BreatheScale());
        box.RenderTransform = anim.Breathe;
        return box;
    }

    // ------------------------------------------------------------ top: level bars, next song, heart, art, back

    static Control TopBar(AppState s, Anim anim)
    {
        var p = s.P; var t = p.Cur;
        var bars = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Height = 14, VerticalAlignment = VerticalAlignment.Center };
        foreach (var _ in new[] { 0.9, 0.7, 1.1 })
        {
            var sc = new ScaleTransform(1, anim.BarScale(bars.Children.Count));
            anim.Bars.Add(sc);
            bars.Children.Add(new Border { Width = 3, Height = 14, Background = Ui.B(C.Accent), RenderTransformOrigin = new RelativePoint(0.5, 1, RelativeUnit.Relative), RenderTransform = sc });
        }
        bars.IsVisible = t != null;
        var next = Ui.T(p.NextUp() is { } nu ? "Next: " + nu.Title : "Up Next is empty", 13, C.Dim2);

        var fav = p.IsFav(t);
        var heart = Round(Ui.Heart(fav, 18, C.Strong), () => { if (t != null) s.ToggleFav(t); }, fav ? "Remove from Favourites" : "Add to Favourites", "heart");
        heart.IsVisible = t != null;
        var artLabel = s.MiniArt ? "Hide album art" : "Show album art";
        var art = Round(Ui.Icon(s.MiniArt ? "noimage" : "image", 17, C.Strong, 1.9), s.ToggleArt, artLabel).Tip(artLabel);
        var exit = Round(Ui.Icon(ExpandD, 17, C.Strong, 1.9), s.ExitMini, "Back to the full player").Tip("Back to the full player");

        var g = Ui.HGrid("Auto,*,Auto,Auto,Auto", 8, bars, next, heart, art, exit);
        g.Margin = new Thickness(14, 12);
        return g;
    }

    static Button Round(Control icon, Action click, string label, string? cls = null)
    {
        var b = Ui.Btn(Ui.Center(icon), click, C.Light ? C.Btn : "rgba(0,0,0,0.25)", 17, null, C.Strong, cls).Name(label);
        b.Width = 34; b.Height = 34;
        return b;
    }

    // ------------------------------------------------------------ bottom: title, seek, transport

    static Control Bottom(AppState s, Anim anim)
    {
        var p = s.P; var t = p.Cur;

        // title: scrolls back and forth when it doesn't fit
        var title = new TextBlock { Text = t?.Title ?? "Nothing playing", FontSize = 21, FontWeight = FontWeight.Bold, FontFamily = Ui.HeadFont, Foreground = Ui.B(C.Text) };
        anim.Marquee = new TranslateTransform();
        title.RenderTransform = anim.Marquee;
        anim.Title = title;
        var mq = new Canvas { Height = 25, Children = { title } };
        // clip sideways only, so descenders aren't cut
        mq.SizeChanged += (_, e) => mq.Clip = new RectangleGeometry(new Rect(0, -8, e.NewSize.Width, e.NewSize.Height + 16));
        anim.TitleBox = mq;
        var sub = Ui.T(t == null ? "Pick a song to start" : t.Artist + ", " + (t.Album?.Name ?? t.Folder.Name), 14, C.Dim2);

        var pos = Ui.T(Fmt.Time(p.Pos), 12, C.Dim2, trim: false);
        var dur = Ui.T(Fmt.Time(t?.Seconds ?? 0), 12, C.Dim2, trim: false);
        var seek = new RangeBar { Maximum = Math.Max(1, t?.Seconds ?? 1), Value = p.Pos, Height = 22, Margin = new Thickness(0, -3) }.Name("Seek");
        seek.Changed += v => pos.Text = Fmt.Time(v);
        seek.Committed += v => p.Seek(v);
        anim.OnPos = () =>
        {
            var c = s.P.Cur; if (c == null) return;
            if (!seek.Dragging) pos.Text = Fmt.Time(s.P.Pos);
            seek.Maximum = Math.Max(1, c.Seconds);
            seek.SetValue(s.P.Pos);
        };
        var seekRow = Ui.HGrid("Auto,*,Auto", 8, pos, seek, dur);

        var shufFg = p.Shuffle ? C.Accent : C.Dim;
        var shuffle = Ui.Btn(Ui.Center(Ui.Icon("shuffle", 20, null, 1.9)), p.ToggleShuffle, null, 22, null, shufFg, "ghost").Name("Shuffle").W(44).Hgt(44);
        var prev = Ui.Btn(Ui.Center(Ui.Icon(PrevD, 20, C.Text, 0, fill: true)), p.Prev, C.Ghost, 24, null, C.Text).Name("Previous").W(48).Hgt(48);
        var play = Ui.Btn(Ui.Center(Ui.Icon(p.Playing ? "pause" : "playfill", 24, C.AccentText, 0, fill: true)), p.TogglePlay, C.Accent, 30, null, C.AccentText, "primary").Name(p.Playing ? "Pause" : "Play").W(60).Hgt(60);
        var playWrap = new Border { CornerRadius = new CornerRadius(30), BoxShadow = Ui.Sh("0 6 18 0 #73000000"), Child = play };
        var next = Ui.Btn(Ui.Center(Ui.Icon(NextD, 20, C.Text, 0, fill: true)), () => p.Next(), C.Ghost, 24, null, C.Text).Name("Next").W(48).Hgt(48);
        var repIcon = new Panel { Children = { Ui.Center(Ui.Icon("repeat", 20, null, 1.9)) } };
        if (p.Repeat == "one") repIcon.Children.Add(new TextBlock { Text = "1", FontSize = 10, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 6, 0) });
        var repeat = Ui.Btn(repIcon, p.CycleRepeat, null, 22, null, p.Repeat == "off" ? C.Dim : C.Accent, "ghost").Name("Repeat: " + p.Repeat).W(44).Hgt(44);

        // justify-content: space-between
        var transport = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,*,Auto,*,Auto,*,Auto") };
        Control[] btns = { shuffle, prev, playWrap, next, repeat };
        for (int i = 0; i < btns.Length; i++) { Grid.SetColumn(btns[i], i * 2); btns[i].VerticalAlignment = VerticalAlignment.Center; transport.Children.Add(btns[i]); }

        var col = Ui.Col(10, Ui.Col(0, mq, sub), seekRow, transport);
        col.Margin = new Thickness(16, 0, 16, 14);
        return col;
    }

    // ------------------------------------------------------------ animations

    /// <summary>Drives the breathing art, the level bars and the title marquee from one frame loop.
    /// Their clocks are static, so a rebuild carries on where the last view left off.</summary>
    sealed class Anim
    {
        static double breatheT, barT, mqT, sincePause = 99;
        static bool wasPlaying = true;

        readonly AppState s;
        public ScaleTransform? Breathe;
        public readonly List<ScaleTransform> Bars = new();
        public TranslateTransform? Marquee;
        public TextBlock? Title;
        public Canvas? TitleBox;
        public Action? OnPos;
        bool live;
        TimeSpan? last;
        TopLevel? top;

        static readonly double[] BarDur = { 0.9, 0.7, 1.1 };

        public Anim(AppState s)
        {
            this.s = s;
            // a pause since the last build: the bars drop from here
            if (wasPlaying && !s.P.Playing) sincePause = 0;
            wasPlaying = s.P.Playing;
        }

        public void Attach(Control root)
        {
            void Pos() => OnPos?.Invoke();
            root.AttachedToVisualTree += (_, _) =>
            {
                s.PosChanged += Pos;
                top = TopLevel.GetTopLevel(root);
                live = true; last = null;
                top?.RequestAnimationFrame(Frame);
            };
            root.DetachedFromVisualTree += (_, _) => { s.PosChanged -= Pos; live = false; };
        }

        void Frame(TimeSpan now)
        {
            if (!live) return;
            // slow, small movements: every second frame of a 60 Hz screen is enough, and halves the work
            if (last is { } was && (now - was).TotalMilliseconds < 30) { top?.RequestAnimationFrame(Frame); return; }
            var dt = last is { } l ? Math.Clamp((now - l).TotalSeconds, 0, 0.1) : 0;
            last = now;
            var playing = s.P.Playing; var moves = playing || sincePause < 0.6 || dt == 0;
            if (playing) { breatheT += dt; barT += dt; sincePause = 99; } else sincePause += dt;
            wasPlaying = playing;
            mqT += dt;

            if (Breathe != null) { var k = BreatheScale(); Breathe.ScaleX = k; Breathe.ScaleY = k; }
            for (int i = 0; i < Bars.Count; i++) Bars[i].ScaleY = BarScale(i);
            if (Marquee != null && Title != null && TitleBox != null)
            {
                var over = Math.Max(0, Title.Bounds.Width - TitleBox.Bounds.Width);
                Marquee.X = -over * MarqueeFrac();
                moves |= over > 0;
            }
            // paused with a title that fits: nothing moves, so nothing is drawn (play builds this view again)
            if (moves) top?.RequestAnimationFrame(Frame); else live = false;
        }

        static double Ease(double x) => 0.5 - 0.5 * Math.Cos(Math.PI * Math.Clamp(x, 0, 1));

        /// <summary>0→1→0… for an "alternate" animation of this length.</summary>
        static double Alt(double t, double dur) { var u = t / dur % 2; return u > 1 ? 2 - u : u; }

        /// <summary>.breathe: scale 1 → 1.06, 6 s, alternate.</summary>
        public double BreatheScale() => 1 + 0.06 * Ease(Alt(breatheT, 6));

        /// <summary>.vb: scaleY .2 → 1 → .45 alternate; when paused it drops from .7 to .12 in .5 s.</summary>
        public double BarScale(int i)
        {
            if (!s.P.Playing)
            {
                var k = sincePause >= 0.5 ? 1 : sincePause / 0.5;
                return 0.7 + (0.12 - 0.7) * k * k;
            }
            var u = Alt(barT, BarDur[i % 3]);
            return u < 0.5 ? 0.2 + 0.8 * Ease(u * 2) : 1 - 0.55 * Ease((u - 0.5) * 2);
        }

        /// <summary>.mq: rest 16%, slide to the end, rest; 10 s alternate.</summary>
        static double MarqueeFrac()
        {
            var u = Alt(mqT, 10);
            return Ease((u - 0.16) / 0.68);
        }
    }
}
