using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Vinyl.Core;

namespace Vinyl.UI.Views;

/// <summary>The full equalizer: known output devices on the left, the selected device's EQ on the right.</summary>
public static class EqualizerView
{
    /// <summary>The device being edited (null = the one playing now).</summary>
    static string? editName;

    static readonly Dictionary<string, string> DevIcons = new()
    {
        ["headphones"] = "M4 15v-3a8 8 0 0 1 16 0v3M4 15h3v5H5a1 1 0 0 1-1-1zM20 15h-3v5h2a1 1 0 0 0 1-1z",
        ["speaker"] = "M4 9v6h4l5 4V5L8 9zM16.5 8.5a5 5 0 0 1 0 7M19 6a8.5 8.5 0 0 1 0 12",
        ["dac"] = "M7 3h10v6H7zM9 9v4a3 3 0 0 0 6 0V9M12 16v5",
        ["tv"] = "M3 5h18v12H3zM8 21h8",
    };

    static string IconFor(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("headphone") || n.Contains("headset") || n.Contains("bluetooth") || n.Contains("airpods") || n.Contains("earbud") || n.Contains("buds")) return DevIcons["headphones"];
        if (n.Contains("hdmi") || n.Contains(" tv") || n.StartsWith("tv") || n.Contains("display") || n.Contains("monitor")) return DevIcons["tv"];
        if (n.Contains("usb") || n.Contains("dac")) return DevIcons["dac"];
        return DevIcons["speaker"];
    }

    public static Control Build(AppState s)
    {
        var devs = EqService.Devices(s);
        var playing = EqService.CurrentName(s);
        if (editName == null || !devs.Any(d => d.Name == editName)) editName = playing;
        var name = editName;

        var avail = s.W - (s.TopLayout ? 0 : s.Wide ? 220 : 64) - (s.Docked ? 340 : 0) - 40;
        var left = DeviceList(s, devs, playing, name);
        var right = Editor(s, name);
        Control body;
        if (avail >= 840)
        {
            left.Width = Math.Clamp(avail - 20 - 520, 280, 320);
            body = Ui.HGrid("Auto,*", 20, left.VA(VerticalAlignment.Top), right.VA(VerticalAlignment.Top));
        }
        else body = Ui.Col(20, left, right);

        return Ui.Scroll(new Border { Padding = new Thickness(20), Child = body }, "main");
    }

    // ------------------------------------------------------------ left: devices

    static Control DeviceList(AppState s, List<EqService.Device> devs, string playing, string sel)
    {
        var auto = s.S.EqAuto;
        var knob = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Ui.B("#FFFFFF"), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(auto ? 23 : 3, 3, 0, 0) };
        var sw = Ui.Btn(new Border { Width = 48, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.B(auto ? C.Accent : C.Off), Child = knob },
            () => { s.S.EqAuto = !s.S.EqAuto; s.S.Save(); s.Touch(); }, null, 14).Name("Switch EQ with the output device");
        var autoCard = Ui.Box(Ui.HGrid("*,Auto", 12,
                Ui.Col(2, Ui.T("Switch EQ with the output device", 14, C.Text, FontWeight.SemiBold, wrap: true), Ui.T("Saved by the device's name and ID", 12, C.Dim, wrap: true)), sw),
            C.Card, 10, new Thickness(16, 14), C.Line);

        var col = new StackPanel { Spacing = 12 };
        col.Children.Add(autoCard);
        col.Children.Add(Ui.Eyebrow("Known devices").M(4, 6, 4, 0));
        foreach (var d in devs)
        {
            var on = d.Name == sel;
            var active = d.Name == playing && d.Present;
            var eq = EqService.Get(s, d.Name);
            var icon = Ui.Box(Ui.Center(Ui.Icon(IconFor(d.Name), 20, active ? C.Green : C.Dim2, 1.8)), C.Btn, 8).W(40).Hgt(40);
            var sub = (eq.On ? "EQ: " + eq.Preset : "EQ off") + (d.Present ? "" : ", not connected");
            var text = Ui.Col(2, Ui.T(d.Name, 14, C.Text, FontWeight.Medium, trim: false, wrap: true), Ui.T(sub, 12, C.Dim));
            var pill = active ? Ui.Box(Ui.T("Playing now", 11, C.Green, FontWeight.SemiBold), "#268AD6A4", 10, new Thickness(8, 3)) : null;
            var b = Ui.Btn(Ui.HGrid("Auto,*,Auto", 12, icon, text, pill), () => { editName = d.Name; s.Touch(); }, on ? C.Btn : C.Card, 10, new Thickness(14, 12), C.Text);
            b.BorderBrush = Ui.B(on ? C.Accent : C.Line); b.BorderThickness = new Thickness(1);
            Avalonia.Automation.AutomationProperties.SetName(b, d.Name);
            col.Children.Add(b);
        }
        var note = Ui.T("A device the player hasn't seen before starts flat. Its EQ is saved the moment you change it.", 12, C.Dim, wrap: true);
        note.LineHeight = 18; note.Margin = new Thickness(4);
        col.Children.Add(note);
        return col;
    }

    // ------------------------------------------------------------ right: the editor

    static string Fmt(double v) => (v > 0 ? "+" : "") + v.ToString("0.#", CultureInfo.InvariantCulture) + " dB";

    /// <summary>Padding 6/14, minus a pixel on the right when the text's width would round up by more
    /// than half a pixel (layout rounding takes the text up to a whole pixel; the browser keeps the fraction).</summary>
    static Thickness ChipPad(string text, double size, FontWeight weight)
    {
        var tw = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Ui.Font, FontStyle.Normal, weight), size, null).WidthIncludingTrailingWhitespace;
        return new Thickness(14, 6, Math.Ceiling(tw) - tw > 0.5 ? 13 : 14, 6);
    }

    static Control Editor(AppState s, string name)
    {
        var eq = EqService.Get(s, name);
        var bands = eq.Bands.Length == 10 ? eq.Bands.ToArray() : new double[10];
        var preamp = eq.Preamp;

        var onBtn = Ui.Btn(Ui.Row(8, new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = Ui.B(eq.On ? C.Green : C.Faint) }, Ui.TI(eq.On ? "EQ on" : "EQ off", 14)),
            () => EqService.Update(s, name, e => e.On = !e.On), null, 8, new Thickness(12, 7), C.Text, "ghost").Name(eq.On ? "EQ on" : "EQ off");
        onBtn.BorderBrush = Ui.B(C.Edge); onBtn.BorderThickness = new Thickness(1);
        var reset = Ui.Btn(Ui.TI("Reset to flat", 14), () => EqService.Update(s, name, e => { e.Preset = "Flat"; e.Bands = new double[10]; e.Preamp = 0; }), null, 8, new Thickness(12, 7), C.Text, "ghost");
        reset.BorderBrush = Ui.B(C.Edge); reset.BorderThickness = new Thickness(1);
        var title = Ui.Col(2, Ui.Eyebrow("Editing"), Ui.H(name, 20));
        var head = Ui.HGrid("*,Auto,Auto", 12, title, onBtn, reset);

        var chips = Ui.Wrap(6, 6);
        foreach (var n in EqService.Presets.Select(p => p.Name).Append("Custom"))
        {
            var on = eq.Preset == n;
            var w = on ? FontWeight.SemiBold : FontWeight.Normal;
            var b = Ui.Btn(Ui.TI(n, 13, w), n == "Custom" ? null : () => EqService.SetPreset(s, name, n), on ? C.AccentSoft : null, 16, ChipPad(n, 13, w), on ? C.AccentLite : C.Dim2);
            b.BorderBrush = Ui.B(on ? C.Accent : C.Edge); b.BorderThickness = new Thickness(1);
            chips.Children.Add(b);
        }

        var curve = new EqCurve { Bands = bands, Preamp = preamp, On = eq.On, Height = 130 };

        // preamp + 10 bands
        var grid = new Grid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition(70, GridUnitType.Pixel));
        for (int i = 0; i < 10; i++) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));

        Control Column(int col, string label, double value, string valColor, string fill, string aria, Action<double> live, Action<double> commit, bool divider)
        {
            var val = Ui.T(Fmt(value), 12, valColor); val.HorizontalAlignment = HorizontalAlignment.Center;
            // 195 px gives a 187 px track (4..191)
            var slider = new VSlider { Value = value, Fill = Ui.B(fill), Height = 195, Width = 24, HorizontalAlignment = HorizontalAlignment.Center };
            Avalonia.Automation.AutomationProperties.SetName(slider, aria);
            slider.Changed += v => { val.Text = Fmt(v); live(v); };
            slider.Committed += commit;
            var lab = Ui.T(label, 12, C.Dim); lab.HorizontalAlignment = HorizontalAlignment.Center;
            // slider and name together are a fixed 220 px block, a little taller than its content
            var block = new StackPanel { Spacing = 8, Height = 221, Children = { slider, lab } };
            var c = new StackPanel { Spacing = 8, Children = { val, block } };
            Control cell = c;
            if (divider) cell = new Border { BorderBrush = Ui.B(C.Line), BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(0, 0, 6, 0), Child = c };
            Grid.SetColumn(cell, col);
            return cell;
        }

        grid.Children.Add(Column(0, "Preamp", preamp, C.Text, C.Dim2, "Preamp",
            v => { curve.Preamp = v; curve.InvalidateVisual(); EqService.Preview(s, name, v, bands); },
            v => EqService.Update(s, name, e => e.Preamp = v), true));
        for (int i = 0; i < 10; i++)
        {
            var k = i;
            grid.Children.Add(Column(i + 1, Presets.Bands[i], bands[i], bands[i] == 0 ? C.Dim : C.AccentLite, C.Accent, Presets.Bands[i] + " Hz band",
                v => { bands[k] = v; curve.InvalidateVisual(); EqService.Preview(s, name, curve.Preamp, bands); },
                v => EqService.Update(s, name, e => { bands[k] = v; e.Bands = bands.ToArray(); e.Preset = "Custom"; e.On = true; }), false));
        }

        var notes = Ui.Wrap(20, 8, Ui.T("Each slider goes from −12 to +12 dB", 12, C.Dim), Ui.T("Preamp lowers automatically when boosts could clip", 12, C.Dim), Ui.T("Saved per device · synced with the library", 12, C.Dim));

        return Ui.Box(Ui.Col(16, head, chips, curve, grid, notes), C.Card, 12, new Thickness(20, 18), C.Line);
    }
}

