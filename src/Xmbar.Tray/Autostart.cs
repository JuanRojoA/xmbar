using Microsoft.Win32;

namespace Xmbar.Tray;

/// <summary>Starting with Windows, for this user.</summary>
internal static class Autostart
{
    private const string Path = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "xmbar";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Path);
            if (value)
            {
                key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            }
            else
            {
                key.DeleteValue(Name, throwOnMissingValue: false);
            }
        }
    }
}
