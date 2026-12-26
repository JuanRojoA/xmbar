using Windows.Win32;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace Xmbar.Common;

/// <summary>The values are RegisterHotKey's.</summary>
[Flags]
public enum KeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

/// <summary>A keyboard shortcut.</summary>
/// <param name="Key">A virtual-key code; 0 for no shortcut.</param>
public readonly record struct KeyChord(KeyModifiers Modifiers, ushort Key)
{
    private const int MaxLayouts = 16;

    public static KeyChord None => default;

    /// <summary>In one number, to store: modifiers in the high word, key in the low one.</summary>
    public int Value => (int)Modifiers << 16 | Key;

    /// <summary>
    /// Whether it can work in every app: without Ctrl, Alt or Win, a key other than F1 to F24
    /// would no longer type.
    /// </summary>
    public bool IsUsable =>
        !IsModifier(Key)
        && (
            (Modifiers & ~KeyModifiers.Shift) != 0 || (VIRTUAL_KEY)Key is >= VIRTUAL_KEY.VK_F1 and <= VIRTUAL_KEY.VK_F24
        );

    public static KeyChord FromValue(int value) => new((KeyModifiers)(value >> 16), (ushort)value);

    public static bool IsModifier(ushort key) =>
        (VIRTUAL_KEY)key
            is (>= VIRTUAL_KEY.VK_SHIFT and <= VIRTUAL_KEY.VK_MENU)
                or (>= VIRTUAL_KEY.VK_LSHIFT and <= VIRTUAL_KEY.VK_RMENU)
                or VIRTUAL_KEY.VK_LWIN
                or VIRTUAL_KEY.VK_RWIN;

    /// <summary>As in "Ctrl + Alt + N".</summary>
    public override string ToString()
    {
        if (Key == 0)
        {
            return "None";
        }

        var modifiers = Modifiers; // a struct's own members are out of a local function's reach
        var parts = new List<string>();
        AddIf(KeyModifiers.Windows, "Win");
        AddIf(KeyModifiers.Control, "Ctrl");
        AddIf(KeyModifiers.Alt, "Alt");
        AddIf(KeyModifiers.Shift, "Shift");
        parts.Add(NameOf(Key));
        return string.Join(" + ", parts);

        void AddIf(KeyModifiers modifier, string name)
        {
            if ((modifiers & modifier) != 0)
            {
                parts.Add(name);
            }
        }
    }

    /// <summary>
    /// The character these keys type on one of the installed keyboard layouts, if any: there,
    /// Ctrl + Alt is AltGr.
    /// </summary>
    public string? FindTypedCharacter()
    {
        if ((Modifiers & ~KeyModifiers.Shift) != (KeyModifiers.Control | KeyModifiers.Alt))
        {
            return null;
        }

        const byte pressed = 0x80;
        const uint keepDeadKeys = 4;
        Span<byte> keys = stackalloc byte[256];
        keys.Clear();
        keys[(int)VIRTUAL_KEY.VK_CONTROL] = keys[(int)VIRTUAL_KEY.VK_MENU] = pressed;
        keys[(int)VIRTUAL_KEY.VK_SHIFT] = Modifiers.HasFlag(KeyModifiers.Shift) ? pressed : (byte)0;

        Span<HKL> layouts = stackalloc HKL[MaxLayouts];
        Span<char> typed = stackalloc char[8];
        foreach (var layout in layouts[..PInvoke.GetKeyboardLayoutList(layouts)])
        {
            var length = ToUnicode(Key, keys, typed, keepDeadKeys, layout);
            if (length != 0 && !char.IsControl(typed[0]))
            {
                return new string(typed[..Math.Max(1, length)]); // negative for a dead key
            }
        }

        return null;
    }

    private static unsafe int ToUnicode(ushort key, Span<byte> keys, Span<char> typed, uint flags, HKL layout)
    {
        fixed (byte* state = keys)
        fixed (char* buffer = typed)
        {
            return PInvoke.ToUnicodeEx(key, 0, state, buffer, typed.Length, flags, layout);
        }
    }

    private static string NameOf(ushort key)
    {
        if (key is (>= 'A' and <= 'Z') or (>= '0' and <= '9'))
        {
            return ((char)key).ToString();
        }

        const int extendedKey = 1 << 24;
        var scan = PInvoke.MapVirtualKey(key, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC_EX);
        // Without the flag, the arrows and their neighbours get the names of the number pad's keys.
        var isExtended = scan > 0xff || (VIRTUAL_KEY)key is >= VIRTUAL_KEY.VK_PRIOR and <= VIRTUAL_KEY.VK_DELETE;
        Span<char> name = stackalloc char[64];
        var length = PInvoke.GetKeyNameText((int)(scan & 0xff) << 16 | (isExtended ? extendedKey : 0), name);
        return length > 0 ? new string(name[..length]) : $"Key {key}";
    }
}
