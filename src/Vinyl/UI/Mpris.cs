using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Threading;
using Tmds.DBus.Protocol;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>What <see cref="MediaControls"/> is for Windows: media keys, headphone buttons and the player in the panel or on the lock screen, on Linux.
/// The desktop finds Vinyl on the session bus under a name set by MPRIS (specifications.freedesktop.org/mpris-spec) and calls it there.</summary>
public sealed class Mpris : IMethodHandler, IDisposable
{
    const string Root = "org.mpris.MediaPlayer2", Buttons = Root + ".Player", Props = "org.freedesktop.DBus.Properties", Bus = "org.freedesktop.DBus";
    const string NoTrack = "/org/mpris/MediaPlayer2/TrackList/NoTrack";

    readonly AppState s; readonly Action raise, quit;
    readonly Dictionary<string, string> sent = new(); // what the desktop knows, to tell it only what is new
    Connection? bus; string? name; bool busy, closed;
    int number; string? key, art, artFile; // of the current song
    double lastPos; long lastAt; bool wasPlaying;

    /// <summary>Tells the desktop about new values, or a jump in the song ("Seeked"). A test listens here.</summary>
    public Action<Dictionary<string, VariantValue>>? NewValues; public Action<long>? Seeked;

    public Mpris(AppState s, Action raise, Action quit)
    {
        this.s = s; this.raise = raise; this.quit = quit;
        s.P.Changed += Refresh; s.P.VolumeChanged += Refresh; s.PosChanged += Moved; s.MediaKeysChanged += Switch;
        Refresh();
    }

    /// <summary>Null where there is no session bus.</summary>
    public static Mpris? Attach(AppState s, Action raise, Action quit)
    {
        if (!OperatingSystem.IsLinux() || Address.Session is not { Length: > 0 }) return null;
        var m = new Mpris(s, raise, quit);
        m.NewValues = m.SendValues; m.Seeked = m.SendSeeked;
        m.Switch();
        return m;
    }

    // ------------------------------------------------------------ on the bus or not

    /// <summary>The setting "Media keys" was changed.</summary>
    async void Switch()
    {
        if (busy || NewValues == null) return;
        busy = true;
        try
        {
            while (!closed && s.S.MediaKeys != (name != null)) // it may be changed again meanwhile
                if (s.S.MediaKeys) await Join(); else await Leave();
        }
        catch (Exception e) { Log.Note("media keys: " + e.Message); }
        finally { busy = false; }
    }

    async Task Join()
    {
        if (bus == null)
        {
            var c = new Connection(Address.Session!);
            try { await c.ConnectAsync(); } catch { c.Dispose(); throw; }
            if (closed) { c.Dispose(); return; }
            c.AddMethodHandler(this); bus = c;
        }
        var mine = Root + ".vinyl";
        if (await Name("RequestName", mine) != 1) // another Vinyl with its own settings has it
            if (await Name("RequestName", mine += ".instance" + Environment.ProcessId) != 1) throw new InvalidOperationException("the name is taken");
        name = mine;
    }
    async Task Leave() { var n = name!; await Name("ReleaseName", n); name = null; }

    Task<uint> Name(string member, string value)
    {
        using var w = bus!.GetMessageWriter();
        var ask = member == "RequestName";
        w.WriteMethodCallHeader(Bus, "/org/freedesktop/DBus", Bus, member, ask ? "su" : "s", MessageFlags.None);
        w.WriteString(value); if (ask) w.WriteUInt32(4); // 4: don't wait for it when another program has it
        return bus.CallMethodAsync(w.CreateMessage(), (Message m, object? _) => m.GetBodyReader().ReadUInt32(), null);
    }

