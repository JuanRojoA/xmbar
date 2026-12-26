using System.Runtime.InteropServices;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>Message-only window that takes commands from the tray process.</summary>
sealed unsafe class TrayLink
{
    static TrayLink? _current;
    readonly nint _tray;

    public event Action<PointInt32>? Toggle;
    public event Action? Quit;

    public TrayLink(nint tray)
    {
        _tray = tray;
        _current = this;
    }

    /// <summary>Tells the tray we can take commands.</summary>
    public void Open()
    {
        var inst = Native.GetModuleHandle(0);
        fixed (char* cls = "xmbar.flyout")
        {
            var wc = new Native.WNDCLASSEX { cbSize = sizeof(Native.WNDCLASSEX), lpfnWndProc = &WndProc, hInstance = inst, lpszClassName = cls };
            Native.RegisterClassEx(wc);
        }
        var hwnd = Native.CreateWindowEx(0, "xmbar.flyout", "", 0, 0, 0, 0, 0, -3 /* HWND_MESSAGE */, 0, inst, 0);
        Native.PostMessage(_tray, Ipc.Ready, hwnd, 0);
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case Ipc.Toggle:
                _current?.Toggle?.Invoke(new PointInt32((short)(lParam & 0xffff), (short)((lParam >> 16) & 0xffff)));
                return 0;
            case Ipc.Quit:
                _current?.Quit?.Invoke();
                return 0;
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Hands the settings to the tray, for the next process to open with.</summary>
    public void Save(HeadsetState s)
    {
        if (s.NoiseControl is not { } nc) return;
        Ipc.SendState(_tray, string.Join(',', (int)nc.Mode, nc.AmbientLevel, Bit(nc.FocusOnVoice), s.Equalizer?.Preset ?? -1, Bit(s.Dsee == true), Bit(s.SpeakToChat == true)));
        static int Bit(bool b) => b ? 1 : 0;
    }

    public static HeadsetState? Load(string? text)
    {
        var v = text?.Split(',').Select(p => int.TryParse(p, out var n) ? n : -1).ToArray();
        if (v is not { Length: 6 } || v[0] is < 0 or > 2) return null;
        return new HeadsetState
        {
            NoiseControl = new NoiseControl((NoiseMode)v[0], v[1], v[2] == 1),
            Equalizer = v[3] < 0 ? null : new Equalizer(v[3], []),
            Dsee = v[4] == 1,
            SpeakToChat = v[5] == 1,
        };
    }
}
