using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using Xmbar.Common;

namespace Xmbar.App.Interop;

/// <summary>
/// Catches the next keyboard shortcut pressed. Ones that other apps have registered never arrive
/// as key presses, so this listens ahead of them, and only while recording.
/// </summary>
internal sealed unsafe class KeyRecorder
{
    private static KeyRecorder? _current; // the one recording

    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private HHOOK _hook;

    /// <summary>With the keys; null for Escape. It goes on recording until <see cref="Stop"/>.</summary>
    public event Action<KeyChord?>? Recorded;

    public void Start()
    {
        if (_hook.IsNull)
        {
            _current = this;
            _hook = PInvoke.SetWindowsHookEx(
                WINDOWS_HOOK_ID.WH_KEYBOARD_LL,
                &OnKeyboard,
                PInvoke.GetModuleHandle((PCWSTR)null),
                0
            );
        }
    }

    public void Stop()
    {
        if (!_hook.IsNull)
        {
            PInvoke.UnhookWindowsHookEx(_hook);
            _hook = default;
            _current = null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT OnKeyboard(int code, WPARAM message, LPARAM data)
    {
        var isPress = code == 0 && (uint)message.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
        return isPress && _current?.Take((ushort)((KBDLLHOOKSTRUCT*)data.Value)->vkCode) == true
            ? (LRESULT)1
            : PInvoke.CallNextHookEx(default, code, message, data);
    }

    private static KeyModifiers GetModifiers()
    {
        var modifiers = KeyModifiers.None;
        AddIf(KeyModifiers.Alt, VIRTUAL_KEY.VK_MENU);
        AddIf(KeyModifiers.Control, VIRTUAL_KEY.VK_CONTROL);
        AddIf(KeyModifiers.Shift, VIRTUAL_KEY.VK_SHIFT);
        AddIf(KeyModifiers.Windows, VIRTUAL_KEY.VK_LWIN);
        AddIf(KeyModifiers.Windows, VIRTUAL_KEY.VK_RWIN);
        return modifiers;

        void AddIf(KeyModifiers modifier, VIRTUAL_KEY key)
        {
            if (PInvoke.GetAsyncKeyState((int)key) < 0)
            {
                modifiers |= modifier;
            }
        }
    }

    /// <returns>Whether to keep the key from everyone else.</returns>
    private bool Take(ushort key)
    {
        var keys = new KeyChord(GetModifiers(), key);
        var isCancel = keys == new KeyChord(KeyModifiers.None, (ushort)VIRTUAL_KEY.VK_ESCAPE);
        if (!isCancel && !keys.IsUsable)
        {
            return false;
        }

        if (keys.Modifiers.HasFlag(KeyModifiers.Windows))
        {
            // Windows must see some key go by, or letting go of Win opens Start. This one does nothing.
            const byte unassigned = 0xe8;
            PInvoke.keybd_event(unassigned, 0, KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP, 0);
        }

        // Later: a hook has to return quickly.
        _dispatcher.TryEnqueue(() => Recorded?.Invoke(isCancel ? null : keys));
        return true;
    }
}
