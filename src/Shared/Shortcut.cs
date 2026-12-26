using System.Runtime.InteropServices;

namespace Xmbar;

/// <summary>
/// Shortcut settings in HKCU\Software\xmbar. The settings window writes them, the tray reads them.
/// </summary>
static partial class Shortcut
{
    // RegisterHotKey modifiers
    public const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    /// <summary>Modifiers in the high word, virtual key in the low word; 0 is none.</summary>
    public static uint Keys { get => Read("Shortcut", (Ctrl | Alt) << 16 | 'N'); set => Write("Shortcut", value); }

    /// <summary>Modes the shortcut goes through, as bits 1 &lt;&lt; NoiseMode (Off, ANC, Ambient).</summary>
    public static uint Modes { get => Read("ShortcutModes", 0b110); set => Write("ShortcutModes", value); }

    public static bool MiddleClick { get => Read("MiddleClick", 1) != 0; set => Write("MiddleClick", value ? 1u : 0); }

    const string Key = @"Software\xmbar";
    static readonly nint HKCU = unchecked((int)0x80000001);

    static uint Read(string name, uint fallback)
    {
        var size = 4;
        return RegGetValue(HKCU, Key, name, 0x10 /* REG_DWORD */, 0, out var value, ref size) == 0 ? value : fallback;
    }

    static void Write(string name, uint value) => RegSetKeyValue(HKCU, Key, name, 4, value, 4);

    [LibraryImport("advapi32", EntryPoint = "RegGetValueW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegGetValue(nint key, string sub, string value, uint flags, nint type, out uint data, ref int size);
    [LibraryImport("advapi32", EntryPoint = "RegSetKeyValueW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int RegSetKeyValue(nint key, string sub, string value, uint type, in uint data, int size);
}
