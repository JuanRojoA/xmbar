using System.Runtime.InteropServices;
using Xmbar;
using Xmbar.Tray;
using static Xmbar.Tray.Native;

static unsafe class Program
{
    const int CmdAutostart = 1, CmdExit = 2, CmdShortcut = 3, HotKeyId = 1;
    const nuint SettleTimer = 1, DwellTimer = 2, BatteryTimer = 3, LowTimer = 4, LogTimer = 5; // all one-shot
    const uint SettleMs = 1000, DwellMs = 80;
    // Keeps the gauge honest while connected. The XM6 loses about 1% in 20 minutes, and the
    // generous tolerance lets Windows fold the wake-up into one that was happening anyway.
    const uint BatteryMs = 10 * 60_000, BatteryToleranceMs = 2 * 60_000;
    const int LowBattery = 20, Recharged = 30;
    const uint LowMs = 30_000;
    const uint LogMs = 45_000; // after connecting, when Windows has the current level

    static nint _hwnd;
    static uint _taskbarCreated;
    static long _hoverRefreshed;
    static bool _dwelling;
    static bool _lowPending, _lowNotified;
    static bool _logging;
    static TrayIcon _icon = null!;
    static BluetoothWatch _bluetooth = null!;
    static FlyoutHost _flyout = null!;

    static void Main()
    {
        CreateMutex(0, 1, @"Local\xmbar");
        if (Marshal.GetLastPInvokeError() == 183) return; // already running

        var inst = GetModuleHandle(0);
        fixed (char* cls = "xmbar.tray")
        {
            var wc = new WNDCLASSEX { cbSize = sizeof(WNDCLASSEX), lpfnWndProc = &WndProc, hInstance = inst, lpszClassName = cls };
            RegisterClassEx(wc);
        }
        _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        _hwnd = CreateWindowEx(0, "xmbar.tray", "xmbar.tray", 0, 0, 0, 0, 0, 0, 0, inst, 0);
        _icon = new TrayIcon(_hwnd);
        _bluetooth = new BluetoothWatch();
        _flyout = new FlyoutHost(_hwnd);
        AudioEvents.Listen(_hwnd);
        Refresh();
        _icon.Add();
        RegisterShortcut();

        while (GetMessage(out var msg, 0, 0, 0) > 0) DispatchMessage(msg);
        _icon.Remove();
    }

    /// <summary>False when another app already owns the keys.</summary>
    static bool RegisterShortcut()
    {
        UnregisterHotKey(_hwnd, HotKeyId);
        var keys = Shortcut.Keys;
        const uint NoRepeat = 0x4000;
        return keys == 0 || RegisterHotKey(_hwnd, HotKeyId, keys >> 16 | NoRepeat, keys & 0xffff) != 0;
    }

    static void Cycle() => _flyout.Post(_bluetooth.Address, Ipc.Cycle, (nint)Shortcut.Modes);

    static void UpdateIcon()
    {
        var b = _bluetooth;
        _icon.Update(!b.Connected ? $"{b.Name}\nDisconnected" : b.Battery is { } level ? $"{b.Name}\n{level}% battery" : b.Name,
            !b.Connected ? TrayIcon.Disconnected : b.Battery ?? 100);
    }

    static void Refresh()
    {
        var wasConnected = _bluetooth.Connected;
        _bluetooth.Refresh();
        UpdateIcon();
        if (_bluetooth.Connected) SetCoalescableTimer(_hwnd, BatteryTimer, BatteryMs, 0, BatteryToleranceMs);
        else KillTimer(_hwnd, BatteryTimer);
        WatchLowBattery();
        if (_bluetooth.Connected != wasConnected)
        {
            _logging = false;
            if (_bluetooth.Connected) SetTimer(_hwnd, LogTimer, LogMs, 0);
            else KillTimer(_hwnd, LogTimer);
        }
        if (_logging && !BluetoothWatch.IsDemo && _bluetooth.Battery is > 0 and var level) BatteryLog.Add(level);
    }

