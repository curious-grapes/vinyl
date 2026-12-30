using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace Vinyl.UI;

/// <summary>Things outside the main window: the track-change banner, the tray icon with its hover strip, minimize to tray.</summary>
public static class Extras
{
    static BannerWindow? banner;
    static Tray? tray;
    static MediaControls? media;
    static Mpris? mpris;

    public static void Attach(AppState s, MainWindow win)
    {
        // hidden helper windows (banner, strip) must not keep the app alive after the main window closes
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desk) desk.ShutdownMode = ShutdownMode.OnMainWindowClose;
        try { win.Icon = AppIcon.Window(64); } catch { }

        s.TrackStarted += () =>
        {
            if (!s.S.Banner) return;
            try { (banner ??= new BannerWindow(s, win)).Flash(); } catch { }
        };

        try { tray = new Tray(s, win); win.HideToTray = () => tray?.HideToTray(); win.ShowFromTray = () => tray?.ShowWindow(); } catch { tray = null; }

        // the window handle exists once the window is open
        win.Opened += (_, _) => { media ??= MediaControls.Attach(s, win); mpris ??= Mpris.Attach(s, win.ComeBack, win.Quit); };

        win.PropertyChanged += (_, e) =>
        {
            if (e.Property != Window.WindowStateProperty || e.NewValue is not WindowState st) return;
            if (st == WindowState.Minimized && s.S.MinimizeToTray && tray != null)
                Dispatcher.UIThread.Post(() => { if (win.WindowState == WindowState.Minimized) tray.HideToTray(); });
        };

        win.Closed += (_, _) =>
        {
            media?.Dispose(); media = null; mpris?.Dispose(); mpris = null;
            tray?.Dispose(); tray = null; win.HideToTray = null; win.ShowFromTray = null;
            banner?.Close(); banner = null;
        };
    }
}
