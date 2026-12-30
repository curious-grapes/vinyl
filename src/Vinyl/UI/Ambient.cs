using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Colours taken from a cover: a strong one for the accent, and a dark version of the picture for the backdrop.</summary>
public sealed record Palette(string Accent, Color Base, byte[]? Pixels, Color BaseLight = default, byte[]? PixelsLight = null)
{
    public const int N = 16;

    static readonly Dictionary<string, Palette> cache = new();

    public static Palette? Of(Track? t)
    {
        if (t == null) return null;
        var key = Covers.KeyOf(t);
        if (cache.TryGetValue(key, out var p)) return p;
        if (cache.Count > 300) cache.Clear();
        return cache[key] = Make(t);
    }
    public static void Clear() => cache.Clear();

    static Palette Make(Track t)
    {
        var px = Covers.Tiny(t, N);
        if (px == null)
        {
            // no art: the album's own colour, as one soft wash
            var c = Ui.Col(Ui.ColorOf(t)).ToHsl();
            px = new byte[N * N * 4];
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
            {
                var k = HslColor.FromHsl(c.H, c.S, 0.62 - 0.45 * (x + y) / (2.0 * N)).ToRgb(); var i = (y * N + x) * 4;
                px[i] = k.B; px[i + 1] = k.G; px[i + 2] = k.R; px[i + 3] = 255;
            }
        }
        // the accent: the hue with the most colourful pixels
        var bins = new double[24]; var sat = new double[24]; var hue = new double[24]; double total = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            var h = Color.FromRgb(px[i + 2], px[i + 1], px[i]).ToHsl();
            var w = h.S * (1 - Math.Abs(2 * h.L - 1)); w *= w;
            var b = Math.Min(23, (int)(h.H / 15));
            bins[b] += w; sat[b] += w * h.S; hue[b] += w * h.H; total += w;
        }
        int best = 0; for (int b = 1; b < 24; b++) if (bins[b] > bins[best]) best = b;
        string accent;
        if (total / (N * N) < 0.004 || bins[best] <= 0) accent = "#D6D6DA"; // black and white cover
        else
        {
            var h = hue[best] / bins[best];
            var s = Math.Clamp(sat[best] / bins[best] * 1.15, 0.42, 0.86);
            // blues and violets need more light than yellows to look equally bright
            var l = h is > 215 and < 300 ? 0.74 : h is > 45 and < 190 ? 0.60 : 0.67;
            var c = HslColor.FromHsl(h, s, l).ToRgb();
            accent = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
        }
        // the backdrop: smoothed, then held in a dark band so white text always reads (and in a pale one for the light theme)
        var outPx = new byte[px.Length]; double ar = 0, ag = 0, ab = 0;
        var palePx = new byte[px.Length]; double pr = 0, pg = 0, pb = 0;
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            double r = 0, g = 0, b = 0, n = 0;
            for (int dy = -3; dy <= 3; dy++) for (int dx = -3; dx <= 3; dx++)
            {
                var i = (Math.Clamp(y + dy, 0, N - 1) * N + Math.Clamp(x + dx, 0, N - 1)) * 4; var w = 1.0 / (1 + dx * dx + dy * dy);
                b += px[i] * w; g += px[i + 1] * w; r += px[i + 2] * w; n += w;
            }
            var c = Color.FromRgb((byte)(r / n), (byte)(g / n), (byte)(b / n)).ToHsl();
            var d = HslColor.FromHsl(c.H, Math.Min(c.S * 0.9, 0.5), 0.15 + 0.17 * c.L).ToRgb();
            var o = (y * N + x) * 4;
            outPx[o] = d.B; outPx[o + 1] = d.G; outPx[o + 2] = d.R; outPx[o + 3] = 255; ar += d.R; ag += d.G; ab += d.B;
            var e = HslColor.FromHsl(c.H, Math.Min(c.S * 0.9, 0.55), 0.80 + 0.12 * c.L).ToRgb();
            palePx[o] = e.B; palePx[o + 1] = e.G; palePx[o + 2] = e.R; palePx[o + 3] = 255; pr += e.R; pg += e.G; pb += e.B;
        }
        double m = N * N;
        return new(accent, Color.FromRgb((byte)(ar / m), (byte)(ag / m), (byte)(ab / m)), outPx, Color.FromRgb((byte)(pr / m), (byte)(pg / m), (byte)(pb / m)), palePx);
    }
}

