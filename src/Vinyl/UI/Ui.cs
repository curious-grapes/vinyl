using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Colours. Surfaces are translucent so the cover backdrop shows through; only pop-ups are solid.
/// The constants name the dark theme's colours; Ui.B gives the light theme's instead when that one is on.</summary>
public static class C
{
    public const string Bg = "#17171A", Panel = "#4D000000", Line = "#14FFFFFF", Edge = "#1FFFFFFF", Card = "#0BFFFFFF", Field = "#14FFFFFF",
        Text = "#F4F4F5", Dim = "#A6FFFFFF", Dim2 = "#CCFFFFFF", Faint = "#73FFFFFF", Strong = "#FEFEFE",
        Hover = "#12FFFFFF", Ghost = "#1AFFFFFF", Sel = "#21FFFFFF", SelEdge = "#00FFFFFF", Track = "#33FFFFFF", Off = "#40FFFFFF",
        PopEdge = "#1FFFFFFF", Btn = "#17FFFFFF", Heart = "#F2707A", Blue = "#9CC1E6", Green = "#8AD6A4", Yellow = "#E9CB8E", Red = "#F5A3A3";

    static readonly Dictionary<string, string> light = new()
    {
        [Bg] = "#ECECF0", [Panel] = "#B8FFFFFF", [Line] = "#17000000", [Edge] = "#24000000", [Card] = "#0A000000",
        [Text] = "#1B1B1F", [Dim] = "#A3000000", [Dim2] = "#C7000000", [Faint] = "#7D000000", [Strong] = "#000000",
        [Hover] = "#0D000000", [Ghost] = "#14000000", [Sel] = "#1A000000", [Track] = "#2E000000", [Off] = "#40000000",
        [Btn] = "#12000000", [Heart] = "#D43C4B", [Blue] = "#2C6CA8", [Green] = "#1F7A41", [Yellow] = "#8A5E00", [Red] = "#B3261E",
        ["#1CFFFFFF"] = "#17000000", ["#4DFFFFFF"] = "#59000000", ["#66FFFFFF"] = "#73000000",
    };
    /// <summary>The light theme is on.</summary>
    public static bool IsLight;
    static int dark;
    /// <summary>Light colours are wanted right now: the light theme is on, and this isn't a part that is always dark.</summary>
    public static bool Light => IsLight && dark == 0;
    /// <summary>What is built inside stays dark in both themes: things that lie on a picture.</summary>
    public static IDisposable AlwaysDark() { dark++; return new Undo(); }
    sealed class Undo : IDisposable { public void Dispose() => dark--; }
    public static string Map(string hex) => Light && light.TryGetValue(hex, out var v) ? v : hex;

    /// <summary>Solid pop-up surface, tinted a little by the backdrop.</summary>
    public static string Pop => Light ? PopLight : PopDark;
    public static string PopDark = "#26262A", PopLight = "#FAFAFB";

    public const string DefaultAccent = "#F2A93B";
    /// <summary>An accent and its shades.</summary>
    sealed record Shades(string Main, string Text, string Soft, string Lite, string Hover);
    static Shades onDark = Make(DefaultAccent), onLight = Make(Readable(DefaultAccent));
    static Shades Now => Light ? onLight : onDark;
    public static string Accent => Now.Main;
    public static string AccentText => Now.Text;
    public static string AccentSoft => Now.Soft;
    public static string AccentLite => Now.Lite;
    public static string AccentHover => Now.Hover;
    /// <summary>The accent as it was chosen, before the light theme darkens it.</summary>
    public static string AccentRaw => onDark.Main;

    /// <summary>Sets the accent and derives its shades. Rebuild after it (s.Touch()).</summary>
    public static void SetAccent(string hex) { onDark = Make(hex); onLight = Make(Readable(hex)); Hovered(); }
    public static void Hovered() => Ui.AccentHoverBrush.Color = Color.Parse(AccentHover);

