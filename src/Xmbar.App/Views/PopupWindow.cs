using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;
using Xmbar.App.Animation;
using Xmbar.App.Interop;

namespace Xmbar.App.Views;

/// <param name="GapBelow">To the taskbar. Like the other sizes, in XAML units.</param>
/// <param name="Time">How long it stays.</param>
/// <param name="IsClickThrough">Whether clicks reach what's behind it.</param>
internal sealed record PopupLayout(int Width, int Height, int GapBelow, TimeSpan Time, bool IsClickThrough = false);

/// <summary>A small notice at the bottom centre of the screen that never takes focus and leaves on its own.</summary>
public partial class PopupWindow : Window
{
    private readonly DispatcherQueueTimer _hide;
    private PopupLayout _layout = null!;
    private Entrance _entrance = null!;

    public PopupWindow()
    {
        _hide = DispatcherQueue.CreateTimer();
        _hide.IsRepeating = false;
        _hide.Tick += (_, _) => Hide();
    }

    /// <summary>Call it once, after InitializeComponent.</summary>
    private protected void SetUp(PopupLayout layout)
    {
        _layout = layout;
        _hide.Interval = layout.Time;
        _entrance = new Entrance(
            Content,
            distance: 10,
            slide: TimeSpan.FromMilliseconds(240),
            fade: TimeSpan.FromMilliseconds(160)
        );

        SystemBackdrop = new ActiveAcrylic();
        // No border: its invisible resize margin sometimes showed after moving to another screen.
        this.MakePanel(hasBorder: false);
        AddStyles(
            layout.IsClickThrough
                ? WINDOW_EX_STYLE.WS_EX_NOACTIVATE | WINDOW_EX_STYLE.WS_EX_TRANSPARENT | WINDOW_EX_STYLE.WS_EX_LAYERED
                : WINDOW_EX_STYLE.WS_EX_NOACTIVATE
        );
        RemoveFrame();
        // Windows still draws the usual rounded corners, border and shadow.
        this.SetFrameAttribute(
            DWMWINDOWATTRIBUTE.DWMWA_WINDOW_CORNER_PREFERENCE,
            (int)DWM_WINDOW_CORNER_PREFERENCE.DWMWCP_ROUND
        );
    }

    /// <summary>Shows it for its time, starting over if it's already up.</summary>
    /// <param name="stays">Leaves it up until the next call.</param>
    protected void Appear(bool stays)
    {
        _hide.Stop();
        if (!stays)
        {
            _hide.Start();
        }

        if (!AppWindow.IsVisible)
        {
            Place();
            AppWindow.Show(activateWindow: false);
            _entrance.Play();
        }
    }

    protected void Hide()
    {
        _hide.Stop();
        AppWindow.Hide();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProcedure(
        HWND window,
        uint message,
        WPARAM wParam,
        LPARAM lParam,
        nuint id,
        nuint data
    )
    {
        var isFrameSize = message == PInvoke.WM_NCCALCSIZE && wParam.Value != 0;
        return isFrameSize ? default : PInvoke.DefSubclassProc(window, message, wParam, lParam);
    }

    private void AddStyles(WINDOW_EX_STYLE styles) =>
        PInvoke.SetWindowLongPtr(
            this.Handle,
            WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
            PInvoke.GetWindowLongPtr(this.Handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE) | (nint)styles
        );

    /// <summary>Even without a border there's a thin dialog frame; this makes the content the whole window.</summary>
    private unsafe void RemoveFrame()
    {
        PInvoke.SetWindowSubclass(this.Handle, &WindowProcedure, 1, 0);
        PInvoke.SetWindowPos(
            this.Handle,
            default,
            0,
            0,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED
                | SET_WINDOW_POS_FLAGS.SWP_NOMOVE
                | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
                | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
        );
    }

    /// <summary>On the screen being worked on.</summary>
    private void Place()
    {
        var foreground = Win32Interop.GetWindowIdFromWindow(PInvoke.GetForegroundWindow());
        var area = DisplayArea.GetFromWindowId(foreground, DisplayAreaFallback.Primary).WorkArea;
        // There first: the scale is that screen's.
        AppWindow.Move(new PointInt32(area.X + area.Width / 2, area.Y + area.Height / 2));
        var scale = this.Scale;
        var width = (int)(_layout.Width * scale);
        var height = (int)(_layout.Height * scale);
        var gap = (int)(_layout.GapBelow * scale);
        AppWindow.MoveAndResize(
            new RectInt32(area.X + (area.Width - width) / 2, area.Y + area.Height - gap - height, width, height)
        );
    }
}
