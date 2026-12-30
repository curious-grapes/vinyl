using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Vinyl.UI.Views;

/// <summary>A list that knows the height of every row and only has the rows near the screen. A list of 5 000 costs the same as one of 50.</summary>
public sealed class VirtualRows : Panel
{
    readonly double[] top;
    readonly Func<int, Control> make;
    readonly Dictionary<int, Control> live = new();
    Rect? waiting;
    int lo, hi = -1;
    const double Keep = 420, Need = 120;

    // While a page is put back at its old place, rows wait until the place is known; else the first ones would be made for nothing.
    static bool hold;
    static readonly List<VirtualRows> held = new();
    public static void Hold() => hold = true;
    public static void Release()
    {
        hold = false;
        foreach (var r in held.ToList()) if (r.waiting is { } v) r.Show(v);
        held.Clear();
    }

    public VirtualRows(IReadOnlyList<double> heights, Func<int, Control> make)
    {
        this.make = make;
        top = new double[heights.Count + 1];
        for (int i = 0; i < heights.Count; i++) top[i + 1] = top[i] + heights[i];
        EffectiveViewportChanged += (_, e) => { if (hold) { waiting = e.EffectiveViewport; held.Add(this); } else Show(e.EffectiveViewport); };
    }
    public VirtualRows(int count, double height, Func<int, Control> make) : this(Enumerable.Repeat(height, count).ToArray(), make) { }

    public int Count => top.Length - 1;
    public int LiveCount => live.Count;
    public double RowTop(int i) => top[Math.Clamp(i, 0, Count)];

    /// <summary>Scrolls just enough to show row i.</summary>
    public void Reveal(int i)
    {
        if (i < 0 || i >= Count || this.FindAncestorOfType<ScrollViewer>() is not { } sv || this.TranslatePoint(new Point(0, top[i]), sv) is not { } p) return;
        var h = top[i + 1] - top[i];
        if (p.Y < 0) sv.Offset = sv.Offset.WithY(sv.Offset.Y + p.Y - 6);
        else if (p.Y + h > sv.Viewport.Height) sv.Offset = sv.Offset.WithY(sv.Offset.Y + p.Y + h - sv.Viewport.Height + 6);
    }

    int At(double y) { var i = Array.BinarySearch(top, y); if (i < 0) i = ~i - 1; return Math.Clamp(i, 0, Math.Max(0, Count - 1)); }

    void Show(Rect v)
    {
        waiting = null;
        if (Count == 0 || v.Width <= 0 || v.Height <= 0) return;
        if (v.Bottom < -Keep || v.Top > top[^1] + Keep) return;
        // still enough rows around the screen: nothing to do
        if (hi >= lo && live.Count > 0 && lo <= At(v.Top - Need) && hi >= At(v.Bottom + Need)) return;
        lo = At(v.Top - Keep); hi = At(v.Bottom + Keep);
        foreach (var i in live.Keys.Where(i => i < lo || i > hi).ToList()) { Children.Remove(live[i]); live.Remove(i); }
        for (int i = lo; i <= hi; i++) if (!live.ContainsKey(i)) { var c = make(i); live[i] = c; Children.Add(c); }
    }

    protected override Size MeasureOverride(Size a)
    {
        var w = double.IsInfinity(a.Width) ? 400 : a.Width;
        foreach (var (i, c) in live) c.Measure(new Size(w, top[i + 1] - top[i]));
        return new Size(double.IsInfinity(a.Width) ? 0 : w, top[^1]);
    }
    protected override Size ArrangeOverride(Size f)
    {
        foreach (var (i, c) in live) c.Arrange(new Rect(0, top[i], f.Width, top[i + 1] - top[i]));
        return f;
    }
}

/// <summary>A row of known height that builds its content only when it comes near the screen.</summary>
public sealed class LazyRow : Decorator
{
    Func<Control>? make;
    public LazyRow(double height, Func<Control> make)
    {
        Height = height; this.make = make;
        EffectiveViewportChanged += (_, e) =>
        {
            var v = e.EffectiveViewport;
            if (v.Height <= 0 || v.Bottom < -400 || v.Top > Height + 400) return;
            Force();
        };
    }
    public void Force() { if (make is { } m) { make = null; Child = m(); } }
}
