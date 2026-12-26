using System.Runtime.InteropServices;

namespace Xmbar.App;

static unsafe partial class Native
{
    public delegate void WinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    public const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, GA_ROOTOWNER = 3;

    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] public static partial uint GetDpiForWindow(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetAncestor(nint hwnd, uint flags);
    [LibraryImport("user32")] public static partial nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint tid, uint flags);
    [LibraryImport("user32")] public static partial int UnhookWinEvent(nint hook);

    [StructLayout(LayoutKind.Sequential)]
    public struct WNDCLASSEX
    {
        public int cbSize;
        public uint style;
        public delegate* unmanaged<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        public char* lpszMenuName, lpszClassName;
        public nint hIconSm;
    }
    [LibraryImport("user32", EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClassEx(in WNDCLASSEX wc);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "PostMessageW")] public static partial int PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(nint name);
}
