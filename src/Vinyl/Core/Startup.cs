using Microsoft.Win32;

namespace Vinyl.Core;

/// <summary>"Start with Windows": one value under the user's Run key. On Linux a file in ~/.config/autostart. Written only when the switch is used.</summary>
public static class Startup
{
    internal const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Value = "Vinyl";
    static string Entry => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart", "vinyl.desktop");
    public static bool Available => (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) && Environment.ProcessPath is { } p && Path.GetFileNameWithoutExtension(p).Equals("Vinyl", StringComparison.OrdinalIgnoreCase);
    public static bool On
    {
        get
        {
            if (OperatingSystem.IsLinux()) return File.Exists(Entry);
            if (!OperatingSystem.IsWindows()) return false;
            try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Value) is string; } catch { return false; }
        }
        set
        {
            if (!Available) return;
            try
            {
                if (OperatingSystem.IsLinux())
                {
                    if (!value) { File.Delete(Entry); return; }
                    Directory.CreateDirectory(Path.GetDirectoryName(Entry)!);
                    File.WriteAllText(Entry, $"[Desktop Entry]\nType=Application\nName=Vinyl\nExec=\"{Environment.ProcessPath}\"\nIcon=vinyl\n");
                }
                if (!OperatingSystem.IsWindows()) return;
                using var k = Registry.CurrentUser.CreateSubKey(Key);
                if (value) k.SetValue(Value, "\"" + Environment.ProcessPath + "\""); else k.DeleteValue(Value, false);
            }
            catch { }
        }
    }
}
