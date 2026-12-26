using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Xmbar.Common;

namespace Xmbar.Tray;

/// <summary>
/// The icon and everything that starts from it. Nothing here polls: Windows says when a headset
/// may have come or gone, and the battery is read on hover and by a lazy timer.
/// </summary>
internal sealed unsafe class TrayApp : IDisposable
{
    private const int HotKeyId = 1;
    private const long HoverRefreshMs = 2000;
    private const long HoverPauseMs = 500; // without the pointer moving on the icon: the next move is a new hover

    private readonly uint _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
    private readonly ShortcutSettings _shortcut = new();
    private readonly HeadsetWatch _headset = new();
    private readonly LowBatteryWatch _lowBattery = new();
    private readonly BatteryRecorder _recorder = new();
    private readonly HWND _window;
    private readonly TrayIcon _icon;
    private readonly FlyoutHost _flyout;

    private long _hoveredAt;
    private bool _isDwelling;
    private bool _isRecording;

    public TrayApp()
    {
        _window = (HWND)MessageWindow.Create("xmbar.tray", OnMessage, broadcasts: true);
        _icon = new TrayIcon(_window);
        _flyout = new FlyoutHost(_window);
        AudioEvents.Listen(_window);
        Refresh();
        _icon.Add();
        RegisterShortcut();
    }

    /// <summary>Each fires once and is set again when needed.</summary>
    private enum Timer : uint
    {
        /// <summary>Audio devices changed. Several do at a time, so act after the last.</summary>
        Settle = 1,

        /// <summary>The pointer may be resting on the icon, not just passing over it.</summary>
        Dwell,

        /// <summary>Keeps the icon honest while connected; the XM6 loses about 1% in 20 minutes.</summary>
        Battery,

        /// <summary>Just after connecting, Windows may still have the level from before a charge.</summary>
        LowBattery,
        StartRecording,
    }

    public void Dispose() => _icon.Dispose();

    /// <summary>Starts a timer, or starts it over.</summary>
    private void Start(Timer timer)
    {
        var (milliseconds, tolerance) = timer switch
        {
            Timer.Settle => (1000u, 0u),
            Timer.Dwell => (80u, 0u),
            // The tolerance lets Windows fold the wake-up into one that was happening anyway.
            Timer.Battery => (10 * 60_000u, 2 * 60_000u),
            Timer.LowBattery => (30_000u, 0u),
            Timer.StartRecording => (45_000u, 0u),
            _ => throw new ArgumentOutOfRangeException(nameof(timer)),
        };
        PInvoke.SetCoalescableTimer(_window, (nuint)timer, milliseconds, null, tolerance);
    }

    private void Stop(Timer timer) => PInvoke.KillTimer(_window, (nuint)timer);

    private nint? OnMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case TrayIcon.Message:
                OnIconMessage((uint)(ushort)lParam, anchor: (nint)(uint)wParam);
                return 0;
            case PInvoke.WM_TIMER:
                Stop((Timer)wParam);
                OnTimer((Timer)wParam);
                return 0;
            case PInvoke.WM_HOTKEY:
                SwitchMode();
                return 0;
            case PInvoke.WM_SETTINGCHANGE or PInvoke.WM_DPICHANGED:
                _icon.Redraw();
                return null;
            case AudioEvents.Message:
                Start(Timer.Settle);
                return 0;
            case TrayMessages.Ready:
                _flyout.OnReady((HWND)wParam);
                return 0;
            case TrayMessages.Settings:
                _flyout.Settings = TrayMessages.ReadSettings(lParam);
                return 1;
            case TrayMessages.ShortcutChanged:
                return RegisterShortcut() ? 1 : 0;
            case TrayMessages.SuspendShortcut:
                PInvoke.UnregisterHotKey(_window, HotKeyId);
                return 0;
            default:
                if (message == _taskbarCreated) // Explorer restarted
                {
                    _icon.Add();
                }

                return null;
        }
    }

    private void OnIconMessage(uint message, nint anchor)
    {
        if (message == PInvoke.WM_MOUSEMOVE)
        {
            OnHover();
            return;
        }

        switch (message)
        {
            case PInvoke.NIN_SELECT or TrayIcon.SelectedWithKeyboard:
                Post(TrayMessages.Toggle, lParam: anchor);
                break;
            case PInvoke.WM_MBUTTONUP when _shortcut.MiddleClick:
                SwitchMode();
                break;
            case PInvoke.WM_CONTEXTMENU:
                ShowMenu();
                break;
            default:
                return;
        }

        _isDwelling = false;
    }

    private void OnTimer(Timer timer)
    {
        switch (timer)
        {
            case Timer.Dwell:
                if (_isDwelling && PInvoke.GetCursorPos(out var pointer) && _icon.Contains(pointer))
                {
                    _flyout.Warm(_headset.Address); // a click is likely
                }

                _isDwelling = false;
                break;
            case Timer.LowBattery:
                Refresh();
                if (_lowBattery.Confirm())
                {
                    Post(TrayMessages.LowBattery, _headset.Battery ?? 0);
                }

                break;
            case Timer.StartRecording:
                _isRecording = true;
                Refresh();
                break;
            default:
                Refresh();
                break;
        }
    }

    /// <summary>The tooltip is about to show: read the battery now.</summary>
    private void OnHover()
    {
        var now = Environment.TickCount64;
        var since = now - _hoveredAt;
        _hoveredAt = now;
        if (since > HoverRefreshMs)
        {
            Refresh();
        }

        if (since > HoverPauseMs && !_isDwelling)
        {
            _isDwelling = true;
            Start(Timer.Dwell);
        }
    }

    private void Refresh()
    {
        var wasConnected = _headset.IsConnected;
        _headset.Refresh();
        _icon.Update(_headset.Description, _headset.IsConnected, _headset.Battery);

        if (_headset.IsConnected)
        {
            Start(Timer.Battery);
        }
        else
        {
            Stop(Timer.Battery);
        }

        if (_headset.IsConnected != wasConnected)
        {
            _isRecording = false; // until Windows has the current level
            if (_headset.IsConnected)
            {
                Start(Timer.StartRecording);
            }
            else
            {
                Stop(Timer.StartRecording);
            }
        }

        if (_lowBattery.Update(_headset.Battery))
        {
            Start(Timer.LowBattery);
        }

        if (_isRecording && !_headset.IsDemo && _headset.Battery is { } level)
        {
            _recorder.Record(level);
        }
    }

    private void SwitchMode() => Post(TrayMessages.SwitchMode, (nint)_shortcut.Modes);

    private void Post(uint message, nint wParam = 0, nint lParam = 0) =>
        _flyout.Post(_headset.Address, message, wParam, lParam);

    /// <returns>False when another app already has the keys.</returns>
    private bool RegisterShortcut()
    {
        PInvoke.UnregisterHotKey(_window, HotKeyId);
        var keys = _shortcut.Keys;
        return keys == KeyChord.None
            || PInvoke.RegisterHotKey(
                _window,
                HotKeyId,
                (HOT_KEY_MODIFIERS)keys.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT,
                keys.Key
            );
    }

    private void ShowMenu()
    {
        switch (TrayMenu.Show(_window, startsWithWindows: Autostart.IsEnabled))
        {
            case TrayMenu.Command.StartWithWindows:
                Autostart.IsEnabled = !Autostart.IsEnabled;
                break;
            case TrayMenu.Command.Shortcut:
                Post(TrayMessages.OpenShortcut);
                break;
            case TrayMenu.Command.Quit:
                _flyout.Quit();
                PInvoke.PostQuitMessage(0);
                break;
        }
    }
}
