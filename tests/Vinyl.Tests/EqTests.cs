using Avalonia.Headless.XUnit;
using Vinyl.Core;
using Vinyl.UI;
using Xunit;

namespace Vinyl.Tests;

public class EqTests
{
    /// <summary>A silent engine with two devices that records the last EQ it was given.</summary>
    sealed class RecEngine : IPlayerEngine
    {
        readonly SimEngine sim = new() { RealTime = false };
        public (bool On, double Pre, double[] Bands)? Last;
        public string Cur = "a";
        public event Action? Ended { add => sim.Ended += value; remove => sim.Ended -= value; }
        public event Action<string>? Failed { add { } remove { } }
        public string Name => "rec";
        public void Open(string path, double lengthHint, bool play) => sim.Open(path, lengthHint, play);
        public void Play() => sim.Play();
        public void Pause() => sim.Pause();
        public void Stop() => sim.Stop();
        public bool IsPlaying => sim.IsPlaying;
        public double Position => sim.Position;
        public void Seek(double seconds) => sim.Seek(seconds);
        public void SetVolume(int percent, bool muted) { }
        public void SetEqualizer(bool on, double preamp, double[] bands) => Last = (on, preamp, bands.ToArray());
        public IReadOnlyList<AudioDevice> Devices() => new[] { new AudioDevice("a", "Speakers"), new AudioDevice("b", "Headphones") };
        public string? CurrentDevice => Cur;
        public void SetDevice(string id) => Cur = id;
        public void Dispose() { }
    }

    [AvaloniaFact]
    public void EqFollowsTheDeviceAndAvoidsClipping()
    {
        var lib = H.CopyLib();
        var eng = new RecEngine();
        var home = Path.Combine(Path.GetTempPath(), "vinyl-home-" + Guid.NewGuid().ToString("N")[..8]);
        var s = Boot.Create(new Options { Library = lib, Home = home, Sim = true, NoScan = true }, eng);
        EqService.Start(s);
        Assert.Equal("Speakers", EqService.CurrentName(s));

        EqService.SetPreset(s, "Speakers", "Bass boost");
        Assert.True(eng.Last!.Value.On);
        Assert.Equal(-6, eng.Last!.Value.Pre); // max boost +6 lowers the preamp
        Assert.Equal(6, eng.Last!.Value.Bands[0]);

        // a new device starts flat and gets its own EQ
        EqService.Pick(s, EqService.Devices(s).First(d => d.Name == "Headphones"));
        Assert.False(eng.Last!.Value.On);
        Assert.All(eng.Last!.Value.Bands, b => Assert.Equal(0, b));
        Assert.Equal("Output: Headphones", s.Toast?.Title);

        // back to the speakers: their EQ comes back, and it was saved with the library
        EqService.Pick(s, EqService.Devices(s).First(d => d.Name == "Speakers"));
        Assert.Equal(6, eng.Last!.Value.Bands[0]);
        var saved = LibraryData.Load(lib);
        Assert.Equal("Bass boost", saved.Eq["Speakers"].Preset);
    }
}