/// <summary>The EQ's response curve (1000×160 units stretched, dashed 0 dB line, filled area).</summary>
sealed class EqCurve : Control
{
    public double[] Bands = new double[10];
    public double Preamp;
    public bool On = true;

    public override void Render(DrawingContext ctx)
    {
        var w = Bounds.Width; var h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var sx = w / 1000; var sy = h / 160;
        using (ctx.PushClip(new RoundedRect(new Rect(0, 0, w, h), 8)))
        {
            ctx.FillRectangle(Ui.B(C.Light ? "#0D000000" : "#33000000"), new Rect(0, 0, w, h));
            ctx.DrawLine(new Pen(Ui.B(C.Edge), 1, new DashStyle(new double[] { 6, 6 }, 0)), new Point(0, 80 * sy), new Point(w, 80 * sy));
            var pts = new List<Point>();
            for (int x = 0; x <= 100; x++)
            {
                var pos = x / 100.0 * 9; double y = 0;
                for (int i = 0; i < Bands.Length; i++) y += Bands[i] * Math.Exp(-Math.Pow(pos - i, 2) / 0.9);
                y += Preamp * 0.3;
                pts.Add(new Point(x * 10 * sx, (80 - Math.Clamp(y, -14, 14) * 5) * sy));
            }
            var fill = new StreamGeometry();
            using (var g = fill.Open())
            {
                g.BeginFigure(pts[0], true);
                foreach (var p in pts.Skip(1)) g.LineTo(p);
                g.LineTo(new Point(w, h)); g.LineTo(new Point(0, h));
                g.EndFigure(true);
            }
            var line = new StreamGeometry();
            using (var g = line.Open())
            {
                g.BeginFigure(pts[0], false);
                foreach (var p in pts.Skip(1)) g.LineTo(p);
                g.EndFigure(false);
            }
            var col = Ui.Col(C.Map(On ? C.Accent : C.Faint));
            ctx.DrawGeometry(new SolidColorBrush(On ? Color.FromArgb(31, col.R, col.G, col.B) : Color.FromArgb(10, 255, 255, 255)), null, fill);
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(col), 3) { LineJoin = PenLineJoin.Round }, line);
        }
    }
}