    static double Lum(Color a)
    {
        static double L(byte c) { var v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
        return 0.2126 * L(a.R) + 0.7152 * L(a.G) + 0.0722 * L(a.B);
    }
    /// <summary>The same hue, dark enough to read as text on a light page.</summary>
    static string Readable(string hex)
    {
        var c = Color.Parse(hex); var h = c.ToHsl(); var l = h.L;
        while (1.05 / (Lum(c) + 0.05) < 5 && l > 0.05) { l -= 0.01; c = HslColor.FromHsl(h.H, h.S, l).ToRgb(); }
        return $"#{c.R:X2}{c.G:X2}{c.B:X2}";
    }
    static Shades Make(string hex)
    {
        var a = Color.Parse(hex);
        static string Mix(Color x, Color y, double t) => $"#{(int)(x.R + (y.R - x.R) * t):X2}{(int)(x.G + (y.G - x.G) * t):X2}{(int)(x.B + (y.B - x.B) * t):X2}";
        var white = Colors.White; var black = Colors.Black;
        var m = $"#{a.R:X2}{a.G:X2}{a.B:X2}";
        return new(m, Lum(a) > 0.2 ? Mix(a, black, 0.88) : "#FFFFFF", "#2B" + m[1..], Mix(a, white, 0.28), Mix(a, white, 0.15));
    }
}

public static class Ui
{
    static readonly Dictionary<string, IBrush> brushes = new();
    public static IBrush B(string hex)
    {
        hex = C.Map(hex);
        if (brushes.TryGetValue(hex, out var b)) return b;
        b = hex.StartsWith("rgba", StringComparison.Ordinal) ? new ImmutableSolidColorBrush(ParseRgba(hex)) : new ImmutableSolidColorBrush(Color.Parse(hex));
        brushes[hex] = b;
        return b;
    }
    public static Color Col(string hex) => hex.StartsWith("rgba", StringComparison.Ordinal) ? ParseRgba(hex) : Color.Parse(hex);
    static Color ParseRgba(string s)
    {
        var p = s[(s.IndexOf('(') + 1)..s.IndexOf(')')].Split(',').Select(x => double.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        return Color.FromArgb((byte)Math.Round((p.Length > 3 ? p[3] : 1) * 255), (byte)p[0], (byte)p[1], (byte)p[2]);
    }

    /// <summary>Changes colour with the accent (styles can't be rebuilt cheaply).</summary>
    public static readonly SolidColorBrush AccentHoverBrush = new(Color.Parse("#F5B85A"));

    /// <summary>The system's own font on Windows; Inter elsewhere.</summary>
    public static readonly FontFamily Font = OperatingSystem.IsWindows() ? new("Segoe UI, $Default") : new("fonts:Inter#Inter, $Default");
    public static readonly FontFamily HeadFont = Font;

    // ------------------------------------------------------------ text

    public static TextBlock T(string text, double size = 14, string color = C.Text, FontWeight weight = FontWeight.Normal, bool trim = true, bool wrap = false)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center };
        if (color != "") t.Foreground = B(color);
        if (wrap) t.TextWrapping = TextWrapping.Wrap;
        else if (trim) t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    /// <summary>Text that follows the parent's Foreground (so hover colour changes reach it).</summary>
    public static TextBlock TI(string text, double size = 14, FontWeight weight = FontWeight.Normal, bool trim = true)
    {
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center };
        if (trim) t.TextTrimming = TextTrimming.CharacterEllipsis;
        return t;
    }

    public static TextBlock H(string text, double size = 24) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeight.Bold, FontFamily = HeadFont, Foreground = B(C.Text),
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>A quiet section label.</summary>
    public static TextBlock Eyebrow(string text, double size = 13, string color = C.Dim) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, Foreground = B(color),
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Digits of equal width.</summary>
    public static TextBlock Tnum(this TextBlock t) { t.FontFeatures = new FontFeatureCollection { FontFeature.Parse("tnum") }; return t; }

    // ------------------------------------------------------------ layout

