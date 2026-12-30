using Avalonia;
using Vinyl.Core;
using Vinyl.UI;

namespace Vinyl;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (Updater.Apply(args)) return;
        // said once, so not again after "Restart"
        if (args.Length > 1 && args[^2] == "--updated") { App.Updated = args[^1]; args = args[..^2]; }
        App.Args = args;
        Linux.FindLibraries();
        var home = Options.Parse(args).Home;
        if ((OneInstance.Current = OneInstance.Claim(home ?? Settings.DefaultDir)) == null) return; // the running one comes to the front
        Log.Start(home ?? Settings.DefaultDir);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception x) Log.Error("crash", x); };
        TaskScheduler.UnobservedTaskException += (_, e) => Log.Error("background", e.Exception);
        // has to be known before the first window
        App.Hardware = Settings.Load(home).Hardware;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        OneInstance.Current?.Dispose();
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var b = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        // room on the graphics card for all covers of Cover Flow; with the usual 28 MB they were sent there again for every frame
        b = b.With(new SkiaOptions { MaxGpuResourceSizeBytes = 160L * 1024 * 1024 });
        if (!App.Hardware && OperatingSystem.IsWindows()) b = b.With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.Software } });
        if (!App.Hardware && OperatingSystem.IsLinux()) b = b.With(new X11PlatformOptions { RenderingMode = new[] { X11RenderingMode.Software } });
        return b;
    }
}
