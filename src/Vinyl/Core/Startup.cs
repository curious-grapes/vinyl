using Microsoft.Win32;

namespace Vinyl.Core;

/// <summary>"Start with Windows": one value under the user's Run key, written only when the switch is used.</summary>
public static class Startup
{
    internal const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Value = "Vinyl";
    public static bool Available => OperatingSystem.IsWindows() && Environment.ProcessPath is { } p && Path.GetFileNameWithoutExtension(p).Equals("Vinyl", StringComparison.OrdinalIgnoreCase);
    public static bool On
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return false;
            try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Value) is string; } catch { return false; }
        }
        set
        {
            if (!OperatingSystem.IsWindows() || !Available) return;
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(Key);
                if (value) k.SetValue(Value, "\"" + Environment.ProcessPath + "\""); else k.DeleteValue(Value, false);
            }
            catch { }
        }
    }
}