    public static StackPanel Row(double gap, params Control?[] kids)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap };
        foreach (var k in kids) if (k != null) { if (k.VerticalAlignment == VerticalAlignment.Stretch) k.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(k); }
        return p;
    }

    public static StackPanel Col(double gap, params Control?[] kids)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = gap };
        foreach (var k in kids) if (k != null) p.Children.Add(k);
        return p;
    }

    /// <summary>A one-row grid. cols like "Auto,*,Auto". Children go in order into the columns; null leaves a column empty.</summary>
    public static Grid HGrid(string cols, double gap, params Control?[] kids)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols), ColumnSpacing = gap };
        for (int i = 0; i < kids.Length; i++)
        {
            var k = kids[i]; if (k == null) continue;
            Grid.SetColumn(k, i);
            if (k.VerticalAlignment == VerticalAlignment.Stretch) k.VerticalAlignment = VerticalAlignment.Center;
            g.Children.Add(k);
        }
        return g;
    }

    public static Grid VGrid(string rows, double gap, params Control?[] kids)
    {
        var g = new Grid { RowDefinitions = new RowDefinitions(rows), RowSpacing = gap };
        for (int i = 0; i < kids.Length; i++) { var k = kids[i]; if (k == null) continue; Grid.SetRow(k, i); g.Children.Add(k); }
        return g;
    }

    public static WrapPanel Wrap(double hgap, double vgap, params Control?[] kids)
    {
        var p = new WrapPanel { Orientation = Orientation.Horizontal, ItemSpacing = hgap, LineSpacing = vgap };
        foreach (var k in kids) if (k != null) p.Children.Add(k);
        return p;
    }

    public static Border Box(Control? child, string? bg = null, double radius = 0, Thickness? pad = null, string? border = null, Thickness? borderW = null)
    {
        var b = new Border { Child = child, CornerRadius = new CornerRadius(radius) };
        if (bg != null) b.Background = B(bg);
        if (pad != null) b.Padding = pad.Value;
        if (border != null) { b.BorderBrush = B(border); b.BorderThickness = borderW ?? new Thickness(1); }
        return b;
    }

    public static Thickness P(double all) => new(all);
    public static Thickness P(double v, double h) => new(h, v);
    public static Thickness P(double t, double r, double b, double l) => new(l, t, r, b);

    public static Border Sep(bool vertical = false, string color = C.Line, double length = double.NaN)
        => vertical ? new Border { Width = 1, Height = length, Background = B(color) } : new Border { Height = 1, Background = B(color) };

    public static Control Gap(double w, double h = 0) => new Border { Width = w, Height = h };

    // ------------------------------------------------------------ buttons

    /// <summary>A flat button: no chrome, content as given. classes: "ghost" (hover #23262B + white), "row" (hover #1C1E22), "nv", "heart".</summary>
    public static Button Btn(Control content, Action? click, string? bg = null, double radius = 8, Thickness? pad = null, string? fg = null, string? cls = null, string? tip = null)
    {
        var b = new Button { Content = content, Theme = Flat, CornerRadius = new CornerRadius(radius), Padding = pad ?? new Thickness(0) };
        if (bg != null) { b.Background = B(bg); b.Classes.Add("filled"); }
        if (fg != null) b.Foreground = B(fg);
        else if (C.IsLight) b.Foreground = B(C.Text);
        if (cls != null) foreach (var c in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries)) b.Classes.Add(c);
        if (C.IsLight && !C.Light) b.Classes.Add("dk"); // a dark part of the light window: dark hover too
        if (click != null) b.Click += (_, e) => { e.Handled = true; click(); };
        if (tip != null) ToolTip.SetTip(b, tip);
        return b;
    }

    /// <summary>A square icon button.</summary>
    public static Button IconBtn(string icon, double size, double iconSize, Action? click, string fg = C.Dim2, string? bg = null, double radius = 8, string cls = "ghost", string? tip = null, double stroke = 2)
    {
        var b = Btn(Center(Icon(icon, iconSize, null, stroke)), click, bg, radius, null, fg, cls, tip);
        b.Width = size; b.Height = size;
        return b;
    }

    /// <summary>The quiet filled button.</summary>
    public static Button Secondary(string text, Action? click, string? icon = null, double fontSize = 14)
    {
        var content = icon == null ? (Control)TI(text, fontSize, FontWeight.Medium) : Row(8, Icon(icon, 16, null, 2), TI(text, fontSize, FontWeight.Medium));
        var b = Btn(content, click, C.Btn, 6, new Thickness(14, 7), C.Text, "ghost");
        return b;
    }

    /// <summary>The accent button.</summary>
    public static Button Primary(string text, Action? click, string? icon = null, double fontSize = 14)
    {
        var content = icon == null ? (Control)TI(text, fontSize, FontWeight.SemiBold) : Row(8, Icon(icon, 16, null, 2, fill: icon == "play"), TI(text, fontSize, FontWeight.SemiBold));
        return Btn(content, click, C.Accent, 6, new Thickness(16, 7), C.AccentText, "primary");
    }

    public static Control Center(Control c) { c.HorizontalAlignment = HorizontalAlignment.Center; c.VerticalAlignment = VerticalAlignment.Center; return c; }

    /// <summary>A small on/off switch; the knob slides.</summary>
    public static Button Switch(bool on, Action toggle, string? label = null)
    {
        var knob = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = B(on ? C.AccentText : C.Dim2), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(on ? 24 : 4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var track = new Border { Width = 40, Height = 20, CornerRadius = new CornerRadius(10), Background = B(on ? C.Accent : "#00FFFFFF"), BorderBrush = B(on ? C.Accent : C.Faint), BorderThickness = new Thickness(1), Child = knob };
        if (on) knob.Margin = new Thickness(22, 0, 0, 0); else knob.Margin = new Thickness(3, 0, 0, 0);
        var b = Btn(track, toggle, null, 10);
        if (label != null) Avalonia.Automation.AutomationProperties.SetName(b, label);
        return b;
    }

    /// <summary>Two or more choices side by side.</summary>
    public static Control Segmented(params (string N, bool On, Action Go)[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var (n, on, go) in items)
            row.Children.Add(Btn(TI(n, 13, on ? FontWeight.SemiBold : FontWeight.Normal), go, on ? C.Sel : null, 5, new Thickness(12, 5), on ? C.Text : C.Dim2, on ? null : "row"));
        return new Border { Background = B(C.Card), CornerRadius = new CornerRadius(7), Padding = new Thickness(2), Child = row, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    }

    // ------------------------------------------------------------ icons

    /// <summary>An icon from Icons (or raw SVG path data) drawn in a 24-unit box. color null = follow Foreground.</summary>
    public static Control Icon(string nameOrPath, double size, string? color = null, double stroke = 1.8, bool fill = false)
    {
        var data = Icons.Get(nameOrPath);
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Icons.Geo(data), StrokeThickness = stroke, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        };
        if (color != null) { path.Stroke = B(color); if (fill) path.Fill = B(color); }
        else
        {
            path.Bind(Avalonia.Controls.Shapes.Shape.StrokeProperty, path.GetObservable(TextElement.ForegroundProperty));
            if (fill) path.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, path.GetObservable(TextElement.ForegroundProperty));
        }
        var canvas = new Canvas { Width = 24, Height = 24, Children = { path } };
        return new Viewbox { Width = size, Height = size, Stretch = Stretch.Uniform, Child = canvas, IsHitTestVisible = false };
    }

    /// <summary>Icon with a filled body and a stroke, for heart toggles.</summary>
    public static Control Heart(bool on, double size, string offColor = C.Faint)
    {
        var col = on ? C.Heart : offColor;
        var path = new Avalonia.Controls.Shapes.Path { Data = Icons.Geo(Icons.Get("heart")), StrokeThickness = 1.9, StrokeJoin = PenLineJoin.Round, Stroke = B(col) };
        if (on) path.Fill = B(col);
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } }, IsHitTestVisible = false };
    }

    // ------------------------------------------------------------ covers

    /// <summary>Album art, or a plain sleeve in the album's colour (with its title when large enough).</summary>
    public static Border Cover(Album? al, double size, double radius = 4, string? color = null) => Art(al, null, size, radius, color);

    public static Border Cover(Track? t, double size, double radius = 4) { var (al, own) = Covers.Pick(t); return Art(al, own ?? (al == null ? t : null), size, radius, t?.Color); }

    static Border Art(Album? al, Track? t, double size, double radius, string? color)
    {
        var b = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), ClipToBounds = true };
        var img = new Image { Stretch = Stretch.UniformToFill };
        RenderOptions.SetBitmapInterpolationMode(img, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        if (Covers.Fill(img, al, t, size)) { b.Background = B(C.Btn); b.Child = img; return b; }
        if (al == null && t == null) { b.Background = B(C.Btn); b.Child = Center(Icon("song", size * 0.42, C.Faint, 1.6)); return b; }
        var h = Col(color ?? al?.Color ?? "#55555C").ToHsl();
        Color Shade(double l) => HslColor.FromHsl(h.H, Math.Min(h.S, 0.38), l).ToRgb();
        b.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative), EndPoint = new RelativePoint(0.4, 1, RelativeUnit.Relative),
            GradientStops = { new GradientStop(Shade(0.44), 0), new GradientStop(Shade(0.28), 1) },
        };
        if (size < 90 || al == null) b.Child = Center(Icon("song", size * 0.42, "#99FFFFFF", 1.6));
        else
        {
            var fs = Math.Clamp(size * 0.085, 13, 22);
            b.Child = Col(1,
                new TextBlock { Text = al.Name, FontSize = fs, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = fs * 1.2 },
                new TextBlock { Text = al.Artist, FontSize = Math.Max(11.5, fs * 0.72), Foreground = B("#B3FFFFFF"), TextTrimming = TextTrimming.CharacterEllipsis })
                .M(fs * 0.85, fs * 0.8, fs * 0.85, fs * 0.8);
        }
        return b;
    }

    /// <summary>The colour that stands for an album: the average of its art, or its palette colour.</summary>
    public static string ColorOf(Track? t) => t == null ? "#4A4F57" : Covers.ColorOf(t);

    static readonly Dictionary<string, BoxShadows> shadows = new();
    /// <summary>A shadow, written for the dark theme; on light pages the same one is softer.</summary>
    public static BoxShadows Sh(string v)
    {
        var key = (C.Light ? "l" : "d") + v;
        if (shadows.TryGetValue(key, out var b)) return b;
        var w = v;
        if (C.Light) { var i = v.LastIndexOf('#'); w = v[..(i + 1)] + ((int)(Convert.ToInt32(v.Substring(i + 1, 2), 16) * 0.45)).ToString("X2") + v[(i + 3)..]; }
        return shadows[key] = BoxShadows.Parse(w);
    }

    // ------------------------------------------------------------ misc

    /// <summary>A scroll area whose offset survives rebuilds of the same page. group: "main", "q", or any name.</summary>
    public static ScrollViewer Scroll(Control content, string group, bool horizontal = false)
    {
        var sv = new ScrollViewer
        {
            Content = content, Tag = "sr:" + group,
            HorizontalScrollBarVisibility = horizontal ? Avalonia.Controls.Primitives.ScrollBarVisibility.Auto : Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        return sv;
    }

    /// <summary>Right-click (or the menu key) calls back with the pointer position in window coordinates.</summary>
    public static T OnContext<T>(this T c, Action<Point> open) where T : Control
    {
        c.ContextRequested += (s, e) =>
        {
            e.Handled = true;
            var top = TopLevel.GetTopLevel(c);
            Point p;
            if (top != null && e.TryGetPosition(top, out var pt)) p = pt;
            else { var r = c.TranslatePoint(new Point(c.Bounds.Width - 20, c.Bounds.Height), (Visual?)top ?? c) ?? new Point(200, 200); p = r; }
            open(p);
        };
        return c;
    }

    public static T Tip<T>(this T c, string tip) where T : Control { ToolTip.SetTip(c, tip); return c; }
    public static T Name<T>(this T c, string name) where T : Control { Avalonia.Automation.AutomationProperties.SetName(c, name); return c; }
    public static T Cls<T>(this T c, string cls) where T : Control { foreach (var x in cls.Split(' ', StringSplitOptions.RemoveEmptyEntries)) c.Classes.Add(x); return c; }
    public static T M<T>(this T c, double l, double t, double r, double b) where T : Control { c.Margin = new Thickness(l, t, r, b); return c; }
    public static T W<T>(this T c, double w) where T : Control { c.Width = w; return c; }
    public static T Hgt<T>(this T c, double h) where T : Control { c.Height = h; return c; }
    public static T HA<T>(this T c, HorizontalAlignment a) where T : Control { c.HorizontalAlignment = a; return c; }
    public static T VA<T>(this T c, VerticalAlignment a) where T : Control { c.VerticalAlignment = a; return c; }
    public static T Op<T>(this T c, double o) where T : Control { c.Opacity = o; return c; }
    public static T Dock<T>(this T c, Avalonia.Controls.Dock d) where T : Control { DockPanel.SetDock(c, d); return c; }

    // ------------------------------------------------------------ theme

    public static ControlTheme Flat { get; } = MakeFlat();

    static ControlTheme MakeFlat()
    {
        using var _ = C.AlwaysDark(); // made once; on light pages Btn sets the colour itself
        var t = new ControlTheme(typeof(Button));
        t.Setters.Add(new Setter(Button.BackgroundProperty, Brushes.Transparent));
        t.Setters.Add(new Setter(Button.ForegroundProperty, B(C.Text)));
        t.Setters.Add(new Setter(Button.BorderThicknessProperty, new Thickness(0)));
        t.Setters.Add(new Setter(Button.PaddingProperty, new Thickness(0)));
        t.Setters.Add(new Setter(Button.CursorProperty, new Cursor(StandardCursorType.Hand)));
        t.Setters.Add(new Setter(Button.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        t.Setters.Add(new Setter(Button.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        t.Setters.Add(new Setter(Button.FocusAdornerProperty, null));
        t.Setters.Add(new Setter(Button.TemplateProperty, new FuncControlTemplate<Button>((b, _) =>
        {
            // bound with the priority of a template: a plain binding would win over the colours of HoverStyles
            var p = new ContentPresenter { Name = "PART_ContentPresenter" };
            void Same(AvaloniaProperty to, AvaloniaProperty from) => p.Bind(to, b.GetObservable(from), BindingPriority.Template);
            Same(ContentPresenter.ContentProperty, Button.ContentProperty);
            Same(ContentPresenter.BackgroundProperty, Button.BackgroundProperty);
            Same(ContentPresenter.BorderBrushProperty, Button.BorderBrushProperty);
            Same(ContentPresenter.BorderThicknessProperty, Button.BorderThicknessProperty);
            Same(ContentPresenter.CornerRadiusProperty, Button.CornerRadiusProperty);
            Same(ContentPresenter.PaddingProperty, Button.PaddingProperty);
            Same(ContentPresenter.ForegroundProperty, Button.ForegroundProperty);
            Same(ContentPresenter.HorizontalContentAlignmentProperty, Button.HorizontalContentAlignmentProperty);
            Same(ContentPresenter.VerticalContentAlignmentProperty, Button.VerticalContentAlignmentProperty);
            return p;
        })));
        return t;
    }

    /// <summary>Hovering a .trow marks the parts inside it (.add, .art) with .hov. A style selector for "inside a hovered .trow" would do
    /// the same, but Avalonia then makes every control listen to all its ancestors, the window included, and never frees it.</summary>
    static readonly IDisposable rowHover = InputElement.IsPointerOverProperty.Changed.AddClassHandler<Control>((row, e) =>
    {
        if (!row.Classes.Contains("trow")) return;
        var on = e.NewValue is true;
        foreach (var v in row.GetVisualDescendants()) if (v is Control c && (c.Classes.Contains("add") || c.Classes.Contains("art"))) c.Classes.Set("hov", on);
    });

    /// <summary>Hover rules.</summary>
    public static Styles HoverStyles()
    {
        var s = new Styles();
        Style Sty(Func<Selector?, Selector> sel, params (AvaloniaProperty p, object v)[] set)
        {
            var st = new Style(sel);
            foreach (var (p, v) in set) st.Setters.Add(new Setter(p, v));
            return st;
        }
        Selector Part(Selector x) => x.Template().OfType<ContentPresenter>().Name("PART_ContentPresenter");
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("ghost").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Ghost)), (ContentPresenter.ForegroundProperty, B(C.Strong))));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("row").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Hover))));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("nv").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Hover))));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("heart").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Ghost))));
        using (C.AlwaysDark()) s.Add(Sty(x => Part(x!.OfType<Button>().Class("ghost").Class("dk").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Ghost)), (ContentPresenter.ForegroundProperty, B(C.Strong))));
        // on a button that is grey already the usual hover can't be seen
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("ghost").Class("filled").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Track))));
        using (C.AlwaysDark()) s.Add(Sty(x => Part(x!.OfType<Button>().Class("ghost").Class("filled").Class("dk").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B(C.Track))));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("primary").Class(":pointerover")), (ContentPresenter.BackgroundProperty, AccentHoverBrush)));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("winclose").Class(":pointerover")), (ContentPresenter.BackgroundProperty, B("#C42B1C")), (ContentPresenter.ForegroundProperty, Brushes.White)));
        s.Add(Sty(x => Part(x!.OfType<Button>().Class("mi").Class(":focus-visible")), (ContentPresenter.BackgroundProperty, B(C.Ghost))));
        s.Add(Sty(x => x!.OfType<Border>().Class("row").Class(":pointerover"), (Border.BackgroundProperty, B(C.Hover))));
        s.Add(Sty(x => x!.OfType<Border>().Class("field"), (Border.BackgroundProperty, B(C.Field)), (Border.BorderBrushProperty, Brushes.Transparent)));
        s.Add(Sty(x => x!.OfType<Border>().Class("field").Class(":pointerover"), (Border.BackgroundProperty, B("#1CFFFFFF"))));
        s.Add(Sty(x => x!.OfType<Border>().Class("field").Class(":focus-within"), (Border.BackgroundProperty, B("#1CFFFFFF")), (Border.BorderBrushProperty, B("#4DFFFFFF"))));
        s.Add(Sty(x => x!.OfType<Button>().Class(":disabled"), (Visual.OpacityProperty, 0.4)));
        // controls that only show on hover of their row: .trow .add, .frow .more
        s.Add(Sty(x => x!.Class("add"), (Visual.OpacityProperty, 0.0)));
        s.Add(Sty(x => x!.Class("add").Class("hov"), (Visual.OpacityProperty, 1.0)));
        s.Add(Sty(x => x!.Class("add").Class(":focus-visible"), (Visual.OpacityProperty, 1.0)));
        s.Add(Sty(x => x!.Class("add").Class("on"), (Visual.OpacityProperty, 1.0)));
        s.Add(Sty(x => x!.OfType<Button>().Class(":pressed"), (Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse("scale(0.97)"))));
        // thin dark scroll bars
        s.Add(Sty(x => x!.OfType<Avalonia.Controls.Primitives.ScrollBar>(), (Avalonia.Controls.Primitives.ScrollBar.AllowAutoHideProperty, true)));
        return s;
    }
}
