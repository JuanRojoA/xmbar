using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xmbar.App.Interop;

/// <summary>Says when another window comes to the foreground.</summary>
/// <param name="window">Ours; the menus and lists it opens don't count as others.</param>
internal sealed unsafe class ForegroundWatch(HWND window, Action lost)
{
    private static ForegroundWatch? _current; // the one that's on; there's one flyout
    private HWINEVENTHOOK _hook;

    public void Start()
    {
        if (_hook.IsNull)
        {
            _current = this;
            _hook = PInvoke.SetWinEventHook(
                PInvoke.EVENT_SYSTEM_FOREGROUND,
                PInvoke.EVENT_SYSTEM_FOREGROUND,
                HMODULE.Null,
                &OnForegroundChanged,
                0,
                0,
                PInvoke.WINEVENT_OUTOFCONTEXT
            );
        }
    }

    public void Stop()
    {
        PInvoke.UnhookWinEvent(_hook);
        _hook = default;
        _current = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnForegroundChanged(
        HWINEVENTHOOK hook,
        uint @event,
        HWND foreground,
        int objectId,
        int childId,
        uint thread,
        uint time
    ) => _current?.OnForegroundChanged(foreground);

    private void OnForegroundChanged(HWND foreground)
    {
        if (PInvoke.GetAncestor(foreground, GET_ANCESTOR_FLAGS.GA_ROOTOWNER) != window)
        {
            lost();
        }
    }
}