/// <summary>A vertical slider: −12..12 dB in 0.5 steps, filled from the bottom.</summary>
sealed class VSlider : Control
{
    public double Value, Minimum = -12, Maximum = 12, Step = 0.5;
    public IBrush Fill = Ui.B(C.Accent);
    public event Action<double>? Changed;
    public event Action<double>? Committed;
    bool dragging;
    const double Thumb = 16, TrackW = 8;

    public VSlider()
    {
        Focusable = true; Cursor = new Cursor(StandardCursorType.Hand);
    }

    double Top => Thumb / 2;
    double Span => Math.Max(1, Bounds.Height - Thumb);
    double YOf(double v) => Top + (1 - (v - Minimum) / (Maximum - Minimum)) * Span;
    double FromY(double y)
    {
        var v = Minimum + (1 - Math.Clamp((y - Top) / Span, 0, 1)) * (Maximum - Minimum);
        return Math.Clamp(Math.Round(v / Step) * Step, Minimum, Maximum);
    }

    void Set(double v, bool commit)
    {
        v = Math.Clamp(v, Minimum, Maximum);
        if (v != Value) { Value = v; InvalidateVisual(); Changed?.Invoke(v); }
        if (commit) Committed?.Invoke(Value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) { Set(0, true); e.Handled = true; return; } // double-click: back to 0 dB
        dragging = true; e.Pointer.Capture(this); Focus();
        Set(FromY(e.GetPosition(this).Y), false);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (dragging) Set(FromY(e.GetPosition(this).Y), false);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!dragging) return;
        dragging = false; e.Pointer.Capture(null);
        Committed?.Invoke(Value);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (dragging) { dragging = false; Committed?.Invoke(Value); }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Set(Value + Math.Sign(e.Delta.Y) * Step, true);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var d = e.Key switch { Key.Up or Key.Right => Step, Key.Down or Key.Left => -Step, Key.PageUp => 3, Key.PageDown => -3, _ => 0.0 };
        if (e.Key == Key.Home) { Set(Maximum, true); e.Handled = true; }
        else if (e.Key == Key.End) { Set(Minimum, true); e.Handled = true; }
        else if (d != 0) { Set(Value + d, true); e.Handled = true; }
    }

    public override void Render(DrawingContext ctx)
    {
        var cx = Bounds.Width / 2;
        var top = Top; var bottom = Top + Span;
        var y = YOf(Value);
        ctx.DrawRectangle(Ui.B(C.Track), new Pen(Ui.B("#00FFFFFF"), 1), new RoundedRect(new Rect(cx - TrackW / 2 + 0.5, top - TrackW / 2 + 0.5, TrackW - 1, bottom - top + TrackW - 1), TrackW / 2));
        // the fill sits inside the track's 1 px border
        ctx.DrawRectangle(Fill, null, new RoundedRect(new Rect(cx - TrackW / 2 + 1, y, TrackW - 2, bottom - y + TrackW / 2 - 1), TrackW / 2 - 1));
        ctx.DrawEllipse(Fill, IsFocused ? new Pen(Ui.B("#FFFFFF"), 2) : null, new Point(cx, y), Thumb / 2, Thumb / 2);
    }
}
