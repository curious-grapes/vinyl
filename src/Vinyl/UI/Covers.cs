using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Album art in two sizes: rows and lists use a small copy, pages a large one. Lists load theirs in the background.</summary>
public static class Covers
{
    const int BigPx = 600, SmallPx = 144;

    /// <summary>A bitmap cache that forgets the least recently used entries (the bitmaps free themselves once off screen).</summary>
    sealed class Lru
    {
        readonly int max;
        readonly Dictionary<string, LinkedListNode<(string K, Bitmap? B)>> map = new();
        readonly LinkedList<(string K, Bitmap? B)> order = new();
        public Lru(int max) => this.max = max;
        public bool TryGet(string k, out Bitmap? b)
        {
            lock (map)
            {
                if (!map.TryGetValue(k, out var n)) { b = null; return false; }
                order.Remove(n); order.AddFirst(n); b = n.Value.B; return true;
            }
        }
        public void Put(string k, Bitmap? b)
        {
            lock (map)
            {
                if (map.Remove(k, out var old)) order.Remove(old);
                map[k] = order.AddFirst((k, b));
                while (map.Count > max) { var last = order.Last!; order.RemoveLast(); map.Remove(last.Value.K); }
            }
        }
        public void Clear() { lock (map) { map.Clear(); order.Clear(); } }
    }

    static readonly Lru big = new(100), small = new(2000);
    static readonly Dictionary<string, string> colors = new();
    static readonly SemaphoreSlim gate = new(4);

    /// <summary>Tests and screenshots load covers before the next line runs.</summary>
    public static bool Sync;

    static bool HasArt(Album al) => al.CoverFile != null || al.Tracks.Any(t => t.HasEmbeddedArt);

    static Bitmap? Decode(Album? al, Track? t, int px)
    {
        try
        {
            if (al?.CoverFile != null) { using var fs = File.OpenRead(al.CoverFile); return Bitmap.DecodeToWidth(fs, px); }
            var src = al != null ? al.Tracks.FirstOrDefault(x => x.HasEmbeddedArt) : t is { HasEmbeddedArt: true } ? t : null;
            if (src == null || TagInfo.ReadPicture(src.Path) is not { } bytes) return null;
            using var ms = new MemoryStream(bytes);
            return Bitmap.DecodeToWidth(ms, px);
        }
        catch (Exception e) { Log.Error("cover", e); return null; }
    }

    static Bitmap? Load(string key, Album? al, Track? t, bool large)
    {
        var cache = large ? big : small;
        if (cache.TryGet(key, out var b)) return b;
        b = Decode(al, t, large ? BigPx : SmallPx);
        // a file may be busy for a moment (another program copies or tags it): that is no reason to go without its cover until the next start
        if (b == null) { lock (fails) { fails[key] = fails.GetValueOrDefault(key) + 1; if (fails[key] < 4) return null; } Log.Note("cover can't be read"); }
        cache.Put(key, b);
        return b;
    }
    static readonly Dictionary<string, int> fails = new();

    static string KeyOf(Album al) => al.CoverStamp.Length > 0 ? al.CoverStamp : al.Folder.Path;
    static string OwnKey(Track t) => "t:" + t.Path + "|" + t.Modified;

    /// <summary>Whose picture a song wears: its album's; its own when there is no album, the album has none, or the "album" is just loose songs in one folder.</summary>
    public static (Album? Al, Track? Own) Pick(Track? t)
    {
        if (t == null) return (null, null);
        if (t.Album is { } al && HasArt(al) && !(al.Loose && t.HasEmbeddedArt)) return (al, null);
        return t.HasEmbeddedArt ? (null, t) : (t.Album, null);
    }
    /// <summary>The same for all songs with the same picture; another one once the picture changed.</summary>
    public static string KeyOf(Track t) => Pick(t) is var (al, own) && own != null ? OwnKey(own) : al != null ? KeyOf(al) : t.Path;

    /// <summary>The large art, loaded now.</summary>
    public static Bitmap? Get(Album al) => HasArt(al) ? Load(KeyOf(al), al, null, true) : null;

    /// <summary>The large art of a song: its album's, else the picture inside the file.</summary>
    public static Bitmap? Get(Track? t) => Pick(t) is var (al, own) && own != null ? Load(OwnKey(own), null, own, true) : al != null ? Get(al) : null;

    /// <summary>The art as image file bytes (for the Windows media flyout).</summary>
    public static byte[]? Bytes(Track t)
    {
        try
        {
            var (al, own) = Pick(t);
            if (al?.CoverFile is { } f) return File.ReadAllBytes(f);
            var src = own ?? al?.Tracks.FirstOrDefault(x => x.HasEmbeddedArt);
            return src != null ? TagInfo.ReadPicture(src.Path) : null;
        }
        catch { return null; }
    }

    /// <summary>Puts the art into an Image as soon as it is there: at once when cached, else when the image comes into view.</summary>
    public static bool Fill(Image img, Album? al, Track? t, double size)
    {
        if (al != null ? !HasArt(al) : t is not { HasEmbeddedArt: true }) return false;
        var large = size > 72;
        var key = al != null ? KeyOf(al) : OwnKey(t!);
        if ((large ? big : small).TryGet(key, out var have)) { img.Source = have; return have != null; }
        if (Sync) { img.Source = Load(key, al, t, large); return img.Source != null; }
        var asked = false;
        img.Opacity = 0;
        img.EffectiveViewportChanged += (_, e) =>
        {
            if (asked || e.EffectiveViewport.Width <= 0 || e.EffectiveViewport.Height <= 0) return;
            asked = true;
            Task.Run(async () =>
            {
                await gate.WaitAsync();
                Bitmap? b; try { b = Load(key, al, t, large); } finally { gate.Release(); }
                Dispatcher.UIThread.Post(() =>
                {
                    img.Transitions = new Transitions { new DoubleTransition { Property = Visual.OpacityProperty, Duration = TimeSpan.FromMilliseconds(160) } };
                    img.Source = b; img.Opacity = 1;
                });
            });
        };
        return true;
    }

    /// <summary>The art shrunk to n×n pixels as BGRA bytes, or null.</summary>
    public static byte[]? Tiny(Track? t, int n)
    {
        if (Get(t) is not { } bmp) return null;
        try
        {
            using var s = bmp.CreateScaledBitmap(new PixelSize(n, n), BitmapInterpolationMode.MediumQuality);
            var buf = new byte[n * n * 4];
            unsafe { fixed (byte* p = buf) s.CopyPixels(new PixelRect(0, 0, n, n), (nint)p, buf.Length, n * 4); }
            if (s.Format is { } f && f == PixelFormat.Rgba8888) for (int i = 0; i < buf.Length; i += 4) (buf[i], buf[i + 2]) = (buf[i + 2], buf[i]);
            return buf;
        }
        catch { return null; }
    }

    /// <summary>The average colour of a song's art (darkened a little), or its own colour.</summary>
    public static string ColorOf(Track t)
    {
        var key = KeyOf(t);
        if (colors.TryGetValue(key, out var c)) return c;
        c = t.Color;
        if (Tiny(t, 8) is { } buf)
        {
            long r = 0, g = 0, b = 0;
            for (int i = 0; i < 64; i++) { b += buf[i * 4]; g += buf[i * 4 + 1]; r += buf[i * 4 + 2]; }
            double k = 0.85 / 64;
            c = $"#{(int)(r * k):X2}{(int)(g * k):X2}{(int)(b * k):X2}";
        }
        colors[key] = c;
        return c;
    }

    public static void Clear() { big.Clear(); small.Clear(); colors.Clear(); }
}
