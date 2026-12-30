using Vinyl.Core;
using Xunit;

namespace Vinyl.Tests;

public class VlcTests
{
    /// <summary>LibVLC starts, decodes a generated FLAC and its clock moves.</summary>
    [Fact]
    public void PlaysAFlac()
    {
        var file = Directory.GetFiles(Path.Combine(H.TestLib, "Radiohead"), "*.flac", SearchOption.AllDirectories).First();
        using var e = new VlcEngine();
        e.SetVolume(0, true);
        var ended = false;
        e.Ended += () => ended = true;
        e.Open(file, 0, true);
        var t0 = DateTime.UtcNow;
        while (e.Position < 0.5 && DateTime.UtcNow - t0 < TimeSpan.FromSeconds(8)) Thread.Sleep(100);
        Assert.True(e.Position >= 0.5, "position should advance, was " + e.Position);
        e.Seek(10);
        Thread.Sleep(600);
        Assert.InRange(e.Position, 9.5, 13);
        Assert.False(ended);
        if (Environment.GetEnvironmentVariable("VINYL_AOUT") is null or "") Assert.NotEmpty(e.Devices()); // the silent output has none
    }

    /// <summary>A song that was switched to or restored while paused is silent, and starts where the line was put.</summary>
    [Fact]
    public void StartsWhereItWasPutWhilePaused()
    {
        var files = Directory.GetFiles(Path.Combine(H.TestLib, "Radiohead"), "*.flac", SearchOption.AllDirectories);
        using var e = new VlcEngine();
        e.SetVolume(0, true);
        void Until(double at) { var t0 = DateTime.UtcNow; while (e.Position < at && DateTime.UtcNow - t0 < TimeSpan.FromSeconds(8)) Thread.Sleep(50); }
        e.Open(files[0], 0, true); Until(0.5); e.Pause(); Thread.Sleep(200);
        e.Open(files[1], 0, false); Thread.Sleep(500);
        Assert.False(e.IsPlaying); Assert.Equal(0, e.Position);
        e.Seek(10); Assert.Equal(10, e.Position); Assert.False(e.IsPlaying);
        e.Play(); Until(10.4);
        Assert.InRange(e.Position, 10.3, 13);
        e.Seek(2); Thread.Sleep(600); Assert.InRange(e.Position, 1.5, 5);
    }
}
