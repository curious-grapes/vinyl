using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>Media keys, headphone buttons and the Windows media flyout (also ModernFlyouts) with its line to move in the song, through the System Media Transport Controls.
/// Talks to the WinRT objects directly (function tables from windows.media.h), so no extra package is needed.</summary>
public sealed unsafe class MediaControls : IDisposable
{
    static readonly Guid InteropId = new("ddb0472d-c911-4a1f-86d9-dc3d71a95f5a"), ControlsId = new("99fa3ff4-1742-42a6-902e-087d41f965ec"),
        Music2Id = new("00368462-97d3-44b9-b00f-008afcefaf18"), StreamId = new("905a0fe1-bc53-11df-8c49-001e4fc686da"), StreamRefStaticsId = new("857309dc-3fbf-4e7d-986f-ef3b1a07a964"),
        HandlerId = new("0557e996-7b23-5bae-aa81-ea0d671143a4"), UnknownId = new("00000000-0000-0000-C000-000000000046"), AgileId = new("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"),
        Controls2Id = new("ea98d2f6-7f3c-4af2-a586-72889808efb1"), TimelineId = new("5125316a-c3a2-475b-8507-93534dc88f15"), MoveHandlerId = new("44e34f15-bdc0-50a7-ace4-39e91fb753f1");

    const int Playing = 3, Paused = 4, Stopped = 2, Music = 1;

    readonly AppState s;
    readonly void* smtc, display, music;
    void* music2, smtc2, line; // smtc2 and line: the song's length and position, and moving in it
    long token, moveToken;
    double sentPos = -1, sentLen = -1; long sentAt;
    Track? shown; bool shownPlaying, first = true;
    static MediaControls? current;

    /// <summary>True while Windows sends the media keys here.</summary>
    public static bool Active => current is { s.S.MediaKeys: true };

    MediaControls(AppState s, void* smtc, void* display, void* music) { this.s = s; this.smtc = smtc; this.display = display; this.music = music; }

