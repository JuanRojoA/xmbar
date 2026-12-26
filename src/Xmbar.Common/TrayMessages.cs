using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.DataExchange;

namespace Xmbar.Common;

/// <summary>What the tray process (xmbar.exe) and the flyout process (xmbar-flyout.exe) tell each other.</summary>
public static unsafe class TrayMessages
{
    /// <summary>To the tray: ready for the messages below. wParam is the flyout's window.</summary>
    public const uint Ready = PInvoke.WM_APP + 10;

    /// <summary>To the flyout: open or close it. lParam is where the icon is: x in the low word, y in the high one.</summary>
    public const uint Toggle = PInvoke.WM_APP + 11;

    /// <summary>To the flyout: exit now.</summary>
    public const uint Quit = PInvoke.WM_APP + 12;

    /// <summary>To the flyout: switch to the next noise mode. wParam is which to go through, <see cref="NoiseModes"/>.</summary>
    public const uint SwitchMode = PInvoke.WM_APP + 13;

    /// <summary>To the flyout: open the shortcut's settings.</summary>
    public const uint OpenShortcut = PInvoke.WM_APP + 14;

    /// <summary>To the tray: read the shortcut's settings again. Returns 0 if another app has the keys.</summary>
    public const uint ShortcutChanged = PInvoke.WM_APP + 15;

    /// <summary>To the flyout: say that the battery is low. wParam is the level.</summary>
    public const uint LowBattery = PInvoke.WM_APP + 16;

    /// <summary>To the tray: let go of the shortcut's keys, so that new ones can be recorded.</summary>
    public const uint SuspendShortcut = PInvoke.WM_APP + 17;

    /// <summary>To the tray: settings for the next <see cref="FlyoutLaunch"/>. Sent and read with the methods below.</summary>
    public const uint Settings = PInvoke.WM_COPYDATA;

    private const int MaxSettingsBytes = 4096;

    public static nint Send(nint window, uint message) => PInvoke.SendMessage((HWND)window, message, 0, 0);

    /// <param name="flyout">The window that takes the messages to the flyout.</param>
    public static void SendReady(nint tray, nint flyout) => PInvoke.SendMessage((HWND)tray, Ready, (nuint)flyout, 0);

    public static void SendSettings(nint window, string settings)
    {
        fixed (char* text = settings)
        {
            var data = new COPYDATASTRUCT { cbData = (uint)settings.Length * sizeof(char), lpData = text };
            PInvoke.SendMessage((HWND)window, Settings, 0, (nint)(&data));
        }
    }

    /// <returns>Null if there are none.</returns>
    public static string? ReadSettings(nint lParam)
    {
        var data = (COPYDATASTRUCT*)lParam;
        return data->cbData is > 0 and <= MaxSettingsBytes
            ? new string((char*)data->lpData, 0, (int)data->cbData / sizeof(char))
            : null;
    }
}
