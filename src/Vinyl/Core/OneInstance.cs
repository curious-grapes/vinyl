using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Vinyl.Core;

/// <summary>One Vinyl per settings folder: starting it again brings the running one to the front instead.</summary>
public abstract class OneInstance : IDisposable
{
    /// <summary>Someone started Vinyl again. Runs on another thread.</summary>
    public Action? Asked;
    /// <summary>The one of this program.</summary>
    public static OneInstance? Current;

    /// <summary>Null when Vinyl already runs with these settings; that one was asked to show itself.</summary>
    public static OneInstance? Claim(string home)
    {
        var name = "Vinyl-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant())))[..16];
        return OperatingSystem.IsWindows() ? Named.Try(name) : Locked.Try(home, name);
    }

    /// <summary>On the thread that claimed it.</summary>
    public abstract void Dispose();

    // ------------------------------------------------------------ Windows: a mutex and an event with a name

    sealed class Named : OneInstance
    {
        readonly Mutex mutex; readonly EventWaitHandle show; RegisteredWaitHandle? wait; bool mine;

        Named(string name)
        {
            mutex = new Mutex(false, @"Local\" + name);
            show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name + "-show");
        }

        public static OneInstance? Try(string name)
        {
            var one = new Named(name);
            try { one.mine = one.mutex.WaitOne(0); } catch (AbandonedMutexException) { one.mine = true; } // the last one crashed
            if (!one.mine)
            {
                AllowSetForegroundWindow(-1); // only the program the user just started may hand over the front
                one.show.Set(); one.Dispose(); return null;
            }
            one.wait = ThreadPool.RegisterWaitForSingleObject(one.show, (_, _) => one.Asked?.Invoke(), null, -1, false);
            return one;
        }

        public override void Dispose()
        {
            wait?.Unregister(null); wait = null;
            if (mine) { mine = false; try { mutex.ReleaseMutex(); } catch (ApplicationException) { } }
            mutex.Dispose(); show.Dispose();
        }

        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    }

    // ------------------------------------------------------------ Linux has no events with a name: a locked file, and a pipe to ask through

    sealed class Locked : OneInstance
    {
        readonly FileStream? file; readonly CancellationTokenSource stop = new();
        Locked(FileStream? file) => this.file = file;

        public static OneInstance? Try(string home, string pipe)
        {
            FileStream? file = null;
            try { Directory.CreateDirectory(home); file = new FileStream(Path.Combine(home, "running"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                try { using var ask = new NamedPipeClientStream(".", pipe, PipeDirection.Out); ask.Connect(2000); return null; }
                catch (Exception x) when (x is TimeoutException or IOException or UnauthorizedAccessException) { } // nobody there: the folder can't be written to
            }
            var one = new Locked(file);
            if (file != null) _ = one.Listen(pipe);
            return one;
        }

        async Task Listen(string pipe)
        {
            while (!stop.IsCancellationRequested)
                try
                {
                    using var server = new NamedPipeServerStream(pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(stop.Token);
                    Asked?.Invoke();
                }
                catch (OperationCanceledException) { }
                catch (IOException e) { Log.Note("single instance: " + e.Message); await Task.Delay(1000); }
        }

        public override void Dispose() { stop.Cancel(); file?.Dispose(); }
    }
}
