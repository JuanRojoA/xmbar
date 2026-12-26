using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;

namespace Xmbar.App.Interop;

internal static unsafe class WindowExtensions
{
    extension(Window window)
    {
        public HWND Handle => (HWND)Win32Interop.GetWindowFromWindowId(window.AppWindow.Id);

        /// <summary>Pixels per unit of XAML, on the screen the window is on.</summary>
        public double Scale => PInvoke.GetDpiForWindow(window.Handle) / 96.0;

        /// <summary>
        /// Activates the window. On its own, Activate loses to Windows' foreground lock; what someone
        /// clicked passed the right to the foreground on to this process, and this claims it.
        /// </summary>
        public void BringToFront()
        {
            window.Activate();
            PInvoke.SetForegroundWindow(window.Handle);
        }

        /// <summary>Makes it a panel above everything else: no title bar, taskbar button or resizing.</summary>
        public void MakePanel(bool hasBorder)
        {
            var presenter = OverlappedPresenter.Create();
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            presenter.SetBorderAndTitleBar(hasBorder, hasTitleBar: false);
            window.AppWindow.SetPresenter(presenter);
            window.AppWindow.IsShownInSwitchers = false;
        }

        public void SetFrameAttribute(DWMWINDOWATTRIBUTE attribute, int value) =>
            PInvoke.DwmSetWindowAttribute(window.Handle, attribute, &value, sizeof(int));
    }
}
