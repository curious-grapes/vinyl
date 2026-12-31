using System.Collections.Concurrent;
using Vinyl.Core;
using Xunit;

namespace Vinyl.Tests;

/// <summary>Vinyl ships only the parts of LibVLC it needs (LibVlc.props). These play a real sample of every file type with exactly those.</summary>
public class FormatTests
{
    static string[] Samples => Directory.GetFiles(Path.Combine(H.Repo, "testdata", "Formats"));

    [Fact]
    public void EveryFileTypeHasASample()
    {
        var have = Samples.Select(f => Path.GetExtension(f).ToLowerInvariant()).Append(".flac").ToHashSet(); // FLAC: the test library
        Assert.Empty(Library.AudioExt.Where(e => !have.Contains(e)));
    }

    /// <summary>Each sample starts, can be moved in, and reaches its end; with the equalizer on.</summary>
    [Fact]
    public void EveryFileTypePlays()
    {
        var bad = new ConcurrentBag<string>();
        Parallel.ForEach(Samples, new ParallelOptions { MaxDegreeOfParallelism = 5 }, f =>
        {
            using var e = new VlcEngine();
            bool ended = false; string? failed = null;
            e.Ended += () => ended = true; e.Failed += m => failed = m;
            bool Until(Func<bool> ok) { var t0 = DateTime.UtcNow; while (!ok() && DateTime.UtcNow - t0 < TimeSpan.FromSeconds(10)) Thread.Sleep(30); return ok(); }
            e.SetVolume(0, true);
            e.SetEqualizer(true, 0, new double[] { 6, 3, 0, 0, 0, 0, 0, 0, 3, 6 });
            e.Open(f, 6, true);
            var name = Path.GetFileName(f);
            if (!Until(() => e.Position >= 0.5)) { bad.Add($"{name}: did not start ({failed})"); return; }
            e.Seek(4); Thread.Sleep(400);
            if (e.Position is < 3.5 or > 6.5) bad.Add($"{name}: moved to {e.Position}, not 4");
            if (!Until(() => ended)) bad.Add($"{name}: no end, at {e.Position}");
            if (failed != null) bad.Add($"{name}: {failed}");
        });
        Assert.Empty(bad);
    }

    /// <summary>The build has no video, disc or streaming plugins and nothing for other systems.</summary>
    [Fact]
    public void OnlyTheNeededPartsAreThere()
    {
        var vlc = Path.Combine(AppContext.BaseDirectory, "libvlc");
        Assert.Equal(new[] { "win-" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant() }, Directory.GetDirectories(vlc).Select(Path.GetFileName));
        Assert.InRange(Directory.GetFiles(vlc, "*_plugin.dll", SearchOption.AllDirectories).Length, 40, 70);
    }
}
