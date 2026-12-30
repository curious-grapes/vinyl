using System.Collections.Concurrent;

namespace Vinyl.Core;

/// <summary>
/// Runs an engine on a thread of its own. LibVLC waits for the sound server on Linux, and when that hangs,
/// so does everyone who asks LibVLC anything. Here only this thread waits, never the window.
/// </summary>
public sealed class ThreadedEngine : IPlayerEngine
{
    readonly BlockingCollection<Action> jobs = new();
    readonly ManualResetEventSlim made = new();
    readonly object gate = new();
    readonly Thread thread;
    IPlayerEngine? inner;
    Exception? broken;
    long busySince; // 0 while the thread has nothing to do
    int wanted, reached; // which Open was asked for last, and which one the engine is at
    int moves; // Open, Seek and Stop so far: a position read before one of them is worth nothing
    double position; volatile bool playing;
    volatile string? current;
    volatile IReadOnlyList<AudioDevice> devices = Array.Empty<AudioDevice>();

    public event Action? Ended;
    public event Action<string>? Failed;

    /// <param name="wait">How long to wait for the engine to start. After that it goes on starting in the background.</param>
    public ThreadedEngine(Func<IPlayerEngine> make, int wait = 4000)
    {
        thread = new Thread(() => Work(make)) { IsBackground = true, Name = "Player" };
        thread.Start();
        if (made.Wait(wait) && broken != null) throw new InvalidOperationException(broken.Message, broken);
    }

    void Work(Func<IPlayerEngine> make)
    {
        IPlayerEngine e;
        Volatile.Write(ref busySince, Environment.TickCount64);
        try { e = make(); }
        catch (Exception x) { broken = x; made.Set(); return; }
        // a song that ended just before another one was opened must not skip that one
        e.Ended += () => { if (Volatile.Read(ref reached) == Volatile.Read(ref wanted)) Ended?.Invoke(); };
        e.Failed += m => { if (Volatile.Read(ref reached) == Volatile.Read(ref wanted)) Failed?.Invoke(m); };
        inner = e;
        made.Set();
        while (!jobs.IsCompleted)
        {
            Volatile.Write(ref busySince, 0);
            var got = jobs.TryTake(out var job, 60);
            Volatile.Write(ref busySince, Environment.TickCount64);
            try { if (got) job!(); if (jobs.Count == 0 && !jobs.IsAddingCompleted) Look(e); }
            catch (Exception) { } // the next job may work again
        }
        try { e.Dispose(); } catch (Exception) { }
    }

    void Look(IPlayerEngine e)
    {
        int at; lock (gate) at = moves;
        var p = e.Position; playing = e.IsPlaying;
        lock (gate) if (at == moves) position = p;
    }

    void Do(Action<IPlayerEngine> what) { if (!jobs.IsAddingCompleted) jobs.Add(() => what(inner!)); }
    void Move(double to, Action<IPlayerEngine> what) { lock (gate) { moves++; position = to; } Do(what); }

    /// <summary>Waits a moment for an answer, but not when the thread is stuck already.</summary>
    void Ask(Action<IPlayerEngine> what)
    {
        var since = Volatile.Read(ref busySince);
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Do(e => { try { what(e); } finally { done.TrySetResult(); } });
        if (since == 0 || Environment.TickCount64 - since < 500) done.Task.Wait(700);
    }

    public string Name => inner?.Name ?? "starting";
    public void Open(string path, double lengthHint, bool play)
    {
        var n = Interlocked.Increment(ref wanted);
        Move(0, e => { if (n != Volatile.Read(ref wanted)) return; /* the next one is waiting already */ e.Open(path, lengthHint, play); Volatile.Write(ref reached, n); });
    }
    public void Play() => Do(e => e.Play());
    public void Pause() => Do(e => e.Pause());
    public void Stop() => Move(0, e => e.Stop());
    public bool IsPlaying => playing;
    public double Position { get { lock (gate) return position; } }
    public void Seek(double seconds) => Move(seconds, e => e.Seek(seconds));
    public void SetVolume(int percent, bool muted) => Do(e => e.SetVolume(percent, muted));
    public void SetEqualizer(bool on, double preamp, double[] bands) { var copy = bands.ToArray(); Do(e => e.SetEqualizer(on, preamp, copy)); }
    public IReadOnlyList<AudioDevice> Devices() { Ask(e => devices = e.Devices()); return devices; }
    public string? CurrentDevice { get { Ask(e => current = e.CurrentDevice); return current; } }
    public void SetDevice(string id) => Do(e => e.SetDevice(id));

    /// <summary>Gives the engine a moment to end. When it is stuck, the program ends without it.</summary>
    public void Dispose()
    {
        if (jobs.IsAddingCompleted) return;
        jobs.CompleteAdding();
        thread.Join(2000);
    }
}
