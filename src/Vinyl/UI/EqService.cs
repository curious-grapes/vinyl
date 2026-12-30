using Avalonia.Threading;
using Vinyl.Core;

namespace Vinyl.UI;

/// <summary>EQ per output device: reads the device list, keeps the engine's EQ in step with the playing device,
/// and is the one place views read and change a device's EQ (stored in LibraryData.Eq by device name).</summary>
public static class EqService
{
    /// <summary>Presets in the order the chips show them.</summary>
    public static readonly (string Name, double[] Gains)[] Presets =
    {
        ("Flat", Core.Presets.All["Flat"]),
        ("Warm", Core.Presets.All["Warm"]),
        ("Bass boost", Core.Presets.All["Bass boost"]),
        ("Vocal", Core.Presets.All["Vocal"]),
        ("Loudness", new double[] { 5, 4, 1, 0, -1, -1, 0, 2, 4, 5 }),
        ("Treble", Core.Presets.All["Treble"]),
    };
    public static double[]? PresetGains(string name) => Presets.FirstOrDefault(p => p.Name == name).Gains;

    /// <summary>The device name whose EQ the engine has now.</summary>
    public static string? Active { get; private set; }
    static string? lastDevice;
    static DispatcherTimer? timer;

    public static void Start(AppState s)
    {
        Active = null; lastDevice = null;
        s.LibraryChanged += () => { Active = null; Poll(s, quiet: true); };
        Poll(s, quiet: true);
        timer?.Stop();
        timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Poll(s, quiet: false));
        timer.Start();
    }

    // ------------------------------------------------------------ devices

    public sealed record Device(string Id, string Name, bool Present);

    /// <summary>Devices the engine offers now, then devices seen before that are not connected.</summary>
    public static List<Device> Devices(AppState s)
    {
        var list = new List<Device>();
        try { foreach (var d in s.P.Engine.Devices()) if (!list.Any(x => x.Name == d.Name)) list.Add(new(d.Id, d.Name, true)); }
        catch { }
        foreach (var name in s.P.Data.Eq.Keys.ToList())
            if (!list.Any(x => x.Name == name)) list.Add(new("", name, false));
        if (list.Count == 0) list.Add(new("", "Default device", true));
        return list;
    }

    /// <summary>The name of the device playing now (the first one when the engine can't tell).</summary>
    public static string CurrentName(AppState s)
    {
        string? id = null;
        try { id = s.P.Engine.CurrentDevice; } catch { }
        var devs = Devices(s);
        return (devs.FirstOrDefault(d => d.Present && d.Id == id) ?? devs.FirstOrDefault(d => d.Present) ?? devs[0]).Name;
    }

    /// <summary>Switches output to this device (settings' device list).</summary>
    public static void Pick(AppState s, Device d)
    {
        if (!d.Present) return;
        try { s.P.Engine.SetDevice(d.Id); } catch { }
        lastDevice = null; // forces the "Output:" toast even if the engine reports the same id
        Poll(s, quiet: false, forced: d.Name);
    }

    static void Poll(AppState s, bool quiet, string? forced = null)
    {
        string name;
        try { name = forced ?? CurrentName(s); } catch { return; }
        if (Active == null) { Active = name; lastDevice = name; Push(s); return; }
        if (name == lastDevice) return;
        lastDevice = name;
        if (s.S.EqAuto)
        {
            Active = name;
            Push(s);
            var eq = Get(s, name);
            if (!s.P.Data.Eq.ContainsKey(name)) { Touch(s, name); }
            if (!quiet) s.ShowToast(new Notice("dev", "Output: " + name, "EQ “" + Label(eq) + "” loaded for this device"));
        }
        else if (!quiet) s.ShowToast(new Notice("dev", "Output: " + name, "EQ unchanged (auto-switch is off)"));
        s.Touch();
    }

    // ------------------------------------------------------------ EQ per device

    /// <summary>The stored EQ of a device; a device not seen before is flat (and not stored until it changes).</summary>
    public static LibraryData.DeviceEq Get(AppState s, string name)
        => s.P.Data.Eq.TryGetValue(name, out var e) ? e : new LibraryData.DeviceEq { On = false };

    public static string Label(LibraryData.DeviceEq e) => e.Preset;

    /// <summary>Changes a device's EQ, saves it with the library and applies it when that device's EQ is the active one.</summary>
    public static void Update(AppState s, string name, Action<LibraryData.DeviceEq> change)
    {
        var e = Get(s, name);
        e.Bands = e.Bands.Length == 10 ? e.Bands : new double[10];
        change(e);
        e.LastSeen = DateTime.UtcNow;
        s.P.Data.Eq[name] = e;
        s.P.Data.Save();
        if (!s.S.EqAuto) Active = name; // auto-switch off: the EQ you edit is the one you hear
        if (name == Active) Push(s);
        s.Touch();
    }

    public static void SetPreset(AppState s, string name, string preset)
    {
        var g = PresetGains(preset); if (g == null) return;
        Update(s, name, e => { e.Preset = preset; e.Bands = g.ToArray(); e.On = preset != "Flat"; });
    }

    static void Touch(AppState s, string name)
    {
        // remember that the device was seen, so it is listed later even when it is not connected
        var e = Get(s, name); e.LastSeen = DateTime.UtcNow; s.P.Data.Eq[name] = e; s.P.Data.Save();
    }

    /// <summary>The preamp sent to the engine: lowered so the largest boost can't clip.</summary>
    public static double SafePreamp(LibraryData.DeviceEq e) => Math.Min(e.Preamp, -Math.Max(0, e.Bands.DefaultIfEmpty(0).Max()));

    /// <summary>While a slider is dragged: lets the engine play the unsaved values when this device's EQ is the active one.</summary>
    public static void Preview(AppState s, string name, double preamp, double[] bands)
    {
        if (!s.S.EqAuto) Active = name;
        if (name != Active) return;
        var tmp = new LibraryData.DeviceEq { On = true, Preamp = preamp, Bands = bands.ToArray() };
        try { s.P.Engine.SetEqualizer(true, SafePreamp(tmp), tmp.Bands); } catch { }
    }

    /// <summary>Sends the active device's EQ to the engine.</summary>
    public static void Push(AppState s)
    {
        if (Active == null) return;
        var e = Get(s, Active);
        try { s.P.Engine.SetEqualizer(e.On, SafePreamp(e), e.Bands.Length == 10 ? e.Bands : new double[10]); } catch { }
    }
}
