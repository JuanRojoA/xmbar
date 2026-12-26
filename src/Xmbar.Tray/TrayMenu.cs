using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xmbar.Tray;

/// <summary>The icon's right-click menu.</summary>
internal static unsafe class TrayMenu
{
    public enum Command : uint
    {
        None,
        StartWithWindows,
        Shortcut,
        Quit,
    }

    /// <summary>Shows it at the pointer and waits for a choice.</summary>
    public static Command Show(HWND window, bool startsWithWindows)
    {
        var menu = PInvoke.CreatePopupMenu();
        Add(Command.StartWithWindows, "Start with Windows", startsWithWindows ? MENU_ITEM_FLAGS.MF_CHECKED : 0);
        Add(Command.Shortcut, "Shortcut…");
        PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default);
        Add(Command.Quit, "Quit");

        PInvoke.GetCursorPos(out var pointer);
        // Without these two calls the menu stays up after a click elsewhere, as documented for TrackPopupMenu.
        PInvoke.SetForegroundWindow(window);
        const TRACK_POPUP_MENU_FLAGS flags =
            TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD
            | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON
            | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN;
        var chosen = PInvoke.TrackPopupMenuEx(menu, (uint)flags, pointer.X, pointer.Y, window, null);
        PInvoke.PostMessage(window, PInvoke.WM_NULL, 0, 0);
        PInvoke.DestroyMenu(menu);
        return (Command)chosen.Value;

        void Add(Command command, string text, MENU_ITEM_FLAGS flags = 0)
        {
            fixed (char* label = text)
            {
                PInvoke.AppendMenu(menu, flags, (nuint)command, label);
            }
        }
    }
}
