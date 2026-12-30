using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Vinyl.UI;

/// <summary>A thin line filled up to the value; on hover or drag a knob gathers from the line like a drop of water, and flows back after. The whole height of the control takes the pointer.</summary>
public sealed class RangeBar : Control
{
    public double Value { get; set; }
    public double Maximum { get; set; } = 100;
    public double Minimum { get; set; }
    public double Step { get; set; }
    public double TrackHeight { get; set; } = 4;
    public IBrush Fill { get; set; } = Ui.B(C.Accent);
    public IBrush Rest { get; set; } = Ui.B(C.Track);
    /// <summary>Fires while dragging and on click.</summary>
    public event Action<double>? Changed;
    /// <summary>Fires when the drag ends.</summary>
    public event Action<double>? Committed;
    public bool Dragging { get; private set; }
    bool hover;

    public RangeBar()
    {
        Height = 18; Cursor = new Cursor(StandardCursorType.Hand); Focusable = true;
    }

    public void SetValue(double v) { if (Dragging) return; Value = v; InvalidateVisual(); }

    double FromX(double x)
    {
        var w = Math.Max(1, Bounds.Width);
        var v = Minimum + Math.Clamp(x / w, 0, 1) * (Maximum - Minimum);
        if (Step > 0) v = Math.Round(v / Step) * Step;
        return v;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Dragging = true; e.Pointer.Capture(this); Aim();
        Value = FromX(e.GetPosition(this).X); InvalidateVisual(); Changed?.Invoke(Value);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!Dragging) return;
        Value = FromX(e.GetPosition(this).X); InvalidateVisual(); Changed?.Invoke(Value);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!Dragging) return;
        Dragging = false; e.Pointer.Capture(null);
        Committed?.Invoke(Value); InvalidateVisual(); Aim();
    }

    protected override void OnPointerEntered(PointerEventArgs e) { hover = true; Aim(); }
    protected override void OnPointerExited(PointerEventArgs e) { hover = false; Aim(); }
    protected override void OnGotFocus(GotFocusEventArgs e) { base.OnGotFocus(e); keys = e.NavigationMethod != NavigationMethod.Pointer; Aim(); }
    protected override void OnLostFocus(RoutedEventArgs e) { base.OnLostFocus(e); keys = false; Aim(); }

    // ------------------------------------------------------------ the drop

    /// <summary>How much of the drop has gathered (0..1) and how fast it changes: a soft spring.</summary>
    public double Drop { get; private set; }
    double speed; bool keys, running; TimeSpan? frame; DateTime hold;
    const double R = 7;
    bool Out => hover || Dragging || keys || DateTime.UtcNow < hold;

    void Aim()
    {
        if (running || (Out ? Drop >= 1 : Drop <= 0)) return;
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        running = true; frame = null; top.RequestAnimationFrame(Gather);
    }
    void Gather(TimeSpan now)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) { running = false; return; }
        var dt = frame is { } f ? Math.Clamp((now - f).TotalSeconds, 0, 0.032) : 0.008; frame = now;
        double goal = Out ? 1 : 0;
        for (int i = 0; i < 4; i++) { speed += ((goal - Drop) * 300 - speed * 33) * dt / 4; Drop = Math.Max(0, Drop + speed * dt / 4); }
        var rest = Math.Abs(goal - Drop) < 0.002 && Math.Abs(speed) < 0.05;
        if (rest) { Drop = goal; speed = 0; }
        InvalidateVisual();
        if (rest && DateTime.UtcNow >= hold) running = false; else top.RequestAnimationFrame(Gather);
    }

    /// <summary>The page was drawn again and this bar replaces that one: a drop that was there stays, until the pointer turns out to be gone.</summary>
    public RangeBar After(RangeBar? old)
    {
        if (old == null || old.Drop <= 0) return this;
        Drop = old.Drop; speed = old.speed;
        if (old.Out) hold = DateTime.UtcNow.AddMilliseconds(150);
        return this;
    }
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); running = false; if (Drop > 0) Avalonia.Threading.Dispatcher.UIThread.Post(() => { running = false; if (Drop > 0) { running = true; frame = null; TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Gather); } }); }

    /// <summary>Half the height of the liquid at x, with the drop's middle at k: the line, thinner where water was taken from it, a neck
    /// while it gathers, and the round drop.</summary>
    double Half(double x, double k, double end, double q)
    {
        double line = TrackHeight / 2, d = x - k, mid = Math.Clamp(4 * q * (1 - q), 0, 1), st = Math.Clamp(speed * 0.012, -0.2, 0.2);
        double rx = R * q * (1 - st), ry = R * q * (1 + st);
        var a = x > end ? 0 : line * (1 - 0.28 * mid * Math.Exp(-Math.Pow((d + 26) / 22, 2)));
        if (x < line) a = Math.Min(a, Math.Sqrt(Math.Max(0, line * line - (line - x) * (line - x))));
        var c = Math.Abs(d) < rx ? ry * Math.Sqrt(1 - d * d / rx / rx) : 0;
        var w = R * (d < 0 ? 1.5 + 0.9 * mid : 0.75);
        var neck = mid * 0.55 * R * 0.62 * Math.Exp(-d * d / w / w); if (neck < 0.06) neck = 0;
        return Math.Pow(Math.Pow(Math.Max(a, neck), 4) + Math.Pow(c, 4), 0.25);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var st = Step > 0 ? Step : (Maximum - Minimum) / 20;
        if (e.Key is Key.Right or Key.Up) { Value = Math.Min(Maximum, Value + st); Changed?.Invoke(Value); Committed?.Invoke(Value); InvalidateVisual(); e.Handled = true; }
        if (e.Key is Key.Left or Key.Down) { Value = Math.Max(Minimum, Value - st); Changed?.Invoke(Value); Committed?.Invoke(Value); InvalidateVisual(); e.Handled = true; }
    }

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        // only what is drawn takes the pointer: without this it was the thin line alone
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        var y = (h - TrackHeight) / 2;
        var r = TrackHeight / 2;
        var frac = Maximum > Minimum ? Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1) : 0;
        ctx.DrawRectangle(Rest, null, new RoundedRect(new Rect(0, y, w, TrackHeight), r));
        var end = w * frac;
        if (Drop <= 0) { if (frac > 0) ctx.DrawRectangle(Fill, null, new RoundedRect(new Rect(0, y, end, TrackHeight), r)); return; }
        double k = Math.Clamp(end, R, Math.Max(R, w - R)), from = Math.Max(0, k - 80), to = Math.Min(w, k + 14), cy = h / 2;
        if (from > 0) ctx.DrawRectangle(Fill, null, new RoundedRect(new Rect(0, y, from + 1, TrackHeight), r, 0, 0, r));
        var xs = new List<double>();
        for (var x = from; x < to; x += Math.Abs(x - k) < 10 ? 0.4 : 2) xs.Add(x);
        var hs = xs.ConvertAll(x => Half(x, k, end, Drop));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(xs[0], cy), true);
            for (int i = 0; i < xs.Count; i++) c.LineTo(new Point(xs[i], cy - hs[i]));
            for (int i = xs.Count - 1; i >= 0; i--) c.LineTo(new Point(xs[i], cy + hs[i]));
            c.EndFigure(true);
        }
        ctx.DrawGeometry(Fill, null, g);
    }
}