    /// <summary>One notification per discharge.</summary>
    static void WatchLowBattery(bool confirmed = false)
    {
        if (_bluetooth.Battery is not (> 0 and var level)) { _lowPending = false; return; }
        if (level >= Recharged) _lowNotified = false;
        if (level > LowBattery) _lowPending = false;
        else if (!_lowNotified && confirmed)
        {
            _lowNotified = true;
            // The flyout process draws it, like the rest of the UI.
            _flyout.Post(_bluetooth.Address, Ipc.LowBattery, level);
        }
        else if (!_lowNotified && !_lowPending)
        {
            // Just after connecting, Windows may still have the level from before a charge.
            _lowPending = true;
            SetTimer(_hwnd, LowTimer, LowMs, 0);
        }
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case TrayIcon.CallbackMessage:
                switch ((uint)(lParam & 0xffff))
                {
                    case NIN_SELECT or NIN_KEYSELECT:
                        StopDwell();
                        _flyout.Toggle(_bluetooth.Address, (nint)(uint)wParam); // v4: wParam is the anchor point
                        break;
                    case WM_MBUTTONUP:
                        StopDwell();
                        if (Shortcut.MiddleClick) Cycle();
                        break;
                    case WM_CONTEXTMENU:
                        StopDwell();
                        ShowMenu();
                        break;
                    case WM_MOUSEMOVE:
                        OnHover();
                        break;
                }
                return 0;
            case WM_TIMER:
                KillTimer(hwnd, (nuint)wParam);
                if ((nuint)wParam is SettleTimer or BatteryTimer) Refresh();
                else if ((nuint)wParam == LogTimer)
                {
                    _logging = true;
                    Refresh();
                }
                else if ((nuint)wParam == LowTimer)
                {
                    Refresh();
                    WatchLowBattery(confirmed: _lowPending);
                    _lowPending = false;
                }
                else if (_dwelling)
                {
                    _dwelling = false;
                    // Resting on the icon, not passing over it: a click is likely.
                    if (GetCursorPos(out var p) != 0 && _icon.Contains(p)) _flyout.Warm(_bluetooth.Address);
                }
                return 0;
            case AudioEvents.Message:
                SetTimer(hwnd, SettleTimer, SettleMs, 0); // several endpoints change at once; act after the last
                return 0;
            case WM_SETTINGCHANGE or WM_DPICHANGED:
                _icon.Redraw();
                break;
            case WM_HOTKEY:
                Cycle();
                return 0;
            case Ipc.ShortcutChanged:
                if (wParam == 1) { UnregisterHotKey(hwnd, HotKeyId); return 1; }
                return RegisterShortcut() ? 1 : 0;
            case Ipc.Ready:
                _flyout.OnReady(wParam);
                return 0;
            case Ipc.WM_COPYDATA:
                _flyout.State = Ipc.ReadState(lParam);
                return 1;
        }
        if (msg == _taskbarCreated) { _icon.Add(); return 0; } // Explorer restarted
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>The tooltip is about to show: read the battery now instead of polling for it.</summary>
    static void OnHover()
    {
        var now = Environment.TickCount64;
        if (now - _hoverRefreshed > 2000) Refresh();
        if (now - _hoverRefreshed > 500 && !_dwelling)
        {
            _dwelling = true;
            SetTimer(_hwnd, DwellTimer, DwellMs, 0);
        }
        _hoverRefreshed = now;
    }

    static void StopDwell()
    {
        _dwelling = false;
        KillTimer(_hwnd, DwellTimer);
    }

    static void ShowMenu()
    {
        var menu = CreatePopupMenu();
        AppendMenu(menu, Autostart.Enabled ? MF_CHECKED : 0, CmdAutostart, "Start with Windows");
        AppendMenu(menu, 0, CmdShortcut, "Shortcut\u2026");
        AppendMenu(menu, MF_SEPARATOR, 0, null);
        AppendMenu(menu, 0, CmdExit, "Quit");
        GetCursorPos(out var pt);
        SetForegroundWindow(_hwnd);
        var cmd = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN, pt.X, pt.Y, _hwnd, 0);
        PostMessage(_hwnd, 0, 0, 0);
        DestroyMenu(menu);
        if (cmd == CmdAutostart) Autostart.Enabled = !Autostart.Enabled;
        else if (cmd == CmdShortcut) _flyout.Post(_bluetooth.Address, Ipc.OpenShortcut);
        else if (cmd == CmdExit) { _flyout.Quit(); PostQuitMessage(0); }
    }
}

static unsafe class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "xmbar";

    public static bool Enabled
    {
        get
        {
            var size = 0;
            return RegGetValue(HKCU, Key, Name, 0x2 /* REG_SZ */, 0, null, ref size) == 0;
        }
        set
        {
            var command = $"\"{Environment.ProcessPath}\"";
            if (value) RegSetKeyValue(HKCU, Key, Name, 1, command, (command.Length + 1) * 2);
            else RegDeleteKeyValue(HKCU, Key, Name);
        }
    }
}
