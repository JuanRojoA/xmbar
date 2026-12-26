using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>Notification-area icon on a hidden message window (Shell_NotifyIcon v4).</summary>
sealed class TrayIcon : IDisposable
{
    const int CallbackMessage = Native.WM_APP + 1;
    const int CmdAutostart = 1, CmdExit = 2;

    readonly Native.WndProc _wndProc; // kept alive for the native side
    readonly IntPtr _hwnd;
    readonly uint _taskbarCreated;
    IntPtr _hicon;
    string _tip = "WH-1000XM6";
    bool _dim = true;

    /// <summary>Raised with the icon's screen position (physical pixels).</summary>
    public event Action<Windows.Graphics.PointInt32>? Clicked;
    public event Action? ExitRequested;

    public TrayIcon()
    {
        _wndProc = WndProc;
        var wc = new Native.WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<Native.WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = Native.GetModuleHandle(null),
            lpszClassName = "xmbar.tray",
        };
        Native.RegisterClassEx(ref wc);
        _hwnd = Native.CreateWindowEx(0, wc.lpszClassName, "xmbar", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
        _taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        Add();
    }

    public void Update(LinkStatus status, string? name, Battery? battery)
    {
        var device = name ?? "WH-1000XM6";
        _tip = status switch
        {
            // Idle and Connecting mean the headset is on this PC; the link only opens with the flyout.
            LinkStatus.Searching => $"{device}\nDisconnected",
            _ when battery is { } b => $"{device}\n{b.Level}% battery{(b.Charging ? ", charging" : "")}",
            _ => device,
        };
        _dim = status == LinkStatus.Searching;
        Modify();
    }

    void Add()
    {
        RenderIcon();
        var data = Data(Native.NIF_MESSAGE | Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        Native.Shell_NotifyIcon(Native.NIM_ADD, ref data);
        data.uVersionOrTimeout = Native.NOTIFYICON_VERSION_4;
        Native.Shell_NotifyIcon(Native.NIM_SETVERSION, ref data);
    }

    void Modify()
    {
        RenderIcon();
        var data = Data(Native.NIF_ICON | Native.NIF_TIP | Native.NIF_SHOWTIP);
        Native.Shell_NotifyIcon(Native.NIM_MODIFY, ref data);
    }

    Native.NOTIFYICONDATA Data(uint flags) => new()
    {
        cbSize = Marshal.SizeOf<Native.NOTIFYICONDATA>(),
        hWnd = _hwnd,
        uID = 1,
        uFlags = flags,
        uCallbackMessage = CallbackMessage,
        hIcon = _hicon,
        szTip = _tip,
    };

    /// <summary>Headphone glyph from Segoe Fluent Icons, in the taskbar's foreground colour.</summary>
    void RenderIcon()
    {
        var dpi = Native.GetDpiForWindow(_hwnd);
        var size = Native.GetSystemMetricsForDpi(Native.SM_CXSMICON, dpi == 0 ? 96 : dpi);
        var light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0) is 1;
        var alpha = _dim ? 110 : 255;
        var colour = light ? Color.FromArgb(alpha, 28, 28, 30) : Color.FromArgb(alpha, 245, 245, 247);

        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using var font = new Font("Segoe Fluent Icons", size * 0.78f, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(colour);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("\uE7F6", font, brush, new RectangleF(0, 0, size, size + size * 0.06f), format);
        }
        var old = _hicon;
        _hicon = bmp.GetHicon();
        if (old != IntPtr.Zero) Native.DestroyIcon(old);
    }

    IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == CallbackMessage)
        {
            switch ((int)(lParam.ToInt64() & 0xffff))
            {
                case Native.NIN_SELECT:
                case Native.NIN_KEYSELECT:
                    // v4: wParam carries the icon's anchor point.
                    var w = wParam.ToInt64();
                    Clicked?.Invoke(new Windows.Graphics.PointInt32((short)(w & 0xffff), (short)((w >> 16) & 0xffff)));
                    break;
                case Native.WM_CONTEXTMENU:
                    ShowMenu();
                    break;
            }
            return IntPtr.Zero;
        }
        if (msg == _taskbarCreated)
        {
            Add(); // Explorer restarted
            return IntPtr.Zero;
        }
        if (msg == Native.WM_SETTINGCHANGE || msg == Native.WM_DPICHANGED)
        {
            Modify(); // light/dark taskbar or DPI change
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    void ShowMenu()
    {
        var menu = Native.CreatePopupMenu();
        Native.AppendMenu(menu, Autostart.Enabled ? Native.MF_CHECKED : 0, CmdAutostart, "Start with Windows");
        Native.AppendMenu(menu, Native.MF_SEPARATOR, 0, null);
        Native.AppendMenu(menu, 0, CmdExit, "Quit");
        Native.GetCursorPos(out var pt);
        Native.SetForegroundWindow(_hwnd);
        var cmd = Native.TrackPopupMenuEx(menu, Native.TPM_RETURNCMD | Native.TPM_RIGHTBUTTON | Native.TPM_BOTTOMALIGN, pt.X, pt.Y, _hwnd, IntPtr.Zero);
        Native.PostMessage(_hwnd, 0, IntPtr.Zero, IntPtr.Zero);
        Native.DestroyMenu(menu);
        switch (cmd)
        {
            case CmdAutostart: Autostart.Enabled = !Autostart.Enabled; break;
            case CmdExit: ExitRequested?.Invoke(); break;
        }
    }

    public void Dispose()
    {
        var data = Data(0);
        Native.Shell_NotifyIcon(Native.NIM_DELETE, ref data);
        if (_hicon != IntPtr.Zero) Native.DestroyIcon(_hicon);
        Native.DestroyWindow(_hwnd);
    }
}

static class Autostart
{
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "xmbar";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(Key);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
    }
}
