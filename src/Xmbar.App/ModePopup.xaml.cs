using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>
/// Confirms a noise-mode change made with the shortcut, bottom centre like the volume popup.
/// Never takes focus or clicks.
/// </summary>
public sealed partial class ModePopup : Window
{
    const int PopupWidth = 232, PopupHeight = 48, Margin = 12;

    readonly HeadsetService _service;
    readonly DispatcherQueueTimer _hide;
    bool _visible, _running;
    int _presses;

    public event Action? Hidden;

    public ModePopup(HeadsetService service)
    {
        _service = service;
        InitializeComponent();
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
        Native.SetWindowLongPtr(Hwnd, GWL_EXSTYLE, Native.GetWindowLongPtr(Hwnd, GWL_EXSTYLE) | NoActivate | Transparent | Layered);
        unsafe { Native.SetWindowSubclass(Hwnd, &WndProc, 1, 0); }
        Native.SetWindowPos(Hwnd, 0, 0, 0, 0, 0, 0x37 /* recalculate the frame, nothing else */);

        // Windows still draws the usual rounded corners, border and shadow.
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
        Native.DwmSetWindowAttribute(Hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND, 4);

        _hide = DispatcherQueue.CreateTimer();
        _hide.Interval = TimeSpan.FromMilliseconds(1600);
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

    nint Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    /// <summary>Moves to the next of the chosen modes. Presses during a change add up.</summary>
    public async void Cycle(uint modes)
    {
        _presses++;
        if (_running) return;
        _running = true;
        _service.Hold(true);
        _service.Changed += OnServiceChanged;
        if (_service.Status != LinkStatus.Connected) Show(_service.DeviceName ?? "WH-1000XM6", busy: true);
        try
        {
            while (_presses > 0)
            {
                NoiseMode? result = null;
                var ok = await _service.RunAsync(async h =>
                {
                    // The buttons or the phone may have changed the mode since we last looked.
                    var current = (await h.GetNoiseControlAsync()).Mode;
                    var next = current;
                    for (; _presses > 0; _presses--) next = Next(next, modes);
                    if (next != current) await h.SetNoiseModeAsync(next);
                    result = next;
                });
                if (ok && result is { } mode) Show(Describe(mode) + (_service.State.Worn == false ? ", not worn" : ""));
                else
                {
                    _presses = 0;
                    Show(Unavailable ?? "Couldn\u2019t change the mode");
                }
            }
        }
        finally
        {
            _running = false;
            _service.Changed -= OnServiceChanged;
            _service.Hold(false);
        }
    }

    // Say so as soon as it's known, not when the command gives up waiting for the link.
    void OnServiceChanged()
    {
        if (Unavailable is not null)
            DispatcherQueue.TryEnqueue(() => { if (_running && Unavailable is { } reason) Show(reason); });
    }

    string? Unavailable => _service.Status switch
    {
        LinkStatus.Searching => "Disconnected",
        LinkStatus.InUse => "In use by another device",
        _ => null,
    };

    /// <summary>ANC, Ambient, Off, ANC… skipping the modes left out.</summary>
    internal static NoiseMode Next(NoiseMode current, uint modes)
    {
        NoiseMode[] order = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];
        var at = Array.IndexOf(order, current);
        for (var i = 1; i <= order.Length; i++)
        {
            var candidate = order[(at + i) % order.Length];
            if ((modes & 1u << (int)candidate) != 0) return candidate;
        }
        return current;
    }

    static string Describe(NoiseMode mode) => mode switch
    {
        NoiseMode.NoiseCancelling => "ANC",
        NoiseMode.Ambient => "Ambient",
        _ => "Noise control off",
    };

    public void Demo(string text)
    {
        Show(text, busy: text == "busy");
        _hide.Stop();
    }

    void Show(string text, bool busy = false)
    {
        Label.Text = text;
        Ring.IsActive = busy;
        Ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Icon.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        _hide.Stop();
        if (!busy) _hide.Start();
        if (_visible) return;
        _visible = true;
        Place();
        AppWindow.Show(false);
        ShowStoryboard.Begin();
        if (!Tween.Enabled) ShowStoryboard.SkipToFill();
    }

    void Place()
    {
        // The screen being worked on; two passes, as moving across screens can change the scale.
        var foreground = Win32Interop.GetWindowIdFromWindow(Native.GetForegroundWindow());
        var work = DisplayArea.GetFromWindowId(foreground, DisplayAreaFallback.Primary).WorkArea;
        AppWindow.Move(new PointInt32(work.X + work.Width / 2, work.Y + work.Height / 2));
        var scale = Native.GetDpiForWindow(Hwnd) / 96.0;
        int w = (int)(PopupWidth * scale) + AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var chromeH = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        var h = (int)(PopupHeight * scale) + chromeH;
        AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + work.Height - (int)(Margin * scale) + chromeH - h, w, h));
    }

    void Hide()
    {
        if (!_visible) return;
        _visible = false;
        AppWindow.Hide();
        Hidden?.Invoke();
    }
}
