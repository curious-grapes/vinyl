using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using Vinyl.Core;
using Vinyl.UI;

[assembly: Avalonia.Headless.AvaloniaTestApplication(typeof(Vinyl.Tests.TestApp))]

namespace Vinyl.Tests;

public static class TestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia().WithInterFont()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Builds the app on the generated test library with the demo's starting state.</summary>
public static class H
{
    public static string Repo
    {
        get
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, "Vinyl.sln"))) d = d.Parent;
            return d?.FullName ?? throw new InvalidOperationException("Vinyl.sln not found");
        }
    }

    public static string TestLib => Path.Combine(Repo, "testdata", "Music");

    /// <summary>A copy of the test library in a temp folder, so tests can change files.</summary>
    public static string CopyLib()
    {
        var dst = Path.Combine(Path.GetTempPath(), "vinyl-test-" + Guid.NewGuid().ToString("N")[..8]);
        foreach (var f in Directory.GetFiles(TestLib, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(TestLib, f);
            if (rel.StartsWith(".vinyl")) continue;
            var to = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to);
        }
        return dst;
    }

    public static AppState State(bool demo = true, string? lib = null)
    {
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        Covers.Sync = true; // covers and colours are there before the next line
        var s = Boot.Create(new Options { Library = lib ?? TestLib, Home = home, Sim = true, Demo = demo, NoScan = true }, new SimEngine { RealTime = false });
        return s;
    }

    public static MainWindow Window(AppState s, double w, double h)
    {
        s.W = w; s.H = h;
        var win = new MainWindow(s) { Width = w, Height = h };
        win.Show();
        Pump();
        return win;
    }

    public static void Pump()
    {
        for (int i = 0; i < 4; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    public static string Shot(Avalonia.Controls.Window win, string name)
    {
        Pump();
        var dir = Path.Combine(Repo, "shots", "app");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, name + ".png");
        var frame = win.CaptureRenderedFrame() ?? throw new InvalidOperationException("no frame");
        frame.Save(path);
        return path;
    }
}
