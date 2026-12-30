using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Vinyl.Core;
using Vinyl.UI;

namespace Vinyl;

public sealed class App : Application
{
    public static string[] Args { get; set; } = Array.Empty<string>();
    /// <summary>After an update: "ok" or "failed".</summary>
    public static string? Updated { get; set; }
    /// <summary>Drawing with the graphics card, as it was decided at start.</summary>
    public static bool Hardware { get; set; } = true;

    /// <summary>Closes Vinyl and opens it again; the song and the place in it come back.</summary>
    public static void Restart()
    {
        if (Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow win } || Environment.ProcessPath is not { } exe) return;
        afterwards = () => { try { var p = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false }; foreach (var a in Args) p.ArgumentList.Add(a); System.Diagnostics.Process.Start(p); } catch (Exception e) { Log.Error("restart", e); } };
        win.Quitting = true; win.Close();
    }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
        ThemeService.Apply("dark");
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desk)
        {
            var opt = Options.Parse(Args);
            var s = Boot.Create(opt);
            var win = new MainWindow(s);
            Boot.Attach(s, win, opt);
            desk.MainWindow = win;
            desk.ShutdownRequested += (_, _) => Boot.Shutdown(s);
            desk.Exit += (_, e) => Ended(e.ApplicationExitCode);
        }
        base.OnFrameworkInitializationCompleted();
    }

    static Action? afterwards; // starts Vinyl again

    /// <summary>All windows are closed and everything is saved.</summary>
    static void Ended(int code)
    {
        OneInstance.Current?.Dispose(); OneInstance.Current = null;
        afterwards?.Invoke();
        // Avalonia passes on what it hears on the session bus (any program that starts or ends) to the window thread, and crashes when that thread has just ended.
        // So here the program ends first.
        if (OperatingSystem.IsLinux()) Environment.Exit(code);
    }
}

public sealed class Options
{
    public string? Library, Home;
    public bool Sim, Mini, Demo, NoScan;
    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--library" when i + 1 < args.Length: o.Library = args[++i]; break;
                case "--home" when i + 1 < args.Length: o.Home = args[++i]; break;
                case "--sim": o.Sim = true; break;
                case "--mini": o.Mini = true; break;
#if DEBUG
                // Sample "now playing" state for screenshots only; release builds always start empty.
                case "--demo": o.Demo = true; break;
#endif
                case "--no-scan": o.NoScan = true; break;
            }
        }
        return o;
    }
}

/// <summary>Wires settings, library, engine and state together (shared by the app and the tests).</summary>
public static class Boot
{
    public static AppState Create(Options o, IPlayerEngine? engine = null)
    {
        var settings = Settings.Load(o.Home);
        var root = o.Library ?? (settings.LibraryPath.Length > 0 ? settings.LibraryPath : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic));
        if (o.Library != null && !o.Demo) settings.LibraryPath = o.Library;
        NameRules.Set(settings.CleanRules);
        var cache = new TagCache(Path.Combine(o.Home ?? Settings.DefaultDir, "tagcache.json"));
        var lib = Library.Scan(root, cache, settings.SkipFolders);
        var data = LibraryData.Load(root);
        if (engine == null)
        {
            if (o.Sim) engine = new SimEngine();
            else
            {
                try { engine = OperatingSystem.IsLinux() ? new ThreadedEngine(() => new VlcEngine()) : new VlcEngine(); }
                catch (Exception e) { Log.Error("sound engine", e); Packages.NoSound = true; engine = new SimEngine(); }
            }
        }
        var player = new Player(engine, lib, data);
        var s = new AppState(player, settings, root) { Scanner = r => Library.Scan(r, cache, settings.SkipFolders) };
        if (o.Demo) Demo.Apply(s);
        else player.LoadFrom(settings);
        // the first frame is drawn for the size the window will have
        if (!o.Demo) { s.W = settings.WinW; s.H = settings.WinH; }
        if (o.Mini || (settings.Mini && !o.Demo)) s.Mini = true;
        return s;
    }

    public static void Attach(AppState s, MainWindow win, Options o)
    {
        if (!o.Demo) win.Place.Restore();
        if (s.Mini) Avalonia.Threading.Dispatcher.UIThread.Post(() => { s.Mini = false; s.ToMini(); });
        if (s.S.ScanOnStart && !o.NoScan && !o.Demo) s.Rescan(quiet: true);
        if (s.S.Watch && !o.Demo) s.Watch(true);
        Extras.Attach(s, win);
        if (OneInstance.Current is { } one) one.Asked = () => Avalonia.Threading.Dispatcher.UIThread.Post(win.ComeBack);
        AccentService.Start(s); EqService.Start(s);
        if (!o.Demo) UpdateService.Start(s, win);
        if (App.Updated is { } r) UpdateService.Welcome(s, r);
    }

    public static void Shutdown(AppState s)
    {
        s.P.SaveTo(s.S);
        s.S.Save();
        s.P.Engine.Dispose();
    }
}
