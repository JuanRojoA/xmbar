using System.Runtime.InteropServices;

namespace Xmbar;

/// <summary>
/// Window messages between the tray process (xmbar.exe) and the flyout process
/// (xmbar-flyout.exe). Both ends are plain hidden windows, so an idle link costs nothing.
/// </summary>
static partial class Ipc
{
    public const string FlyoutExe = "xmbar-flyout.exe";

    /// <summary>Flyout → tray: wParam is the flyout's control window; ready for commands.</summary>
    public const uint Ready = 0x8000 + 10;
    /// <summary>Tray → flyout: toggle; lParam is the icon position (x low word, y high word).</summary>
    public const uint Toggle = 0x8000 + 11;
    /// <summary>Tray → flyout: exit now.</summary>
    public const uint Quit = 0x8000 + 12;

    /// <summary>Tray → flyout: switch to the next noise mode; wParam is <see cref="Shortcut.Modes"/>.</summary>
    public const uint Cycle = 0x8000 + 13;
    /// <summary>Tray → flyout: open the shortcut window.</summary>
    public const uint OpenShortcut = 0x8000 + 14;
    /// <summary>
    /// Flyout → tray: re-read the shortcut settings; returns 0 if another app owns the keys.
    /// With wParam 1, let go of the keys instead, so the settings window can record them.
    /// </summary>
    public const uint ShortcutChanged = 0x8000 + 15;

    /// <summary>Tray → flyout: notify that the battery is low; wParam is the level.</summary>
    public const uint LowBattery = 0x8000 + 16;

    public const uint WM_COPYDATA = 0x004A;

    [StructLayout(LayoutKind.Sequential)]
    public struct COPYDATASTRUCT { public nint Data; public int Size; public nint Ptr; }

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hwnd, uint msg, nint wParam, ref COPYDATASTRUCT lParam);

    [LibraryImport("user32", EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    /// <summary>Flyout → tray: last known headset settings, handed back on the next launch.</summary>
    public static unsafe void SendState(nint tray, string state)
    {
        fixed (char* p = state)
        {
            var data = new COPYDATASTRUCT { Size = state.Length * 2, Ptr = (nint)p };
            SendMessage(tray, WM_COPYDATA, 0, ref data);
        }
    }

    public static unsafe string ReadState(nint lParam)
    {
        var data = (COPYDATASTRUCT*)lParam;
        return data->Size is > 0 and <= 256 ? new string((char*)data->Ptr, 0, data->Size / 2) : "";
    }
}
