using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Vinyl.UI;

/// <summary>Switches between the dark and the light theme: the colour table, the styles, and what Avalonia draws itself (text cursor, tips, scroll bars).</summary>
public static class ThemeService
{
    static Styles? hover;
    static Application? owner; // tests start a new application for each test

    public static void Apply(string theme)
    {
        var app = Application.Current;
        var light = theme == "light";
        if (app == null || light == C.IsLight && hover != null && owner == app) return;
        if (owner != app) { owner = app; hover = null; }
        C.IsLight = light; C.Hovered();
        app.RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        if (hover != null) app.Styles.Remove(hover);
        app.Styles.Add(hover = Ui.HoverStyles());
        // quiet scroll bars
        var thumb = Ui.B(C.Off);
        foreach (var k in new[] { "ScrollBarPanningThumbBackground", "ScrollBarThumbBackground", "ScrollBarThumbFillPointerOver", "ScrollBarThumbFill" }) app.Resources[k] = thumb;
        app.Resources["ScrollBarThumbFillPressed"] = Ui.B("#66FFFFFF");
        foreach (var k in new[] { "ScrollBarBackground", "ScrollBarBackgroundPointerOver", "ScrollBarTrackFill", "ScrollBarTrackFillPointerOver", "ScrollBarTrackStroke", "ScrollBarTrackStrokePointerOver" }) app.Resources[k] = Brushes.Transparent;
    }
}
