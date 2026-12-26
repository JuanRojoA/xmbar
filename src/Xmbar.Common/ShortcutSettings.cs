using Microsoft.Win32;

namespace Xmbar.Common;

/// <summary>The noise-control shortcut. The settings window writes these, the tray reads them.</summary>
/// <param name="path">Where under HKEY_CURRENT_USER; other than the usual place in tests.</param>
public sealed class ShortcutSettings(string path = @"Software\xmbar")
{
    /// <summary>Ctrl + Alt + N, unless changed.</summary>
    public KeyChord Keys
    {
        get => KeyChord.FromValue(Read("Shortcut") ?? new KeyChord(KeyModifiers.Control | KeyModifiers.Alt, 'N').Value);
        set => Write("Shortcut", value.Value);
    }

    public NoiseModes Modes
    {
        get => (NoiseModes)(Read("ShortcutModes") ?? (int)(NoiseModes.NoiseCancelling | NoiseModes.Ambient));
        set => Write("ShortcutModes", (int)value);
    }

    /// <summary>Whether a middle-click on the tray icon does the same.</summary>
    public bool MiddleClick
    {
        get => Read("MiddleClick") != 0;
        set => Write("MiddleClick", value ? 1 : 0);
    }

    private int? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(path);
        return key?.GetValue(name) as int?;
    }

    private void Write(string name, int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(path);
        key.SetValue(name, value);
    }
}
