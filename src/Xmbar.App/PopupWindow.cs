using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Xmbar.App;

/// <summary>A small notice at the bottom centre of the screen that never takes focus and leaves on its own.</summary>
public partial class PopupWindow : Window
{
    int _width, _height, _above;
    DispatcherQueueTimer? _hide;

    public event Action? Hidden;

    protected bool IsShown { get; private set; }

    nint Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    /// <param name="above">Gap to the taskbar. Sizes are in DIPs.</param>
    /// <param name="clickThrough">Clicks reach what's behind.</param>
    protected void Setup(int width, int height, int above, bool clickThrough, double seconds)
    {
        (_width, _height, _above) = (width, height, above);
        SystemBackdrop = new ActiveAcrylic();
        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        // No frame: its invisible resize margin sometimes showed after moving to another screen.
        presenter.SetBorderAndTitleBar(false, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;

        const int GWL_EXSTYLE = -20;
        const nint NoActivate = 0x08000000, Transparent = 0x20, Layered = 0x80000;
        Native.SetWindowLongPtr(Hwnd, GWL_EXSTYLE, Native.GetWindowLongPtr(Hwnd, GWL_EXSTYLE) | NoActivate | (clickThrough ? Transparent | Layered : 0));
        unsafe { Native.SetWindowSubclass(Hwnd, &WndProc, 1, 0); }
        Native.SetWindowPos(Hwnd, 0, 0, 0, 0, 0, 0x37 /* recalculate the frame, nothing else */);

        // Windows still draws the usual rounded corners, border and shadow.
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
        Native.DwmSetWindowAttribute(Hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND, 4);

        _hide = DispatcherQueue.CreateTimer();
        _hide.Interval = TimeSpan.FromSeconds(seconds);
        _hide.IsRepeating = false;
        _hide.Tick += (_, _) => Hide();
    }

    // The presenter still leaves a thin dialog frame; make the content the whole window.
    [UnmanagedCallersOnly]
    static nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam, nuint id, nuint data)
    {
        const uint WM_NCCALCSIZE = 0x0083;
        return msg == WM_NCCALCSIZE && wParam != 0 ? 0 : Native.DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    /// <summary>Shows it, or keeps it up, for its time; true if it wasn't showing. <paramref name="stay"/> keeps it until the next call.</summary>
    protected bool Appear(bool stay)
    {
        _hide!.Stop();
        if (!stay) _hide.Start();
        if (IsShown) return false;
        IsShown = true;
        Place();
        AppWindow.Show(false);
        return true;
    }

    void Place()
    {
        // The screen being worked on; two passes, as moving across screens can change the scale.
        var foreground = Win32Interop.GetWindowIdFromWindow(Native.GetForegroundWindow());
        var work = DisplayArea.GetFromWindowId(foreground, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(work.X + work.Width / 2, work.Y + work.Height / 2));
        var scale = Native.GetDpiForWindow(Hwnd) / 96.0;
        int w = (int)(_width * scale), h = (int)(_height * scale);
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + work.Height - (int)(_above * scale) - h, w, h));
    }

    protected void Hide()
    {
        if (!IsShown) return;
        IsShown = false;
        _hide!.Stop();
        AppWindow.Hide();
        Hidden?.Invoke();
    }
}