/// <summary>The window's backdrop: the playing cover, dark and out of focus. Cross-fades when the song changes and survives rebuilds.</summary>
public sealed class Ambient : Control
{
    Palette? now, prev;
    Bitmap? nowB, prevB;
    double mix = 1; DateTime start; bool queued, light;

    public Ambient() { IsHitTestVisible = false; ClipToBounds = true; RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality); }

    public void Show(Palette? p, bool animate)
    {
        if (ReferenceEquals(p, now) && light == C.IsLight) return;
        light = C.IsLight;
        animate &= TopLevel.GetTopLevel(this) != null; // at start there is no window yet that could run the fade
        prev = now; prevB = nowB; now = p; nowB = ToBitmap(p);
        mix = animate ? 0 : 1; start = DateTime.UtcNow;
        InvalidateVisual(); if (animate) Queue();
    }

    DateTime drawn;
    void Queue()
    {
        if (queued || TopLevel.GetTopLevel(this) is not { } top) return;
        queued = true;
        top.RequestAnimationFrame(_ =>
        {
            queued = false;
            // a soft change of colour over the whole window: 30 steps a second are plenty
            if ((DateTime.UtcNow - drawn).TotalMilliseconds < 30 && mix < 1) { Queue(); return; }
            drawn = DateTime.UtcNow;
            mix = Math.Min(1, (DateTime.UtcNow - start).TotalSeconds / 0.7);
            InvalidateVisual();
            if (mix < 1) Queue(); else { prev = null; prevB = null; }
        });
    }

    const int Px = 160;
    /// <summary>The few colour points blown up to a smooth picture once, so drawing it over the whole window later costs next to nothing.</summary>
    static Bitmap? ToBitmap(Palette? p)
    {
        var src = C.IsLight ? p?.PixelsLight : p?.Pixels;
        if (src == null) return null;
        const int n = Palette.N;
        // cubic B-spline weights of the four neighbours; the outermost points stay outside, so no edge shows
        var at = new int[Px]; var w = new double[Px, 4];
        for (int i = 0; i < Px; i++)
        {
            var x = 1 + (n - 3) * i / (double)(Px - 1); var k = (int)Math.Floor(x); var f = x - k; at[i] = k;
            w[i, 0] = Math.Pow(1 - f, 3) / 6; w[i, 1] = (3 * f * f * f - 6 * f * f + 4) / 6; w[i, 2] = (-3 * f * f * f + 3 * f * f + 3 * f + 1) / 6; w[i, 3] = f * f * f / 6;
        }
        var mid = new double[n * Px * 3];
        for (int y = 0; y < n; y++) for (int x = 0; x < Px; x++) for (int ch = 0; ch < 3; ch++)
        {
            double v = 0; for (int j = 0; j < 4; j++) v += w[x, j] * src[(y * n + Math.Clamp(at[x] - 1 + j, 0, n - 1)) * 4 + ch];
            mid[(y * Px + x) * 3 + ch] = v;
        }
        var row = new byte[Px * 4]; var noise = new Random(1);
        var wb = new WriteableBitmap(new PixelSize(Px, Px), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
        using var fb = wb.Lock();
        for (int y = 0; y < Px; y++)
        {
            for (int x = 0; x < Px; x++)
            {
                for (int ch = 0; ch < 3; ch++)
                {
                    double v = 0; for (int j = 0; j < 4; j++) v += w[y, j] * mid[(Math.Clamp(at[y] - 1 + j, 0, n - 1) * Px + x) * 3 + ch];
                    row[x * 4 + ch] = (byte)Math.Clamp(v + noise.NextDouble(), 0, 255); // a grain of noise hides the steps
                }
                row[x * 4 + 3] = 255;
            }
            System.Runtime.InteropServices.Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, row.Length);
        }
        return wb;
    }

    static void Draw(DrawingContext c, Palette? p, Bitmap? b, Rect r)
    {
        if (b != null) c.DrawImage(b, new Rect(0, 0, Px, Px), r);
        else c.FillRectangle(p == null ? Ui.B(C.Bg) : new SolidColorBrush(C.IsLight ? p.BaseLight : p.Base), r);
    }

    public override void Render(DrawingContext c)
    {
        var r = new Rect(Bounds.Size);
        if (mix < 1) Draw(c, prev, prevB, r);
        using (c.PushOpacity(mix < 1 ? 1 - Math.Pow(1 - mix, 2) : 1)) Draw(c, now, nowB, r);
    }
}
