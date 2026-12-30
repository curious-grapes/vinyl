using Microsoft.Win32;

namespace Vinyl.Core;

/// <summary>Whether Windows draws its taskbar light. This is not the theme of apps: Windows has a setting for each.</summary>
public static class TaskbarTheme
{
    /// <summary>Tests put their own answer here.</summary>
    public static Func<bool> Light = Read;

    public static bool Read()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return k?.GetValue("SystemUsesLightTheme") is int and not 0; }
        catch { return false; }
    }
}
