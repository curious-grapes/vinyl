using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Pictures made once and then only moved about, so an animation doesn't blur, clip and mask the same thing again for every frame.</summary>
public static class Baked
{
    // ------------------------------------------------------------ shadows

    static readonly Dictionary<(int, int, int, int), Bitmap> shadows = new();
    /// <summary>The soft shadow of a w×h box, with `blur` free pixels around it.</summary>
    public static Bitmap Shadow(int w, int h, int blur, byte alpha)
    {
        if (shadows.TryGetValue((w, h, blur, alpha), out var b)) return b;
        if (shadows.Count > 40) shadows.Clear();
        // half size: a blur has no detail to lose
        int W = (w + 2 * blur) / 2, H = (h + 2 * blur) / 2; double s = blur / 4.0;
        double Edge(double x, double n) => 0.5 * (Erf((x - blur / 2.0) / (s * 1.414)) - Erf((x - blur / 2.0 - n / 2) / (s * 1.414)));
        var ex = Enumerable.Range(0, W).Select(x => Edge(x + 0.5, w)).ToArray(); var ey = Enumerable.Range(0, H).Select(y => Edge(y + 0.5, h)).ToArray();
        var wb = new WriteableBitmap(new PixelSize(W, H), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var fb = wb.Lock())
        {
            var row = new byte[W * 4];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++) row[x * 4 + 3] = (byte)(alpha * ex[x] * ey[y] + 0.5);
                Marshal.Copy(row, 0, fb.Address + y * fb.RowBytes, row.Length);
            }
        }
        return shadows[(w, h, blur, alpha)] = wb;
    }
    static double Erf(double x)
    {
        var t = 1 / (1 + 0.3275911 * Math.Abs(x));
        var y = 1 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return x < 0 ? -y : y;
    }

    // ------------------------------------------------------------ covers for Cover Flow

    /// <summary>A cover with round corners and one clear pixel around it (which keeps slanted edges smooth), and its fading mirror image.</summary>
    public sealed class Cover
    {
        public Bitmap? Face, Mirror;
        public DateTime Born;
        public bool Asked;
    }
    /// <summary>How much of the cover's height the mirror image shows.</summary>
    public const double MirrorPart = 0.42;

    static readonly Dictionary<string, Cover> covers = new();
    static readonly LinkedList<string> order = new();
    static readonly SemaphoreSlim gate = new(Math.Clamp(Environment.ProcessorCount / 4, 1, 3));

    /// <summary>The baked cover, maybe still empty: `done` runs when it is there. px = size it is shown at, in screen pixels.</summary>
    public static Cover Of(Album al, int px, Action done)
    {
        px = Math.Clamp((px + 63) / 64 * 64, 192, 512);
        var key = px + "|" + (al.CoverStamp.Length > 0 ? al.CoverStamp : "sleeve|" + al.Folder.Path + "|" + al.Name + al.Color);
        if (covers.TryGetValue(key, out var c)) return c;
        c = covers[key] = new Cover(); order.AddFirst(key);
        while (covers.Count > 90) { covers.Remove(order.Last!.Value); order.RemoveLast(); }
        Load(c, al, px, done);
        return c;
    }

    static void Load(Cover c, Album al, int px, Action done)
    {
        void Set((Bitmap, Bitmap) r) { c.Face = r.Item1; c.Mirror = r.Item2; c.Born = DateTime.UtcNow; if (!Covers.Sync) done(); }
        // a drawn picture can't be scaled or read directly, so it goes through a file in memory
        Bitmap Drawn() { using var shot = Snapshot(Ui.Cover(al, 300, 0), new Size(300, 300), px / 300.0); using var m = new MemoryStream(); shot.Save(m); m.Position = 0; return new Bitmap(m); }
        void Sleeve() { try { using var d = Drawn(); Set(Bake(d, px)); } catch (Exception e) { Log.Error("sleeve", e); } }
        if (Covers.Sync) { if (Covers.Get(al) is { } b) Set(Bake(b, px)); else Sleeve(); return; }
        Task.Run(async () =>
        {
            await gate.WaitAsync();
            (Bitmap, Bitmap)? r = null;
            try { if (Covers.Get(al) is { } b) r = Bake(b, px); }
            catch (Exception e) { Log.Error("bake cover", e); }
            finally { gate.Release(); }
            // a sleeve is drawn from controls, which needs this thread; one at a time, when nothing else waits
            Dispatcher.UIThread.Post(() => { if (r is { } x) Set(x); else Sleeve(); }, r != null ? DispatcherPriority.Default : DispatcherPriority.Background);
        });
    }

    static (Bitmap Face, Bitmap Mirror) Bake(Bitmap src, int px)
    {
        // fill the square, cut off what sticks out
        var sz = src.PixelSize; var k = px / (double)Math.Min(sz.Width, sz.Height);
        int w = Math.Max(px, (int)Math.Round(sz.Width * k)), h = Math.Max(px, (int)Math.Round(sz.Height * k));
        using var scaled = src.CreateScaledBitmap(new PixelSize(w, h), BitmapInterpolationMode.HighQuality);
        var stride = px * 4; var a = new byte[stride * px];
        unsafe { fixed (byte* p = a) scaled.CopyPixels(new PixelRect((w - px) / 2, (h - px) / 2, px, px), (nint)p, a.Length, stride); }
        if (scaled.Format is { } f && f == PixelFormat.Rgba8888) for (int i = 0; i < a.Length; i += 4) (a[i], a[i + 2]) = (a[i + 2], a[i]);

        var radius = px * 4 / 300.0; int n = px + 2;
        var face = new byte[n * n * 4];
        for (int y = 0; y < px; y++)
        {
            Buffer.BlockCopy(a, y * stride, face, ((y + 1) * n + 1) * 4, stride);
            double cy = y + 0.5 < radius ? radius : y + 0.5 > px - radius ? px - radius : -1;
            if (cy < 0) continue;
            for (int x = 0; x < px; x++)
            {
                double cx = x + 0.5 < radius ? radius : x + 0.5 > px - radius ? px - radius : -1;
                if (cx < 0) continue;
                var m = Math.Clamp(radius + 0.5 - Math.Sqrt((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy)), 0, 1);
                var o = ((y + 1) * n + x + 1) * 4;
                for (int ch = 0; ch < 4; ch++) face[o + ch] = (byte)(face[o + ch] * m);
            }
        }
        // the mirror image: half as sharp, upside down, 34 % at the top and gone at the bottom
        int mw = px / 2, mh = (int)(px * MirrorPart / 2);
        var mir = new byte[(mw + 2) * (mh + 1) * 4];
        for (int y = 0; y < mh; y++)
        {
            var fade = 0.34 * (1 - (y + 0.5) / mh); var sy = px - 1 - y * 2;
            for (int x = 0; x < mw; x++)
            {
                int i = (sy * px + x * 2) * 4, j = ((sy - 1) * px + x * 2) * 4, o = (y * (mw + 2) + x + 1) * 4;
                for (int ch = 0; ch < 4; ch++) mir[o + ch] = (byte)((a[i + ch] + a[i + 4 + ch] + a[j + ch] + a[j + 4 + ch]) / 4.0 * fade);
            }
        }
        return (Make(face, n, n), Make(mir, mw + 2, mh + 1));
    }

    static Bitmap Make(byte[] px, int w, int h)
    {
        unsafe { fixed (byte* p = px) return new Bitmap(PixelFormat.Bgra8888, AlphaFormat.Premul, (nint)p, new PixelSize(w, h), new Vector(96, 96), w * 4); }
    }

    // ------------------------------------------------------------ controls as pictures

    /// <summary>A picture of a control. When it isn't in a window yet it is laid out first.</summary>
    public static RenderTargetBitmap Snapshot(Control c, Size size, double scale)
    {
        if (c.Parent == null) { c.Measure(size); c.Arrange(new Rect(size)); }
        var b = new RenderTargetBitmap(new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale))), new Vector(96 * scale, 96 * scale));
        b.Render(c);
        return b;
    }
}

/// <summary>A box with a soft shadow that is a picture. Avalonia's own shadows are blurred again on every frame they are drawn in.</summary>
public sealed class ShadowBox : Decorator
{
    readonly double dy; readonly int blur; readonly byte alpha;
    public ShadowBox(Control child, int blur, double dy, double strength)
    {
        Child = child; this.blur = blur; this.dy = dy; alpha = (byte)(255 * strength * (C.Light ? 0.5 : 1));
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality);
    }
    public override void Render(DrawingContext c)
    {
        if (Bounds.Width < 1 || Bounds.Height < 1) return;
        var b = Baked.Shadow((int)Bounds.Width, (int)Bounds.Height, blur, alpha);
        c.DrawImage(b, new Rect(b.Size), new Rect(-blur, dy - blur, Bounds.Width + 2 * blur, Bounds.Height + 2 * blur));
    }
}