    public static MediaControls? Attach(AppState s, Window win)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10)) return null;
        var h = win.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (h == IntPtr.Zero) return null;
        void* interop = null;
        try
        {
            interop = Factory("Windows.Media.SystemMediaTransportControls", InteropId);
            void* smtc; var id = ControlsId;
            Check(((delegate* unmanaged<void*, nint, Guid*, void**, int>)Fn(interop, 6))(interop, h, &id, &smtc));
            void* disp; Check(((delegate* unmanaged<void*, void**, int>)Fn(smtc, 8))(smtc, &disp));
            Put(disp, 7, Music);
            void* mus; Check(((delegate* unmanaged<void*, void**, int>)Fn(disp, 12))(disp, &mus));
            var m = new MediaControls(s, smtc, disp, mus);
            void* m2; id = Music2Id;
            if (((delegate* unmanaged<void*, Guid*, void**, int>)Fn(mus, 0))(mus, &id, &m2) >= 0) m.music2 = m2;
            foreach (var slot in new[] { 13, 15, 17, 25, 27 }) Flag(smtc, slot, true); // play, stop, pause, previous, next
            long tok; Check(((delegate* unmanaged<void*, void*, long*, int>)Fn(smtc, 32))(smtc, Handler(), &tok)); m.token = tok;
            m.OpenLine();
            current = m;
            s.P.Changed += m.Refresh; s.MediaKeysChanged += m.Refresh; s.PosChanged += m.Moved;
            m.Refresh();
            return m;
        }
        catch { return null; }
        finally { Release(interop); }
    }

    // ------------------------------------------------------------ what Windows shows

    void Refresh()
    {
        try
        {
            var on = s.S.MediaKeys && s.P.Cur != null;
            Flag(smtc, 11, on);
            if (!on) { shown = null; first = true; sentLen = -1; return; }
            var t = s.P.Cur!;
            if (first || shownPlaying != s.P.Playing) { shownPlaying = s.P.Playing; Put(smtc, 7, shownPlaying ? Playing : Paused); }
            if (!first && shown == t) { Line(); return; }
            first = false; shown = t;
            Text(music, 7, t.Title); Text(music, 11, t.Artist);
            if (music2 != null) Text(music2, 7, t.AlbumName);
            Thumb(null);
            Check(((delegate* unmanaged<void*, int>)Fn(display, 17))(display));
            Line();
            Task.Run(() => Covers.Bytes(t)).ContinueWith(b => Dispatcher.UIThread.Post(() =>
            {
                if (b.Result is not { Length: > 0 } bytes || shown != t || current != this) return;
                try { Thumb(bytes); Check(((delegate* unmanaged<void*, int>)Fn(display, 17))(display)); } catch { }
            }), TaskContinuationOptions.OnlyOnRanToCompletion);
        }
        catch { }
    }

    // ------------------------------------------------------------ the line of the song

    /// <summary>Without this part (an old Windows) the buttons still work.</summary>
    void OpenLine()
    {
        void* two = null, obj = null, props = null;
        try
        {
            var id = Controls2Id;
            Check(((delegate* unmanaged<void*, Guid*, void**, int>)Fn(smtc, 0))(smtc, &id, &two));
            const string cls = "Windows.Media.SystemMediaTransportControlsTimelineProperties";
            nint h; fixed (char* c = cls) Check(WindowsCreateString(c, (uint)cls.Length, &h));
            try { Check(RoActivateInstance(h, &obj)); } finally { WindowsDeleteString(h); }
            id = TimelineId;
            Check(((delegate* unmanaged<void*, Guid*, void**, int>)Fn(obj, 0))(obj, &id, &props));
            long tok; Check(((delegate* unmanaged<void*, void*, long*, int>)Fn(two, 13))(two, MoveHandler(), &tok));
            moveToken = tok; smtc2 = two; line = props; two = props = null;
        }
        catch { }
        finally { Release(props); Release(obj); Release(two); }
    }

    void Moved() { try { if (s.S.MediaKeys && s.P.Cur != null) Line(); } catch { } }

    /// <summary>Tells Windows the length and the position: at once after a jump or another song, else once a second.</summary>
    void Line()
    {
        if (smtc2 == null || s.P.Cur is not { } t) return;
        double len = Math.Max(0, t.Seconds), pos = Math.Clamp(s.P.Pos, 0, len);
        var since = (Environment.TickCount64 - sentAt) / 1000.0;
        if (len == sentLen && (pos == sentPos || (since < 1 && pos > sentPos && pos - sentPos < 1.5))) return;
        sentLen = len; sentPos = pos; sentAt = Environment.TickCount64;
        Span(7, 0); Span(9, len); Span(11, 0); Span(13, len); Span(15, pos); // start, end, first and last place to move to, position
        Check(((delegate* unmanaged<void*, void*, int>)Fn(smtc2, 12))(smtc2, line));
    }
    void Span(int slot, double seconds) => Check(((delegate* unmanaged<void*, long, int>)Fn(line, slot))(line, (long)(seconds * 1e7)));

    void Thumb(byte[]? bytes)
    {
        var put = (delegate* unmanaged<void*, void*, int>)Fn(display, 11);
        if (bytes == null) { put(display, null); return; }
        void* mem = null, stream = null, statics = null, re = null;
        try
        {
            fixed (byte* p = bytes) mem = SHCreateMemStream(p, (uint)bytes.Length);
            if (mem == null) return;
            var id = StreamId;
            Check(CreateRandomAccessStreamOverStream(mem, 0, &id, &stream));
            statics = Factory("Windows.Storage.Streams.RandomAccessStreamReference", StreamRefStaticsId);
            Check(((delegate* unmanaged<void*, void*, void**, int>)Fn(statics, 8))(statics, stream, &re));
            Check(put(display, re));
        }
        finally { Release(re); Release(statics); Release(stream); Release(mem); }
    }

    // ------------------------------------------------------------ buttons

    /// <summary>A button as Windows numbers them. Public so a test can press them.</summary>
    public static void Press(AppState s, int button)
    {
        switch (button)
        {
            case 0: s.P.Play(); break;
            case 1: s.P.Pause(); break;
            case 2: s.P.Pause(); s.P.Seek(0); break;
            case 6: s.P.Next(); break;
            case 7: s.P.Prev(); break;
        }
    }

    [UnmanagedCallersOnly]
    static int Invoke(void* self, void* sender, void* args)
    {
        try
        {
            int b; if (((delegate* unmanaged<void*, int*, int>)Fn(args, 6))(args, &b) < 0) return 0;
            var button = b;
            Dispatcher.UIThread.Post(() => { if (current is { } m && m.s.S.MediaKeys) Press(m.s, button); }); // comes in on a Windows thread
        }
        catch { }
        return 0;
    }

    /// <summary>The line was moved in a Windows flyout. Public so a test can move it.</summary>
    public static void MoveTo(AppState s, double seconds) { if (s.S.MediaKeys && s.P.Cur != null) s.P.Seek(seconds); }

    static long wanted; static int waiting; // a drag sends many places: only the newest counts

    [UnmanagedCallersOnly]
    static int InvokeMove(void* self, void* sender, void* args)
    {
        try
        {
            long at; if (((delegate* unmanaged<void*, long*, int>)Fn(args, 6))(args, &at) < 0) return 0;
            Interlocked.Exchange(ref wanted, at);
            if (Interlocked.Exchange(ref waiting, 1) == 0)
                Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref waiting, 0); if (current is { } m) MoveTo(m.s, Interlocked.Read(ref wanted) / 1e7); });
        }
        catch { }
        return 0;
    }

    [UnmanagedCallersOnly]
    static int Query(void* self, Guid* id, void** result)
    {
        if (*id == UnknownId || *id == AgileId || *id == HandlerId || *id == MoveHandlerId) { *result = self; return 0; }
        *result = null; return unchecked((int)0x80004002);
    }
    [UnmanagedCallersOnly] static uint Ref(void* self) => 1; // lives as long as the process

    static void* handler, moveHandler;
    static void* Handler() => handler != null ? handler : handler = NewHandler(&Invoke);
    static void* MoveHandler() => moveHandler != null ? moveHandler : moveHandler = NewHandler(&InvokeMove);
    static void* NewHandler(delegate* unmanaged<void*, void*, void*, int> invoke)
    {
        var mem = (void**)NativeMemory.Alloc((nuint)(5 * sizeof(void*)));
        mem[0] = mem + 1;
        mem[1] = (delegate* unmanaged<void*, Guid*, void**, int>)&Query;
        mem[2] = mem[3] = (delegate* unmanaged<void*, uint>)&Ref;
        mem[4] = invoke;
        return mem;
    }

    public void Dispose()
    {
        s.P.Changed -= Refresh; s.MediaKeysChanged -= Refresh; s.PosChanged -= Moved;
        if (current == this) current = null;
        try { ((delegate* unmanaged<void*, long, int>)Fn(smtc, 33))(smtc, token); Put(smtc, 7, Stopped); Flag(smtc, 11, false); } catch { }
        try { if (smtc2 != null) ((delegate* unmanaged<void*, long, int>)Fn(smtc2, 14))(smtc2, moveToken); } catch { }
        Release(line); Release(smtc2); Release(music2); Release(music); Release(display); Release(smtc);
        music2 = smtc2 = line = null;
    }

    // ------------------------------------------------------------ plumbing

    static void* Fn(void* obj, int slot) => (*(void***)obj)[slot];
    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    static void Release(void* p) { if (p != null) ((delegate* unmanaged<void*, uint>)Fn(p, 2))(p); }
    static void Put(void* o, int slot, int v) => Check(((delegate* unmanaged<void*, int, int>)Fn(o, slot))(o, v));
    static void Flag(void* o, int slot, bool v) => Check(((delegate* unmanaged<void*, byte, int>)Fn(o, slot))(o, (byte)(v ? 1 : 0)));

    static void Text(void* o, int slot, string v)
    {
        nint h; fixed (char* c = v) Check(WindowsCreateString(c, (uint)v.Length, &h));
        try { Check(((delegate* unmanaged<void*, nint, int>)Fn(o, slot))(o, h)); } finally { WindowsDeleteString(h); }
    }

    static void* Factory(string cls, Guid id)
    {
        nint h; fixed (char* c = cls) Check(WindowsCreateString(c, (uint)cls.Length, &h));
        try { void* f; Check(RoGetActivationFactory(h, &id, &f)); return f; } finally { WindowsDeleteString(h); }
    }

    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, Guid* id, void** factory);
    [DllImport("combase.dll")] static extern int RoActivateInstance(nint name, void** instance);
    [DllImport("combase.dll")] static extern int WindowsCreateString(char* s, uint length, nint* result);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint s);
    [DllImport("shlwapi.dll")] static extern void* SHCreateMemStream(byte* data, uint size);
    [DllImport("shcore.dll")] static extern int CreateRandomAccessStreamOverStream(void* stream, int options, Guid* id, void** result);
}
