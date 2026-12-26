using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Xmbar.Tray;

/// <summary>The icon in the notification area. Bothers the shell only when something changed.</summary>
internal sealed unsafe class TrayIcon(HWND window) : IDisposable
{
    /// <summary>Sent to the window about the icon: what happened is in lParam's low word, where in wParam.</summary>
    public const uint Message = PInvoke.WM_APP + 1;

    public const uint SelectedWithKeyboard = PInvoke.NIN_SELECT | PInvoke.NINF_KEY;

    private const uint Id = 1;
    private const uint Version = 4; // NOTIFYICON_VERSION_4
    private const int DefaultDpi = 96;
    private const NOTIFY_ICON_DATA_FLAGS Contents =
        NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP;

    private string _text = "";
    private int? _level;
    private bool _isDimmed = true;
    private HICON _icon;
    private HeadphonesIcon? _drawn;

    /// <param name="level">The battery; null, when not known, shows as full.</param>
    public void Update(string text, bool isConnected, int? level)
    {
        if (text == _text && isConnected != _isDimmed && level == _level && _drawn == Wanted())
        {
            return;
        }

        (_text, _isDimmed, _level) = (text, !isConnected, level);
        Send(NOTIFY_ICON_MESSAGE.NIM_MODIFY, Contents);
    }

    public void Add()
    {
        Send(NOTIFY_ICON_MESSAGE.NIM_ADD, Contents | NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE);
        Send(NOTIFY_ICON_MESSAGE.NIM_SETVERSION);
    }

    /// <summary>After the theme or the scale changed.</summary>
    public void Redraw() => Update(_text, !_isDimmed, _level);

    public bool Contains(System.Drawing.Point point)
    {
        var icon = new NOTIFYICONIDENTIFIER
        {
            cbSize = (uint)sizeof(NOTIFYICONIDENTIFIER),
            hWnd = window,
            uID = Id,
        };
        return PInvoke.Shell_NotifyIconGetRect(icon, out var area).Succeeded
            && point.X >= area.left
            && point.X < area.right
            && point.Y >= area.top
            && point.Y < area.bottom;
    }

    public void Dispose()
    {
        Send(NOTIFY_ICON_MESSAGE.NIM_DELETE);
        PInvoke.DestroyIcon(_icon);
    }

    private static bool IsTaskbarLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(
            @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
        );
        return key?.GetValue("SystemUsesLightTheme") is 1;
    }

    private HeadphonesIcon Wanted()
    {
        var dpi = PInvoke.GetDpiForWindow(window) is > 0 and var known ? known : DefaultDpi;
        var size = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi);
        return new HeadphonesIcon(size, IsTaskbarLight(), _isDimmed ? null : _level ?? 100);
    }

    private void Send(NOTIFY_ICON_MESSAGE message, NOTIFY_ICON_DATA_FLAGS flags = 0)
    {
        if (flags.HasFlag(NOTIFY_ICON_DATA_FLAGS.NIF_ICON))
        {
            Draw();
        }

        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = Id,
            uFlags = flags,
            uCallbackMessage = Message,
            hIcon = _icon,
            szTip = _text,
        };
        data.Anonymous.uVersion = Version;
        PInvoke.Shell_NotifyIcon(message, data);
    }

    private void Draw()
    {
        var wanted = Wanted();
        if (_drawn == wanted)
        {
            return;
        }

        var old = _icon;
        (_icon, _drawn) = (wanted.Create(), wanted);
        PInvoke.DestroyIcon(old);
    }
}
