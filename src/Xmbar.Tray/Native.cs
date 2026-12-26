using System.Runtime.InteropServices;

namespace Xmbar.Tray;

static unsafe partial class Native
{
    public const uint WM_APP = 0x8000, WM_CONTEXTMENU = 0x007B, WM_SETTINGCHANGE = 0x001A, WM_DPICHANGED = 0x02E0,
        WM_TIMER = 0x0113, WM_MOUSEMOVE = 0x0200, WM_MBUTTONUP = 0x0208, WM_HOTKEY = 0x0312, NIN_SELECT = 0x0400, NIN_KEYSELECT = 0x0401;
    public const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x01, NIF_ICON = 0x02, NIF_TIP = 0x04, NIF_SHOWTIP = 0x80;
    public const uint MF_CHECKED = 0x08, MF_SEPARATOR = 0x800;
    public const uint TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x02, TPM_BOTTOMALIGN = 0x20;
    public const int SM_CXSMICON = 49;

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

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONDATA
    {
        public int cbSize;
        public nint hWnd;
        public uint uID, uFlags, uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[128];
        public uint dwState, dwStateMask;
        public fixed char szInfo[256];
        public uint uVersionOrTimeout;
        public fixed char szInfoTitle[64];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct NOTIFYICONIDENTIFIER { public int cbSize; public nint hWnd; public uint uID; public Guid guidItem; }

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public POINT pt; public uint priv; }

    [LibraryImport("user32", EntryPoint = "RegisterClassExW")] public static partial ushort RegisterClassEx(in WNDCLASSEX wc);
    [LibraryImport("user32", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32", EntryPoint = "DefWindowProcW")] public static partial nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "GetMessageW")] public static partial int GetMessage(out MSG msg, nint hwnd, uint min, uint max);
    [LibraryImport("user32", EntryPoint = "DispatchMessageW")] public static partial nint DispatchMessage(in MSG msg);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32", EntryPoint = "PostMessageW")] public static partial int PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [LibraryImport("user32", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)] public static partial uint RegisterWindowMessage(string name);
    [LibraryImport("user32")] public static partial nuint SetTimer(nint hwnd, nuint id, uint ms, nint proc);
    [LibraryImport("user32")] public static partial nuint SetCoalescableTimer(nint hwnd, nuint id, uint ms, nint proc, uint tolerance);
    [LibraryImport("user32")] public static partial int KillTimer(nint hwnd, nuint id);
    [LibraryImport("user32")] public static partial int RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [LibraryImport("user32")] public static partial int UnregisterHotKey(nint hwnd, int id);
    [LibraryImport("user32")] public static partial uint GetDpiForWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int GetSystemMetricsForDpi(int index, uint dpi);
    [LibraryImport("user32")] public static partial int GetCursorPos(out POINT pt);
    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint hwnd);
    [LibraryImport("user32")] public static partial int AllowSetForegroundWindow(uint pid);
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32")] public static partial int DestroyMenu(nint menu);
    [LibraryImport("user32", EntryPoint = "AppendMenuW", StringMarshalling = StringMarshalling.Utf16)] public static partial int AppendMenu(nint menu, uint flags, nint id, string? text);
    [LibraryImport("user32")] public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint tpm);
    [LibraryImport("user32")] public static partial nint CreateIconIndirect(in ICONINFO info);
    [LibraryImport("user32")] public static partial int DestroyIcon(nint icon);
    [LibraryImport("shell32", EntryPoint = "Shell_NotifyIconW")] public static partial int Shell_NotifyIcon(uint msg, ref NOTIFYICONDATA data);
    [LibraryImport("shell32")] public static partial int Shell_NotifyIconGetRect(in NOTIFYICONIDENTIFIER id, out RECT rect);

