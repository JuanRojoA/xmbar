using System.Runtime.InteropServices;

namespace Xmbar.App;

static unsafe partial class Native
{
    public delegate void WinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    public const uint EVENT_SYSTEM_FOREGROUND = 3, WINEVENT_OUTOFCONTEXT = 0, GA_ROOTOWNER = 3;

    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] public static partial nint GetForegroundWindow();
    [LibraryImport("user32", EntryPoint = "GetWindowLongPtrW")] public static partial nint GetWindowLongPtr(nint hwnd, int index);
    [LibraryImport("user32", EntryPoint = "SetWindowLongPtrW")] public static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [LibraryImport("user32")] public static partial int GetKeyboardLayoutList(int count, nint* list);
    [LibraryImport("user32")] public static partial int ToUnicodeEx(uint vk, uint scan, byte* state, char* buffer, int size, uint flags, nint layout);
    [LibraryImport("user32", EntryPoint = "MapVirtualKeyW")] public static partial uint MapVirtualKey(uint code, uint type);
    [LibraryImport("user32", EntryPoint = "GetKeyNameTextW")] public static partial int GetKeyNameText(int lParam, char* buffer, int size);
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

    [LibraryImport("user32", EntryPoint = "SetWindowsHookExW")] public static partial nint SetWindowsHookEx(int id, delegate* unmanaged<int, nint, nint, nint> proc, nint module, uint thread);
    [LibraryImport("user32")] public static partial int UnhookWindowsHookEx(nint hook);
    [LibraryImport("user32")] public static partial nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [LibraryImport("user32")] public static partial short GetAsyncKeyState(int key);
    [LibraryImport("user32")] public static partial void keybd_event(byte key, byte scan, uint flags, nint extra);
    [LibraryImport("dwmapi")] public static partial int DwmSetWindowAttribute(nint hwnd, int attribute, in int value, int size);
    [LibraryImport("user32")] public static partial int SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [LibraryImport("comctl32")] public static partial int SetWindowSubclass(nint hwnd, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> proc, nuint id, nuint data);
    [LibraryImport("comctl32")] public static partial nint DefSubclassProc(nint hwnd, uint msg, nint wParam, nint lParam);
    public struct MARGINS { public int Left, Right, Top, Bottom; }
    [LibraryImport("dwmapi")] public static partial int DwmExtendFrameIntoClientArea(nint hwnd, in MARGINS margins);
}
