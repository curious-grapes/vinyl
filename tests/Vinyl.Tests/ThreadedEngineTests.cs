using System.Diagnostics;
using Vinyl.Core;
using Xunit;

namespace Vinyl.Tests;

public class ThreadedEngineTests
{
    /// <summary>Can be made to hang like LibVLC does when the sound server stops answering.</summary>
    sealed class Hanging : IPlayerEngine
    {
        public readonly ManualResetEventSlim Free = new(true);
        public readonly List<string> Calls = new();
        public double At; public bool Gone;
        void Call(string s) { Free.Wait(); lock (Calls) Calls.Add(s); }
        public string Said { get { lock (Calls) return string.Join(" ", Calls); } }
        public void End() => Ended?.Invoke();
        public event Action? Ended;
        public event Action<string>? Failed { add { } remove { } }
        public string Name => "hanging";
        public void Open(string path, double hint, bool play) { Call("open:" + path); At = 0; }
        public void Play() => Call("play");
        public void Pause() => Call("pause");
        public void Stop() => Call("stop");
        public bool IsPlaying { get { Free.Wait(); return true; } }
        public double Position { get { Free.Wait(); return At; } }
        public void Seek(double s) { Call("seek"); At = s; }
        public void SetVolume(int p, bool m) => Call("volume:" + p);
        public void SetEqualizer(bool on, double preamp, double[] bands) => Call("eq");
        public IReadOnlyList<AudioDevice> Devices() { Free.Wait(); return new[] { new AudioDevice("a", "Speakers") }; }
        public string? CurrentDevice { get { Free.Wait(); return "a"; } }
        public void SetDevice(string id) => Call("device");
        public void Dispose() { Free.Wait(); Gone = true; }
    }

    static void Until(Func<bool> ok, string what)
    {
        var w = Stopwatch.StartNew();
        while (!ok()) { Assert.True(w.ElapsedMilliseconds < 5000, "never happened: " + what); Thread.Sleep(5); }
    }

    [Fact]
    public void PassesEverythingOnInOrder()
    {
        var h = new Hanging(); var e = new ThreadedEngine(() => h);
        Assert.Equal("hanging", e.Name);
        e.Open("one", 9, true); e.SetVolume(30, false); e.Seek(4); e.Pause(); e.Play();
        Until(() => h.Said == "open:one volume:30 seek pause play", "all calls, in order");
        Assert.Equal("Speakers", Assert.Single(e.Devices()).Name); Assert.Equal("a", e.CurrentDevice);
        h.At = 5; Until(() => e.Position == 5 && e.IsPlaying, "the position follows");
        e.Dispose(); Assert.True(h.Gone);
    }

    [Fact]
    public void PositionIsNeverTheOneOfTheSongBefore()
    {
        var h = new Hanging(); using var e = new ThreadedEngine(() => h);
        for (var i = 0; i < 200; i++)
        {
            h.At = 100; Until(() => e.Position == 100, "the position follows");
            e.Open("song" + i, 9, true); Assert.NotEqual(100, e.Position);
            Until(() => h.Said.EndsWith("song" + i), "the song is open");
        }
    }

    [Fact]
    public void AHangingSoundServerNeverHoldsUpTheWindow()
    {
        var h = new Hanging(); var e = new ThreadedEngine(() => h);
        e.Devices(); e.CurrentDevice?.ToString();
        h.Free.Reset(); Thread.Sleep(700); // stuck now
        var w = Stopwatch.StartNew();
        e.Open("one", 9, true); e.Open("two", 9, true); e.Seek(3); e.SetVolume(5, false); e.Play(); e.Pause();
        Assert.Equal(3, e.Position); _ = e.IsPlaying;
        Assert.Single(e.Devices()); Assert.Equal("a", e.CurrentDevice); // the last answer
        Assert.True(w.ElapsedMilliseconds < 300, "waited " + w.ElapsedMilliseconds + " ms");
        e.Dispose();
        Assert.True(w.ElapsedMilliseconds < 3000, "closing waited " + w.ElapsedMilliseconds + " ms");
        h.Free.Set(); Until(() => h.Gone, "it still ends when the server is back");
        Assert.DoesNotContain("open:one", h.Said); // only the last song asked for
    }

    [Fact]
    public void StartsLaterWhenTheServerHangsAtStart()
    {
        var h = new Hanging(); var go = new ManualResetEventSlim();
        using var e = new ThreadedEngine(() => { go.Wait(); return h; }, 100);
        Assert.Equal("starting", e.Name); e.Open("one", 9, true); e.Play();
        go.Set(); Until(() => h.Said == "open:one play", "what was asked meanwhile");
    }

    [Fact]
    public void AMissingEngineIsReported() => Assert.Throws<InvalidOperationException>(() => new ThreadedEngine(() => throw new DllNotFoundException("libvlc")));

    [Fact]
    public void TheEndOfASongDoesNotSkipTheNextOne()
    {
        var h = new Hanging(); using var e = new ThreadedEngine(() => h); var ended = 0; e.Ended += () => ended++;
        e.Open("one", 9, true); Until(() => h.Said == "open:one", "open"); Thread.Sleep(50);
        h.End(); Assert.Equal(1, ended);
        h.Free.Reset(); e.Open("two", 9, true); h.End(); Assert.Equal(1, ended);
        h.Free.Set();
    }
}