    public void Dispose()
    {
        closed = true;
        s.P.Changed -= Refresh; s.P.VolumeChanged -= Refresh; s.PosChanged -= Moved; s.MediaKeysChanged -= Switch;
        // The connection ends with the program. Closing it here would tell everyone on the bus that the name is gone, also Avalonia,
        // which crashes when it hears that while the window thread is ending.
        try { if (artFile != null) File.Delete(artFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ------------------------------------------------------------ what the desktop shows

    string TrackId => s.P.Cur == null ? NoTrack : "/one/curious_grapes/vinyl/track/" + number;
    static long Micro(double seconds) => (long)(seconds * 1e6);

    /// <summary>All values of one of the two parts. Null for another part.</summary>
    public Dictionary<string, VariantValue>? Values(string part)
    {
        var p = s.P; var on = p.Cur != null;
        return part switch
        {
            Root => new()
            {
                ["CanQuit"] = true, ["CanRaise"] = true, ["HasTrackList"] = false, ["Identity"] = "Vinyl", ["DesktopEntry"] = "vinyl",
                ["SupportedUriSchemes"] = VariantValue.Array(Array.Empty<string>()), ["SupportedMimeTypes"] = VariantValue.Array(Array.Empty<string>()),
            },
            Buttons => new()
            {
                ["PlaybackStatus"] = !on ? "Stopped" : p.Playing ? "Playing" : "Paused",
                ["LoopStatus"] = p.Repeat switch { "one" => "Track", "all" => "Playlist", _ => "None" },
                ["Rate"] = 1.0, ["MinimumRate"] = 1.0, ["MaximumRate"] = 1.0,
                ["Shuffle"] = p.Shuffle, ["Volume"] = p.Muted ? 0.0 : p.Volume / 100.0,
                ["Metadata"] = Song(), ["Position"] = Micro(p.Pos),
                ["CanGoNext"] = on, ["CanGoPrevious"] = on, ["CanPlay"] = on || p.Lib.Tracks.Count > 0, ["CanPause"] = on, ["CanSeek"] = on, ["CanControl"] = true,
            },
            _ => null,
        };
    }

    VariantValue Song()
    {
        var d = new Dict<string, VariantValue> { ["mpris:trackid"] = new ObjectPath(TrackId) };
        if (s.P.Cur is { } t)
        {
            d["mpris:length"] = Micro(t.Seconds);
            d["xesam:title"] = t.Title; d["xesam:artist"] = VariantValue.Array(new[] { t.Artist });
            d["xesam:url"] = new Uri(t.Path).AbsoluteUri;
            if (t.AlbumName.Length > 0) d["xesam:album"] = t.AlbumName;
            if (t.TrackNo > 0) d["xesam:trackNumber"] = t.TrackNo;
            if (art != null) d["mpris:artUrl"] = art;
        }
        return d;
    }

    void Refresh()
    {
        if (closed) return;
        if (s.P.Cur?.Key != key)
        {
            key = s.P.Cur?.Key; number++; art = null;
            if (s.P.Cur is { } t) Cover(t, number);
            lastPos = s.P.Pos; lastAt = Stopwatch.GetTimestamp(); wasPlaying = s.P.Playing;
        }
        var now = Values(Buttons)!; now.Remove("Position"); // that one is asked for, see Moved
        var changed = new Dictionary<string, VariantValue>();
        foreach (var (k, v) in now)
        {
            var text = k != "Metadata" ? v.ToString() : s.P.Cur is { } c ? string.Join('\n', number, art, c.Title, c.Artist, c.AlbumName, c.TrackNo, c.Seconds, c.Path) : "";
            if (sent.TryGetValue(k, out var old) && old == text) continue;
            sent[k] = text; changed[k] = v;
        }
        if (changed.Count > 0) NewValues?.Invoke(changed);
        Moved();
    }

    /// <summary>The desktop counts the seconds by itself. It only has to know when the song is elsewhere than it thinks.</summary>
    void Moved()
    {
        if (closed || s.P.Cur == null) return;
        var now = Stopwatch.GetTimestamp(); var thinks = lastPos + (wasPlaying ? (now - lastAt) / (double)Stopwatch.Frequency : 0);
        lastPos = s.P.Pos; lastAt = now; wasPlaying = s.P.Playing;
        if (Math.Abs(lastPos - thinks) > 0.8) Seeked?.Invoke(Micro(lastPos));
    }

    /// <summary>The desktop reads the cover from a file. One from a tag is in none, so the current cover is written next to the settings.</summary>
    void Cover(Track t, int of) => Task.Run(() =>
    {
        try
        {
            if (Covers.Bytes(t) is not { Length: > 4 } bytes) return;
            var dir = Path.Combine(Path.GetDirectoryName(s.S.FilePath)!, "cover-now");
            var file = Path.Combine(dir, Convert.ToHexString(SHA256.HashData(bytes))[..16] + (bytes[0] == 0x89 ? ".png" : ".jpg"));
            Directory.CreateDirectory(dir);
            if (!File.Exists(file)) File.WriteAllBytes(file, bytes);
            Dispatcher.UIThread.Post(() =>
            {
                if (closed || of != number) return;
                art = new Uri(file).AbsoluteUri; artFile = file; Refresh();
                // the one before may still be on its way to the screen: only older ones go
                foreach (var f in new DirectoryInfo(dir).GetFiles().OrderByDescending(f => f.LastWriteTimeUtc).Skip(3))
                    try { if (f.FullName != file) f.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            });
        }
        catch (Exception e) { Log.Note("media keys, cover: " + e.Message); }
    });

    // ------------------------------------------------------------ what the desktop asks for

    /// <summary>A button. value: the first number of the call; track: the song it is meant for. False when there is no such button.</summary>
    public bool Press(string button, long value = 0, string? track = null)
    {
        var p = s.P;
        switch (button)
        {
            case "Play": p.Play(); break;
            case "Pause": p.Pause(); break;
            case "PlayPause": p.TogglePlay(); break;
            case "Stop": p.Pause(); p.Seek(0); break;
            case "Next": if (p.Cur != null) p.Next(); break;
            case "Previous": if (p.Cur != null) p.Prev(); break;
            case "Seek":
                if (p.Cur is { } c) { var to = p.Pos + value / 1e6; if (to > c.Seconds) p.Next(); else p.Seek(to); }
                break;
            case "SetPosition":
                if (p.Cur is { } d && track == TrackId && value >= 0 && value <= Micro(d.Seconds)) p.Seek(value / 1e6);
                break;
            default: return false;
        }
        return true;
    }

    /// <summary>A value the desktop may change. False when it can't be changed.</summary>
    public bool Change(string what, VariantValue v)
    {
        var p = s.P;
        switch (what)
        {
            case "Volume": p.SetVolume((int)Math.Round(Math.Clamp(v.GetDouble(), 0, 1) * 100)); return true;
            case "Shuffle": if (p.Shuffle != v.GetBool()) p.ToggleShuffle(); return true;
            case "LoopStatus":
                var want = v.GetString() switch { "Track" => "one", "Playlist" => "all", "None" => "off", _ => p.Repeat };
                for (int i = 0; i < 3 && p.Repeat != want; i++) p.CycleRepeat();
                return true;
            case "Rate": return true; // only 1 is offered
            default: return false;
        }
    }

    string IMethodHandler.Path => "/org/mpris/MediaPlayer2";
    bool IMethodHandler.RunMethodHandlerSynchronously(Message m) => true; // in the order they come; the work itself is done on the window's thread

    async ValueTask IMethodHandler.HandleMethodAsync(MethodContext c)
    {
        if (c.IsDBusIntrospectRequest) { c.ReplyIntrospectXml(new ReadOnlyMemory<byte>[] { Description }); return; }
        try { var answer = Read(c); await Dispatcher.UIThread.InvokeAsync(answer); }
        catch (Exception e) { if (!c.ReplySent) c.ReplyError(Bus + ".Error.InvalidArgs", e.Message); }
    }

    /// <summary>Reads the question here, and gives back what answers it on the window's thread.</summary>
    Action Read(MethodContext c)
    {
        var r = c.Request.GetBodyReader(); string part = c.Request.InterfaceAsString ?? "", what = c.Request.MemberAsString ?? "", form = c.Request.SignatureAsString ?? "";
        switch (part, what, form)
        {
            case (Props, "GetAll", "s"):
                var all = r.ReadString();
                return () => { using var w = c.CreateReplyWriter("a{sv}"); w.WriteDictionary(Values(all) ?? new()); c.Reply(w.CreateMessage()); };
            case (Props, "Get", "ss"):
                string of = r.ReadString(), one = r.ReadString();
                return () =>
                {
                    if (Values(of)?.TryGetValue(one, out var v) != true) { c.ReplyError(Bus + ".Error.UnknownProperty", "No property " + one); return; }
                    using var w = c.CreateReplyWriter("v"); w.WriteVariant(v); c.Reply(w.CreateMessage());
                };
            case (Props, "Set", "ssv"):
                string on = r.ReadString(), which = r.ReadString(); var to = r.ReadVariantValue();
                return () => { if (on == Buttons && Change(which, to)) Done(c); else c.ReplyError(Bus + ".Error.PropertyReadOnly", which + " can't be changed"); };
            case (Root, "Raise", ""): return () => { Done(c); raise(); };
            case (Root, "Quit", ""): return () => { Done(c); quit(); };
            case (Buttons, "Seek", "x"): var by = r.ReadInt64(); return () => { Press(what, by); Done(c); };
            case (Buttons, "SetPosition", "ox"): var song = r.ReadObjectPathAsString(); var at = r.ReadInt64(); return () => { Press(what, at, song); Done(c); };
            case (Buttons, "OpenUri", "s"): return () => c.ReplyError(Bus + ".Error.NotSupported", "Vinyl plays the music in its library");
            case (Buttons, _, ""): return () => { if (Press(what)) Done(c); else Unknown(); };
            default: return Unknown;
        }
        void Unknown() => c.ReplyError(Bus + ".Error.UnknownMethod", $"No method {part}.{what}({form})");
    }

    static void Done(MethodContext c) { if (c.NoReplyExpected) return; using var w = c.CreateReplyWriter(""); c.Reply(w.CreateMessage()); }

    // ------------------------------------------------------------ telling the desktop

    void SendValues(Dictionary<string, VariantValue> changed)
    {
        if (name == null || bus is not { } b) return; // whoever finds the name later asks for everything
        using var w = b.GetMessageWriter();
        w.WriteSignalHeader(null, "/org/mpris/MediaPlayer2", Props, "PropertiesChanged", "sa{sv}as");
        w.WriteString(Buttons); w.WriteDictionary(changed); w.WriteArray(Array.Empty<string>());
        b.TrySendMessage(w.CreateMessage());
    }

    void SendSeeked(long at)
    {
        if (name == null || bus is not { } b) return;
        using var w = b.GetMessageWriter();
        w.WriteSignalHeader(null, "/org/mpris/MediaPlayer2", Buttons, "Seeked", "x");
        w.WriteInt64(at); b.TrySendMessage(w.CreateMessage());
    }

    static readonly byte[] Description = Encoding.UTF8.GetBytes("""
        <interface name="org.freedesktop.DBus.Properties">
          <method name="Get"><arg name="interface" type="s" direction="in"/><arg name="name" type="s" direction="in"/><arg name="value" type="v" direction="out"/></method>
          <method name="GetAll"><arg name="interface" type="s" direction="in"/><arg name="values" type="a{sv}" direction="out"/></method>
          <method name="Set"><arg name="interface" type="s" direction="in"/><arg name="name" type="s" direction="in"/><arg name="value" type="v" direction="in"/></method>
          <signal name="PropertiesChanged"><arg name="interface" type="s"/><arg name="changed" type="a{sv}"/><arg name="invalidated" type="as"/></signal>
        </interface>
        <interface name="org.mpris.MediaPlayer2">
          <method name="Raise"/><method name="Quit"/>
          <property name="CanQuit" type="b" access="read"/><property name="CanRaise" type="b" access="read"/><property name="HasTrackList" type="b" access="read"/>
          <property name="Identity" type="s" access="read"/><property name="DesktopEntry" type="s" access="read"/>
          <property name="SupportedUriSchemes" type="as" access="read"/><property name="SupportedMimeTypes" type="as" access="read"/>
        </interface>
        <interface name="org.mpris.MediaPlayer2.Player">
          <method name="Next"/><method name="Previous"/><method name="Pause"/><method name="PlayPause"/><method name="Stop"/><method name="Play"/>
          <method name="Seek"><arg name="Offset" type="x" direction="in"/></method>
          <method name="SetPosition"><arg name="TrackId" type="o" direction="in"/><arg name="Position" type="x" direction="in"/></method>
          <method name="OpenUri"><arg name="Uri" type="s" direction="in"/></method>
          <signal name="Seeked"><arg name="Position" type="x"/></signal>
          <property name="PlaybackStatus" type="s" access="read"/><property name="LoopStatus" type="s" access="readwrite"/><property name="Rate" type="d" access="readwrite"/>
          <property name="Shuffle" type="b" access="readwrite"/><property name="Metadata" type="a{sv}" access="read"/><property name="Volume" type="d" access="readwrite"/>
          <property name="Position" type="x" access="read"><annotation name="org.freedesktop.DBus.Property.EmitsChangedSignal" value="false"/></property>
          <property name="MinimumRate" type="d" access="read"/><property name="MaximumRate" type="d" access="read"/>
          <property name="CanGoNext" type="b" access="read"/><property name="CanGoPrevious" type="b" access="read"/><property name="CanPlay" type="b" access="read"/>
          <property name="CanPause" type="b" access="read"/><property name="CanSeek" type="b" access="read"/><property name="CanControl" type="b" access="read"/>
        </interface>
        """);
}
