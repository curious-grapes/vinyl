using System.Diagnostics;
using LibVLCSharp.Shared;

namespace Vinyl.Core;

public sealed record AudioDevice(string Id, string Name);

/// <summary>What actually makes sound. Events may arrive on any thread.</summary>
public interface IPlayerEngine : IDisposable
{
    event Action? Ended;
    event Action<string>? Failed;
    string Name { get; }
    void Open(string path, double lengthHint, bool play);
    void Play();
    void Pause();
    void Stop();
    bool IsPlaying { get; }
    double Position { get; }
    void Seek(double seconds);
    void SetVolume(int percent, bool muted);
    /// <summary>bands: 10 gains in dB, -12..12. Pass on=false to bypass.</summary>
    void SetEqualizer(bool on, double preamp, double[] bands);
    IReadOnlyList<AudioDevice> Devices();
    string? CurrentDevice { get; }
    void SetDevice(string id);
}

/// <summary>A silent engine with a clock: used by tests and when LibVLC can't start.</summary>
public sealed class SimEngine : IPlayerEngine
{
    readonly Stopwatch sw = new();
    double basePos, length;
    bool playing, endedFired;
    public event Action? Ended;
    public event Action<string>? Failed { add { } remove { } }
    public string Name => "simulated";
    /// <summary>When false the clock only moves through Advance(), so screenshots are stable.</summary>
    public bool RealTime { get; set; } = true;
    public void Open(string path, double lengthHint, bool play) { basePos = 0; length = lengthHint > 0 ? lengthHint : 180; endedFired = false; sw.Reset(); playing = false; if (play) Play(); }
    public void Play() { if (playing) return; playing = true; if (RealTime) sw.Start(); }
    public void Pause() { if (!playing) return; basePos = Position; sw.Reset(); playing = false; }
    public void Stop() { Pause(); basePos = 0; }
    public bool IsPlaying => playing;
    public double Position
    {
        get
        {
            var p = basePos + sw.Elapsed.TotalSeconds;
            if (p >= length && playing && !endedFired) { endedFired = true; Ended?.Invoke(); }
            return Math.Min(p, length);
        }
    }
    public void Seek(double s) { basePos = Math.Clamp(s, 0, length); endedFired = false; if (playing && RealTime) sw.Restart(); else sw.Reset(); }
    public void Advance(double s) { basePos += s; _ = Position; }
    public void SetVolume(int percent, bool muted) { }
    public void SetEqualizer(bool on, double preamp, double[] bands) { }
    readonly List<AudioDevice> devs = new() { new("default", "Speakers") };
    public IReadOnlyList<AudioDevice> Devices() => devs;
    public string? CurrentDevice => "default";
    public void SetDevice(string id) { }
    public void Dispose() { }
}

public sealed class VlcEngine : IPlayerEngine
{
    readonly LibVLC vlc;
    readonly MediaPlayer mp;
    Media? media;
    string? file;
    double startAt; // where to begin once Play comes: LibVLC can't seek in a song that hasn't started
    bool Waiting => mp.State is VLCState.NothingSpecial or VLCState.Stopped or VLCState.Ended;
    Equalizer? eq;
    string? device;
    public event Action? Ended;
    public event Action<string>? Failed;
    public string Name => "LibVLC " + vlc.Version;

    public VlcEngine()
    {
        LibVLCSharp.Shared.Core.Initialize();
        var opts = new List<string> { "--no-video", "--quiet", "--no-osd" };
        if (Environment.GetEnvironmentVariable("VINYL_AOUT") is { Length: > 0 } a) opts.Add("--aout=" + a); // "adummy" plays silently: for tests on a computer without a sound card
        vlc = new LibVLC(opts.ToArray());
        mp = new MediaPlayer(vlc);
        mp.EndReached += (_, _) => Ended?.Invoke();
        mp.EncounteredError += (_, _) => Failed?.Invoke("LibVLC could not play the file");
    }

    public void Open(string path, double lengthHint, bool play)
    {
        var old = media;
        file = path; startAt = 0;
        media = new Media(vlc, new Uri(path));
        mp.Media = media;
        old?.Dispose();
        if (device != null) mp.SetOutputDevice(device);
        if (play) mp.Play();
    }

    public void Play()
    {
        if (Waiting && startAt > 0 && file != null)
        {
            var old = media;
            media = new Media(vlc, new Uri(file));
            media.AddOption(":start-time=" + startAt.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            mp.Media = media;
            old?.Dispose();
            if (device != null) mp.SetOutputDevice(device);
            mp.Play();
            return;
        }
        if (mp.State == VLCState.Ended || mp.State == VLCState.Stopped) { if (media != null) { mp.Media = media; mp.Play(); } }
        else mp.SetPause(false);
        if (mp.State is VLCState.NothingSpecial or VLCState.Opening) mp.Play();
    }

    public void Pause() => mp.SetPause(true);
    public void Stop() { startAt = 0; mp.Stop(); }
    public bool IsPlaying => mp.IsPlaying;
    public double Position => mp.Time > 0 ? mp.Time / 1000.0 : startAt;
    public void Seek(double seconds) { if (Waiting) { startAt = seconds; return; } startAt = 0; if (mp.IsSeekable) mp.Time = (long)(seconds * 1000); }
    public void SetVolume(int percent, bool muted) { mp.Volume = Math.Clamp(percent, 0, 100); mp.Mute = muted; }

    public void SetEqualizer(bool on, double preamp, double[] bands)
    {
        if (!on) { mp.UnsetEqualizer(); return; }
        eq ??= new Equalizer();
        eq.SetPreamp((float)preamp);
        for (uint i = 0; i < Math.Min(eq.BandCount, (uint)bands.Length); i++) eq.SetAmp((float)bands[i], i);
        mp.SetEqualizer(eq);
    }

    public IReadOnlyList<AudioDevice> Devices()
    {
        try { return mp.AudioOutputDeviceEnum.Select(d => new AudioDevice(d.DeviceIdentifier ?? "", string.IsNullOrEmpty(d.Description) ? "Default device" : d.Description)).ToList(); }
        catch { return Array.Empty<AudioDevice>(); }
    }

    public string? CurrentDevice { get { try { return device ?? mp.OutputDevice; } catch { return device; } } }
    public void SetDevice(string id) { device = id; try { mp.SetOutputDevice(id); } catch { } }

    public void Dispose()
    {
        try { mp.Stop(); } catch { }
        mp.Dispose(); media?.Dispose(); eq?.Dispose(); vlc.Dispose();
    }
}
