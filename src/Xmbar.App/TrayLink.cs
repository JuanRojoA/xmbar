using Windows.Graphics;
using Xmbar.Common;
using Xmbar.ViewModels;

namespace Xmbar.App;

/// <summary>The tray process: takes its commands and tells it things. See <see cref="TrayMessages"/>.</summary>
/// <param name="tray">Its window.</param>
internal sealed class TrayLink(nint tray) : IShortcutOwner
{
    /// <summary>With the tray icon's position on screen.</summary>
    public event Action<PointInt32>? ToggleRequested;

    public event Action<NoiseModes>? ModeSwitchRequested;

    public event Action? ShortcutRequested;

    /// <summary>With the level.</summary>
    public event Action<int>? BatteryLow;

    public event Action? QuitRequested;

    /// <summary>Starts taking commands. The tray may have some waiting.</summary>
    public void Open() => TrayMessages.SendReady(tray, MessageWindow.Create("xmbar.flyout", OnMessage));

    public bool Register() => TrayMessages.Send(tray, TrayMessages.ShortcutChanged) != 0;

    public void Suspend() => TrayMessages.Send(tray, TrayMessages.SuspendShortcut);

    /// <summary>Has the tray keep these for the next process to open with.</summary>
    public void Save(string settings) => TrayMessages.SendSettings(tray, settings);

    private nint? OnMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case TrayMessages.Toggle:
                ToggleRequested?.Invoke(new PointInt32((short)lParam, (short)(lParam >> 16)));
                return 0;
            case TrayMessages.SwitchMode:
                ModeSwitchRequested?.Invoke((NoiseModes)wParam);
                return 0;
            case TrayMessages.OpenShortcut:
                ShortcutRequested?.Invoke();
                return 0;
            case TrayMessages.LowBattery:
                BatteryLow?.Invoke((int)wParam);
                return 0;
            case TrayMessages.Quit:
                QuitRequested?.Invoke();
                return 0;
            default:
                return null;
        }
    }
}