    // Icon rendering
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public int fIcon, xHotspot, yHotspot; public nint hbmMask, hbmColor; }
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant, colors;
    }
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, in BITMAPINFO info, uint usage, out uint* bits, nint section, uint offset);
    [LibraryImport("gdi32")] public static partial nint CreateBitmap(int w, int h, uint planes, uint bpp, nint bits);
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint obj);

    // Registry
    public static readonly nint HKCU = unchecked((int)0x80000001);
    [LibraryImport("advapi32", EntryPoint = "RegGetValueW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegGetValue(nint key, string sub, string value, uint flags, nint type, void* data, ref int size);
    [LibraryImport("advapi32", EntryPoint = "RegSetKeyValueW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegSetKeyValue(nint key, string sub, string value, uint type, string data, int size);
    [LibraryImport("advapi32", EntryPoint = "RegDeleteKeyValueW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegDeleteKeyValue(nint key, string sub, string value);

    // Processes
    [StructLayout(LayoutKind.Sequential)]
    public struct STARTUPINFO
    {
        public int cb;
        public nint reserved, desktop, title;
        public int x, y, w, h, cx, cy, fill, flags;
        public short show, cbReserved2;
        public nint reserved2, stdin, stdout, stderr;
    }
    [StructLayout(LayoutKind.Sequential)] public struct PROCESS_INFORMATION { public nint Process, Thread; public uint Pid, Tid; }
    [LibraryImport("kernel32", EntryPoint = "CreateProcessW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int CreateProcess(string app, char* cmd, nint pa, nint ta, int inherit, uint flags, nint env, string? dir, in STARTUPINFO si, out PROCESS_INFORMATION pi);
    [LibraryImport("kernel32")] public static partial int CloseHandle(nint h);

    // Files
    public const uint FILE_APPEND_DATA = 0x4, FILE_SHARE_ALL = 0x7, OPEN_ALWAYS = 4;
    [LibraryImport("kernel32", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16)] public static partial int CreateDirectory(string path, nint security);
    [LibraryImport("kernel32", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFile(string path, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32")] public static partial int WriteFile(nint file, byte* data, int size, out int written, nint overlapped);

    [LibraryImport("kernel32")] public static partial uint WaitForSingleObject(nint h, uint ms);
    [LibraryImport("kernel32", EntryPoint = "CreateMutexW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial nint CreateMutex(nint attr, int owner, string name);
    [LibraryImport("kernel32", EntryPoint = "GetModuleHandleW")] public static partial nint GetModuleHandle(nint name);

    // Bluetooth
    [StructLayout(LayoutKind.Sequential)]
    public struct BLUETOOTH_DEVICE_INFO
    {
        public int dwSize;
        public ulong Address;
        public uint ClassOfDevice;
        public int Connected, Remembered, Authenticated;
        public fixed ushort Times[16];
        public fixed char Name[248];
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct BLUETOOTH_DEVICE_SEARCH_PARAMS
    {
        public int dwSize, Authenticated, Remembered, Unknown, Connected, IssueInquiry;
        public byte Timeout;
        public nint Radio;
    }
    [LibraryImport("bthprops.cpl")] public static partial nint BluetoothFindFirstDevice(in BLUETOOTH_DEVICE_SEARCH_PARAMS p, ref BLUETOOTH_DEVICE_INFO info);
    [LibraryImport("bthprops.cpl")] public static partial int BluetoothFindNextDevice(nint find, ref BLUETOOTH_DEVICE_INFO info);
    [LibraryImport("bthprops.cpl")] public static partial int BluetoothFindDeviceClose(nint find);

    // COM, for audio endpoint events
    [LibraryImport("ole32")] public static partial int CoInitializeEx(nint reserved, uint mode);
    [LibraryImport("ole32")] public static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint obj);

    // Device properties
    [StructLayout(LayoutKind.Sequential)] public struct DEVPROPKEY { public Guid fmtid; public uint pid; }
    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_ID_List_SizeW", StringMarshalling = StringMarshalling.Utf16)] public static partial int CM_Get_Device_ID_List_Size(out int len, string filter, uint flags);
    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_Device_ID_ListW", StringMarshalling = StringMarshalling.Utf16)] public static partial int CM_Get_Device_ID_List(string filter, char* buffer, int len, uint flags);
    [LibraryImport("cfgmgr32", EntryPoint = "CM_Locate_DevNodeW", StringMarshalling = StringMarshalling.Utf16)] public static partial int CM_Locate_DevNode(out uint node, string id, uint flags);
    [LibraryImport("cfgmgr32", EntryPoint = "CM_Get_DevNode_PropertyW")] public static partial int CM_Get_DevNode_Property(uint node, in DEVPROPKEY key, out uint type, byte* buffer, ref int size, uint flags);
}
