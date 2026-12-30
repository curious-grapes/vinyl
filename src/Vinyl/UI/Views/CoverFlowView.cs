using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>Cover Flow: a 3D row of covers, the centre one flips to show its songs. While it moves, only ready-made pictures are drawn
/// (see Baked), all by one control: no layout, no blurring, no masks per frame.</summary>
public static class CoverFlowView
{
    // the window rebuilds the view on every change; the stage is kept so the covers can slide between states
    static Stage? cached;

    public static Control Build(AppState s)
    {
        var albums = s.AlbumList();
        if (albums.Count == 0) return Parts.Empty("flow", "No albums yet", "Albums show up when an artist folder has album folders in it.");
        s.Cf = Math.Clamp(s.Cf, 0, albums.Count - 1);

        if (cached == null || cached.S != s || cached.Albums != albums) cached = new Stage(s, albums);
        var stage = cached;
        // a rebuild takes the stage off the window for a moment: that still counts as being on screen
        var live = stage.OnScreen;
        if (stage.Parent is Panel old) old.Children.Remove(stage);
        stage.Update(live);

        var title = Ui.H("", 22).HA(HorizontalAlignment.Center);
        var sub = Ui.T("", 14, C.Dim2).HA(HorizontalAlignment.Center);
        var caption = Ui.Col(2, title, sub).M(20, 0, 20, 14);
        var bar = new RangeBar { Minimum = 0, Maximum = Math.Max(1, albums.Count - 1), Step = 1, Value = s.Cf, Width = Math.Min(420, AlbumsView.ContentW(s) * 0.5), Fill = Ui.B(C.Dim2) }.Name("Scroll through albums");
        bar.Changed += v => stage.Preview((int)Math.Round(v));
        void Caption() { var a = albums[Math.Clamp(s.Cf, 0, albums.Count - 1)]; title.Text = a.Name; sub.Text = a.Artist + (a.Year > 0 ? ", " + a.Year : ""); }
        // moving through the covers doesn't rebuild the window; these parts follow
        stage.Live = () => { Caption(); bar.SetValue(s.Cf); };
        Caption();
        var controls = Ui.Row(10, Arrow("back", "Previous album", () => Go(s, s.Cf - 1)), bar, Arrow("chev", "Next album", () => Go(s, s.Cf + 1))).HA(HorizontalAlignment.Center).M(20, 0, 20, 16);
        var col = Ui.Col(0, new Panel { Children = { stage } }, caption, controls);
        col.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Child = col, ClipToBounds = true };
    }

    /// <summary>Moves the centre to album i (and turns a flipped cover back).</summary>
    public static void Go(AppState s, int i)
    {
        var n = Math.Clamp(i, 0, Math.Max(0, s.AlbumList().Count - 1));
        if (n == s.Cf && !s.CfFlip) return;
        if (cached is { } c && c.S == s && c.OnScreen) { c.Preview(n); return; }
        s.Cf = n; s.CfFlip = false; s.Touch();
    }

    /// <summary>Turns the centre cover over.</summary>
    internal static void Flip(AppState s)
    {
        s.CfFlip = !s.CfFlip;
        if (cached is { } c && c.S == s && c.OnScreen) c.Update(true); else s.Touch();
    }

    /// <summary>For tests: where the animation is now (centre index, flip 0..1).</summary>
    public static (double Pos, double Flip) Now => cached == null ? (0, 0) : (cached.pos, cached.flip);

    /// <summary>For tests: called on every drawn animation frame.</summary>
    public static Action<double, double>? OnFrame;
    /// The clock of the movement; tests step it themselves, so a busy computer can't skip a frame they look at.
    public static Func<DateTime> Clock = () => DateTime.UtcNow;

    static Button Arrow(string icon, string label, Action go) => Ui.IconBtn(icon, 36, 18, go, C.Dim2, null, 18, "ghost", null, 1.8).Name(label);

    // ------------------------------------------------------------ the stage

    sealed class Stage : Canvas
    {
        public readonly AppState S;
        public readonly List<Album> Albums;
        /// <summary>Draws the covers.</summary>
        readonly Surface surface;
        /// <summary>The covers drawn last, for clicks: number, its four corners, how near.</summary>
        readonly List<(int I, Point[] Quad, double Near)> drawn = new();
        /// <summary>The song list on the back. While the cover turns, a picture of it is drawn instead.</summary>
        Border? back; Control? backIn; Bitmap? backPic; bool picOld = true;
        const double Persp = 1100;
        const int Near = 9;

        // sizes, recomputed from the real width
        double stageW, stageHt, size, bigSz, bigW;

        // what is drawn now: pos = fractional centre index, flip = 0..1 for the flipped cover
        internal double pos, flip;
        double speed, flipFrom, flipT = 1; DateTime last;
        int flipIdx; bool moving, frameQueued; DateTime detached;

        // dragging
        Point? downAt; double dragStart; bool moved; bool wheeling, pad; double wheelAt; DateTime wheelLast; Avalonia.Threading.DispatcherTimer? wheelStop;
        /// <summary>Where the covers are heading: the centre album, or right under the fingers while a touchpad scrolls.</summary>
        double Goal => wheeling ? wheelAt : S.Cf;

        public Stage(AppState s, List<Album> albums)
        {
            S = s; Albums = albums;
            ClipToBounds = true; Background = Brushes.Transparent; Cursor = new Cursor(StandardCursorType.Hand);
            ContextRequested += OnContext;
            pos = s.Cf; flip = s.CfFlip ? 1 : 0; flipIdx = s.Cf;
            Children.Add(surface = new Surface(Draw));
        }

        public bool OnScreen => this.GetVisualRoot() != null || (DateTime.UtcNow - detached).TotalMilliseconds < 400;
        public Action? Live;

        /// <summary>Moves the centre without rebuilding the window.</summary>
        public void Preview(int i)
        {
            var n = Math.Clamp(i, 0, Math.Max(0, Albums.Count - 1));
            if (n == S.Cf && !S.CfFlip) return;
            S.Cf = n; S.CfFlip = false;
            Update(true);
            Live?.Invoke();
        }

        /// <summary>Takes the new target from the state; moves there if the stage is on screen, else jumps.</summary>
        double flipTo;
        public void Update(bool live)
        {
            var tFlip = S.CfFlip ? 1.0 : 0.0;
            if (tFlip > 0) flipIdx = S.Cf;
            var turn = false;
            if (!live) { wheeling = false; pos = S.Cf; flip = flipTo = flipFrom = tFlip; flipT = 1; flipIdx = S.Cf; moving = false; speed = 0; }
            else
            {
                if (tFlip != flipTo) { flipFrom = flip; flipTo = tFlip; flipT = 0; turn = true; }
                // a far jump starts close to its end, so covers don't race past
                if (Math.Abs(S.Cf - pos) > 14) { pos = S.Cf - Math.Sign(S.Cf - pos) * 14; }
            }
            BuildBack(turn);
            // the clock starts after the back was drawn, so the turn doesn't begin with a skip
            if (live) { if (!moving || turn) { moving = true; last = Clock(); } Queue(); }
            Redraw();
        }

        void Queue()
        {
            if (frameQueued) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null) return; // picked up again when the stage is attached
            frameQueued = true;
            top.RequestAnimationFrame(_ => { frameQueued = false; Tick(); });
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            frameQueued = false;
            if (moving) Queue();
        }
        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            detached = DateTime.UtcNow; downAt = null;
        }

        int frames;
        void Tick()
        {
            if (!moving) return;
            var now = Clock(); var dt = Math.Min(0.05, (now - last).TotalSeconds);
            if (frames++ > 0) Log.Frame("cover flow", (now - last).TotalMilliseconds);
            last = now;
            // a damped spring: quick turns of the wheel add up to one smooth move
            const double k = 13;
            var x = pos - Goal; var e = Math.Exp(-k * dt); var tmp = (speed + k * x) * dt;
            if (downAt == null || !moved) { pos = Goal + (x + tmp) * e; speed = (speed - k * tmp) * e; }
            flipT = Math.Min(1, flipT + dt / 0.5); var f = flipT; f = f < 0.5 ? 4 * f * f * f : 1 - Math.Pow(-2 * f + 2, 3) / 2;
            flip = flipFrom + (flipTo - flipFrom) * f;
            if (f >= 1 && Math.Abs(pos - Goal) < 0.002 && Math.Abs(speed) < 0.02) { moving = false; pos = Goal; flip = flipTo; speed = 0; frames = 0; }
            Redraw(); ShowBack();
            OnFrame?.Invoke(pos, flip);
            if (moving) Queue();
        }

        // ---- layout

        protected override Size MeasureOverride(Size avail)
        {
            var w = double.IsInfinity(avail.Width) ? 800 : avail.Width;
            var cw = Math.Min(w, AlbumsView.ContentW(S));
            var availH = S.H - AppState.TitleH - S.HeadH - S.FootH;
            var stageMax = availH - 140;
            stageW = w;
            size = Math.Round(Math.Max(110, Math.Min(Math.Min(340, cw * 0.34), stageMax - 90)));
            bigSz = Math.Round(Math.Max(size, Min(cw - 60, size + 150, 460, stageMax - 24)));
            bigW = Math.Round(Math.Max(bigSz, Min(cw - 60, size + 150, 460)));
            stageHt = Math.Max(size + 60, Math.Min(Math.Max(size + 150, bigSz + 40), stageMax));
            surface.Width = w; surface.Height = stageHt;
            if (back != null && (back.Width != bigW || back.Height != bigSz)) PlaceBack();
            Redraw();
            base.MeasureOverride(avail);
            return new Size(w, stageHt);
        }
        static double Min(params double[] v) => v.Min();

        /// <summary>The pictures of the covers on screen and a few beyond, which are made ready before they come in.</summary>
        readonly Dictionary<int, Baked.Cover> pics = new();
        void Redraw()
        {
            if (stageW <= 0) return;
            var px = (int)(size * (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1) * 1.06); var mid = (int)Math.Round(pos);
            pics.Clear();
            foreach (var i in Enumerable.Range(mid - Near - 1, 2 * Near + 3).Where(i => i >= 0 && i < Albums.Count).OrderBy(i => Math.Abs(i - mid))) pics[i] = Baked.Of(Albums[i], px, Loaded_);
            surface.InvalidateVisual();
        }

        static readonly RenderOptions smooth = new() { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality };

        /// <summary>Draws every cover for the current pos/flip, the far ones first.</summary>
        void Draw(DrawingContext c)
        {
            drawn.Clear();
            if (stageW <= 0) return;
            using var _ = c.PushRenderOptions(smooth);
            int lo = Math.Max(0, (int)Math.Floor(pos) - Near), hi = Math.Min(Albums.Count - 1, (int)Math.Ceiling(pos) + Near);
            var shadow = Baked.Shadow(300, 300, 40, (byte)(C.IsLight ? 90 : 166));
            var now = DateTime.UtcNow; var fading = false;
            foreach (var i in Enumerable.Range(lo, Math.Max(0, hi - lo + 1)).OrderByDescending(i => Math.Abs(i - pos)))
            {
                double d = i - pos, ad = Math.Abs(d), sg = Math.Sign(d), t = Math.Min(ad, 1), alpha = Math.Clamp(8 - ad, 0, 1);
                if (alpha <= 0 || !pics.TryGetValue(i, out var pic)) continue;
                double f = i == flipIdx ? flip : 0;
                double w = size + (bigW - size) * f, h = size + (bigSz - size) * f, top = 30 - 16 * f;
                double x = sg * (size * 0.62 * t + Math.Max(0, Math.Min(ad, 8) - 1) * size * 0.26);
                double tz = 60 * (1 - t) + 30 * f;
                double ang = -sg * 68 * t + 180 * f;
                if (f >= 1) { drawn.Add((i, Quad(Project(w, h, top, 0, x, tz), w, h), 1000)); continue; } // the real list is there
                using var o = alpha < 1 ? c.PushOpacity(alpha) : default(DrawingContext.PushedState?);
                if (f >= 0.5)
                {
                    var bm = Project(w, h, top, ang - 180, x, tz);
                    using var bt = c.PushTransform(bm);
                    Shadow(w, h);
                    if (backPic != null) c.DrawImage(backPic, new Rect(0, 0, backPic.PixelSize.Width, backPic.PixelSize.Height), new Rect(0, 0, w, h));
                    drawn.Add((i, Quad(bm, w, h), 1000));
                    continue;
                }
                var m = Project(w, h, top, ang, x, tz);
                drawn.Add((i, Quad(m, w, h), -ad));
                using var mt = c.PushTransform(m);
                Shadow(w, h);
                // a cover that isn't loaded yet is a plain sleeve in the album's colour, and fades in over it
                var age = Covers.Sync ? 1 : (now - pic.Born).TotalSeconds / 0.18;
                if (pic.Face == null || age < 1) c.DrawRectangle(Sleeve(Albums[i]), null, new RoundedRect(new Rect(0, 0, w, h), 4));
                if (pic.Face is { } face)
                {
                    using var fo = age < 1 ? c.PushOpacity(Math.Max(0, age)) : default(DrawingContext.PushedState?);
                    if (age < 1) fading = true;
                    double ex = w / (face.PixelSize.Width - 2), ey = h / (face.PixelSize.Height - 2);
                    c.DrawImage(face, new Rect(face.Size), new Rect(-ex, -ey, w + 2 * ex, h + 2 * ey));
                    var mirror = f > 0 ? Math.Max(0, 1 - f * 2) : 1 - 0.3 * t;
                    if (mirror > 0 && pic.Mirror is { } mir)
                        using (c.PushOpacity(mirror)) c.DrawImage(mir, new Rect(mir.Size), new Rect(-w / (mir.PixelSize.Width - 2), h + 3, w * mir.PixelSize.Width / (mir.PixelSize.Width - 2), h * Baked.MirrorPart));
                }
                var dim = t * Math.Min(0.65 + 0.2 * flip, 0.2 + 0.25 * flip + ad * 0.08);
                if (dim > 0.004) c.DrawRectangle(dims[(int)(dim * 100)] ??= new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Colors.Black, (int)(dim * 100) / 100.0), null, new RoundedRect(new Rect(0, 0, w, h), 4));
            }
            if (fading && !moving) Avalonia.Threading.Dispatcher.UIThread.Post(() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => surface.InvalidateVisual()));

            void Shadow(double w, double h) => c.DrawImage(shadow, new Rect(shadow.Size), new Rect(-w * 40 / 300, h * (12 - 40) / 300, w * 380 / 300, h * 380 / 300));
        }
        readonly IBrush?[] dims = new IBrush?[101];
        static Point[] Quad(Matrix m, double w, double h) => new[] { m.Transform(new Point(0, 0)), m.Transform(new Point(w, 0)), m.Transform(new Point(w, h)), m.Transform(new Point(0, h)) };
        static IBrush Sleeve(Album al) { var h = Ui.Col(al.Color).ToHsl(); var c = HslColor.FromHsl(h.H, Math.Min(h.S, 0.38), 0.34).ToRgb(); return Ui.B($"#{c.R:X2}{c.G:X2}{c.B:X2}"); }
        void Loaded_() { if (!moving) surface.InvalidateVisual(); }

        /// <summary>The CSS chain translateX(x) translateZ(tz) rotateY(ang) for a w×h box centred at the stage's middle, top at `top`,
        /// seen through perspective 1100px from the stage centre, as one projective matrix on the box's own coordinates.</summary>
        Matrix Project(double w, double h, double top, double angDeg, double x, double tz)
        {
            double a = angDeg * Math.PI / 180, sn = Math.Sin(a), cs = Math.Cos(a);
            double ox = stageW / 2, oy = stageHt / 2, ey = top + h / 2 - oy, d = Persp;
            double k = d - tz - w / 2 * sn;
            return new Matrix(
                (ox * sn + d * cs) / d, oy * sn / d, sn / d,
                0, 1, 0,
                (ox * k + d * x - d * cs * w / 2) / d, (oy * k + d * (ey - h / 2)) / d, k / d);
        }

        // ---- back side (song list of the centre album)

        void BuildBack(bool turn)
        {
            // turning back: the list that is on screen only needs its picture taken
            if (turn && flipTo == 0 && back != null && backIn != null && flip > 0) { Picture(); ShowBack(); return; }
            if (back != null) { Children.Remove(back); back = null; backIn = null; }
            if (!S.CfFlip && flip <= 0) { backPic = null; return; }
            var i = flipIdx;
            if (i < 0 || i >= Albums.Count) return;
            back = Back(S, Albums[i]); backIn = back.Child;
            back.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute);
            Children.Add(back);
            picOld = true;
            if (stageW > 0) PlaceBack();
            if (turn || flip < 1) Picture();
            ShowBack();
        }

        /// <summary>The back is laid out once, at the place where the turn ends.</summary>
        void PlaceBack()
        {
            back!.Width = bigW; back.Height = bigSz;
            back.RenderTransform = new MatrixTransform(Project(bigW, bigSz, 14, 0, 0, 90));
            picOld = true;
        }

        void Picture()
        {
            if (backIn == null || stageW <= 0) return;
            try
            {
                back!.Opacity = 0; back.IsVisible = true;
                if (this.GetVisualRoot() != null) UpdateLayout(); else { back.Measure(new Size(bigW, bigSz)); back.Arrange(new Rect(0, 0, bigW, bigSz)); }
                backPic = Baked.Snapshot(backIn, new Size(bigW, bigSz), (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1) * 1.09);
                picOld = false;
            }
            catch (Exception e) { Log.Error("picture of the song list", e); }
        }

        /// <summary>The list itself appears when the cover has turned all the way.</summary>
        void ShowBack()
        {
            if (back == null) return;
            var there = flip >= 1 && flipTo >= 1;
            back.Opacity = there ? 1 : 0; back.IsHitTestVisible = flip > 0.5 && flipTo >= 1; // a quick click counts already
            if (flip <= 0 && flipTo <= 0) { Children.Remove(back); back = null; backIn = null; backPic = null; }
            else if (!there && picOld) Picture();
        }

        // ---- input

        bool InBack(object? src)
        {
            for (var v = src as Visual; v != null; v = v.GetVisualParent()) { if (v == back) return true; if (v == this) return false; }
            return false;
        }

        int CoverAt(Point p)
        {
            int best = -1; var near = double.MinValue;
            foreach (var (i, q, z) in drawn) if (z > near && Inside(q, p)) { best = i; near = z; }
            return best;
        }

        static bool Inside(Point[] q, Point p)
        {
            bool pos = false, neg = false;
            for (int i = 0; i < q.Length; i++)
            {
                var a = q[i]; var b = q[(i + 1) % q.Length];
                var cr = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
                if (cr > 0) pos = true; else if (cr < 0) neg = true;
            }
            return !(pos && neg);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || InBack(e.Source)) return;
            wheeling = false;
            downAt = e.GetPosition(this); dragStart = pos; moved = false;
            e.Pointer.Capture(this);
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (downAt == null) return;
            var dx = e.GetPosition(this).X - downAt.Value.X;
            if (Math.Abs(dx) > 6) moved = true;
            if (!moved) return;
            // the covers stay under the pointer while dragging
            pos = Math.Clamp(dragStart - dx / (size * 0.4), -0.4, Albums.Count - 0.6); speed = 0;
            var n = Math.Clamp((int)Math.Round(pos), 0, Albums.Count - 1);
            if (n != S.Cf || S.CfFlip) Preview(n); else { moving = true; Redraw(); }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (downAt == null) return;
            var at = e.GetPosition(this);
            downAt = null;
            e.Pointer.Capture(null);
            if (moved) { moved = false; last = Clock(); moving = true; Queue(); return; }
            var i = CoverAt(at);
            if (i < 0) return;
            if (i == S.Cf || S.CfFlip) Flip(S);
            else Go(S, i);
        }

        protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
        {
            base.OnPointerWheelChanged(e);
            if (S.CfFlip && InBack(e.Source)) return;
            var dv = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? -e.Delta.X : -e.Delta.Y;
            var now = DateTime.UtcNow; var fresh = (now - wheelLast).TotalMilliseconds > 500; var old = (now - wheelLast).TotalMilliseconds > 1500; wheelLast = now;
            e.Handled = true;
            // a mouse wheel sends whole steps: one album each. A touchpad sends many small parts: the covers follow the fingers.
            if (fresh) pad = false;
            pad |= Math.Abs(dv - Math.Round(dv)) > 0.001;
            if (!pad) { wheeling = false; Go(S, S.Cf + (int)Math.Round(dv)); return; }
            if (!wheeling) { wheeling = true; if (old || (int)Math.Round(wheelAt) != S.Cf) wheelAt = S.Cf; } // very slow strokes add up too
            // distance decides how far, and quick strokes reach up to twice as far
            wheelAt = Math.Clamp(wheelAt + dv * 1.6 * (1 + Math.Min(1, Math.Abs(dv) * 0.6)), 0, Albums.Count - 1);
            var n = (int)Math.Round(wheelAt);
            if (n != S.Cf || S.CfFlip) Preview(n); else { if (!moving) { moving = true; last = now; } Queue(); }
            wheelStop ??= new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(300), Avalonia.Threading.DispatcherPriority.Normal, (_, _) => { wheelStop!.Stop(); wheeling = false; Update(true); });
            wheelStop.Stop(); wheelStop.Start();
        }

        void OnContext(object? sender, ContextRequestedEventArgs e)
        {
            if (e.Handled || InBack(e.Source)) return;
            var top = TopLevel.GetTopLevel(this);
            if (top == null || !e.TryGetPosition(this, out var p) || !e.TryGetPosition(top, out var wp)) return;
            var i = CoverAt(p);
            if (i < 0) return;
            e.Handled = true;
            S.OpenMenu(Menus.Album(S, Albums[i]), wp, 360);
        }
    }

    /// <summary>One control that draws all covers.</summary>
    sealed class Surface : Control
    {
        readonly Action<DrawingContext> draw;
        public Surface(Action<DrawingContext> draw) { this.draw = draw; ClipToBounds = true; IsHitTestVisible = false; }
        public override void Render(DrawingContext c) => draw(c);
    }

    // ------------------------------------------------------------ back side

    static Border Back(AppState s, Album al)
    {
        var refs = al.Tracks.ToList();
        var info = Ui.Col(0, Ui.T(al.Name, 15, C.Text, FontWeight.SemiBold), Ui.T(al.Artist + ", " + Menus.Songs(refs.Count), 13, C.Dim));
        var play = Ui.Btn(Ui.Center(Ui.Icon("playfill", 17, null, 0, fill: true)), () => s.P.PlayCtx(al.Name, refs, 0, false, "album"), C.Accent, 18, null, C.AccentText, "primary").Name("Play album").W(36).Hgt(36);
        var close = Ui.IconBtn("close", 34, 16, () => Flip(s), C.Dim2, null, 6, "ghost", "Turn back").Name("Close");
        var head = Ui.HGrid("*,Auto,Auto,Auto", 6, info, play, Parts.More(s, () => Menus.Album(s, al), "More for " + al.Name), close).M(18, 14, 10, 8);
        var list = new VirtualRows(refs.Count, Parts.RowHeight(null, false, 7), k => Parts.SongRow(s, refs[k], k + 1, refs, vpad: 7)) { Margin = new Thickness(8, 0, 10, 8) };
        return new Border
        {
            Background = Ui.B(C.Pop), CornerRadius = new CornerRadius(6), BoxShadow = Ui.Sh("0 16 40 0 #99000000"), Cursor = new Cursor(StandardCursorType.Arrow),
            Child = new Border { Background = Ui.B(C.Pop), Child = Ui.VGrid("Auto,*", 0, head, Ui.Scroll(list, "cfback")), CornerRadius = new CornerRadius(6), ClipToBounds = true },
        };
    }
}
