using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Vinyl.Core;

/// <summary>One Vinyl per settings folder: starting it again brings the running one to the front instead.</summary>
public sealed class OneInstance : IDisposable
{
    readonly Mutex mutex; readonly EventWaitHandle show; RegisteredWaitHandle? wait; bool mine;
    /// <summary>Someone started Vinyl again. Runs on another thread.</summary>
    public Action? Asked;
    /// <summary>The one of this program.</summary>
    public static OneInstance? Current;

    OneInstance(string name)
    {
        mutex = new Mutex(false, @"Local\" + name);
        show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name + "-show");
    }

    /// <summary>Null when Vinyl already runs with these settings; that one was asked to show itself.</summary>
    public static OneInstance? Claim(string home)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(home).TrimEnd('\\', '/').ToUpperInvariant())))[..16];
        var one = new OneInstance("Vinyl-" + id);
        try { one.mine = one.mutex.WaitOne(0); } catch (AbandonedMutexException) { one.mine = true; } // the last one crashed
        if (!one.mine)
        {
            if (OperatingSystem.IsWindows()) AllowSetForegroundWindow(-1); // only the program the user just started may hand over the front
            one.show.Set(); one.Dispose(); return null;
        }
        one.wait = ThreadPool.RegisterWaitForSingleObject(one.show, (_, _) => one.Asked?.Invoke(), null, -1, false);
        return one;
    }

    /// <summary>On the thread that claimed it.</summary>
    public void Dispose()
    {
        wait?.Unregister(null); wait = null;
        if (mine) { mine = false; try { mutex.ReleaseMutex(); } catch (ApplicationException) { } }
        mutex.Dispose(); show.Dispose();
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
}
