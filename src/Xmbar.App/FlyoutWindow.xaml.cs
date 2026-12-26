using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

public sealed partial class FlyoutWindow : Window
{
    const int Margin = 12;

    readonly HeadsetService _service;
    readonly HeadsetControls _controls;
    readonly Reveal _ambient;
    readonly Tween _height;
    DateTime _hiddenAt;
    static readonly bool Pinned = Environment.GetCommandLineArgs().Contains("--pin"); // screenshots
    bool _visible;

    public FlyoutWindow(HeadsetService service)
    {
        _service = service;
        InitializeComponent();
        _height = new(250, h => AppWindow.MoveAndResize(new RectInt32(_x, _bottom - (int)Math.Round(h), _width, (int)Math.Round(h))));
        _ambient = new(AmbientHost, 80); // two rows
        _controls = new HeadsetControls(service, DispatcherQueue, Refresh)
        {
            Modes = ModeGroup, Ambient = _ambient, Level = LevelSlider, LevelText = LevelText, Voice = VoiceSwitch,
            Equalizer = EqBox, Dsee = DseeSwitch, SpeakToChat = StcSwitch, Sources = SourceGroup, SourcesHost = SourceRow,
        }.Attach();
        // Root's height is its content's; the window follows it, animated, bottom edge fixed.
        Root.SizeChanged += (_, e) =>
        {
            if (_visible && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 0.5)
                SetBounds(e.NewSize.Height, animate: !_ambient.Running); // already moving with the options
        };

        SystemBackdrop = new DesktopAcrylicBackdrop();
        var presenter = OverlappedPresenter.Create();
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.IsAlwaysOnTop = true;
        presenter.SetBorderAndTitleBar(true, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        AppWindow.Title = "xmbar";
        // While the window grows, its content is a frame behind; have Mica there, close to the panel's color, not black.
        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_SYSTEMBACKDROP_TYPE = 38, DWMSBT_MAINWINDOW = 2;
        Native.DwmExtendFrameIntoClientArea(Hwnd, new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 });
        Native.DwmSetWindowAttribute(Hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, Root.ActualTheme == ElementTheme.Dark ? 1 : 0, 4);
        Native.DwmSetWindowAttribute(Hwnd, DWMWA_SYSTEMBACKDROP_TYPE, DWMSBT_MAINWINDOW, 4);

        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated && !Pinned) Hide();
        };
        AppWindow.Closing += (_, e) => { e.Cancel = true; Hide(); };

        Refresh();
    }

    PointInt32? _anchor;

    /// <param name="anchor">Tray icon position; null places it on the primary display.</param>
    public void Toggle(PointInt32? anchor)
    {
        _anchor = anchor;
        if (_visible) { Hide(); return; }
        // A tray click first deactivates the open flyout; don't reopen it on the same click.
        if ((DateTime.UtcNow - _hiddenAt).TotalMilliseconds < 300) return;
        Show();
    }

    public bool IsOpen => _visible;
    public event Action? Shown, Hidden;

    void Show()
    {
        _service.Hold(true);
        Shown?.Invoke();
        Refresh();
        PlaceAboveTaskbar();
        AppWindow.Show(true);
        Activate();
        // Activate() alone loses to the foreground lock (e.g. after autostart); the tray click
        // grants this process foreground rights, so claim them explicitly.
        Native.SetForegroundWindow(Hwnd);
        _visible = true;
        WatchForeground(true);
        ShowStoryboard.Begin();
        if (!Tween.Enabled) ShowStoryboard.SkipToFill();
        FocusMode();
    }

    /// <summary>Lets the arrow keys work at once; there's no focus ring until a key is pressed.</summary>
    void FocusMode() => ModeGroup.FocusSelected(FocusState.Pointer);

    void Hide()
    {
        if (!_visible) return;
        _visible = false;
        _hiddenAt = DateTime.UtcNow;
        WatchForeground(false);
        AppWindow.Hide();
        _service.Hold(false);
        Hidden?.Invoke();
    }

    IntPtr Hwnd => Win32Interop.GetWindowFromWindowId(AppWindow.Id);

    // Backstop for Deactivated: hide whenever another window takes the foreground, even if
    // this one never got activated (clicks on the desktop or taskbar included).
    IntPtr _fgHook;
    Native.WinEventProc? _fgProc;

    void WatchForeground(bool on)
    {
        if (on && _fgHook == IntPtr.Zero && !Pinned)
        {
            _fgProc ??= (_, _, hwnd, _, _, _, _) =>
            {
                if (_visible && hwnd != Hwnd && Native.GetAncestor(hwnd, Native.GA_ROOTOWNER) != Hwnd) Hide();
            };
            _fgHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero, _fgProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        }
        else if (!on && _fgHook != IntPtr.Zero)
        {
            Native.UnhookWinEvent(_fgHook);
            _fgHook = IntPtr.Zero;
        }
    }

    int _x, _bottom, _width;

    double Scale => Root.XamlRoot?.RasterizationScale is > 0 and var s
        ? s : Native.GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;

    void PlaceAboveTaskbar()
    {
        Root.Measure(new Windows.Foundation.Size(Root.Width, double.PositiveInfinity));
        SetBounds(Root.DesiredSize.Height, animate: false);
    }

    RectInt32 WorkArea() =>
        (_anchor is { } a ? DisplayArea.GetFromPoint(a, DisplayAreaFallback.Primary) : DisplayArea.Primary).WorkArea;

    /// <summary>Sizes the window to the content height (DIPs), visible edges <see cref="Margin"/> from the work area.</summary>
    void SetBounds(double contentHeight, bool animate)
    {
        var scale = Scale;
        var work = WorkArea();
        var margin = (int)(Margin * scale);
        // Frame the presenter keeps around the XAML area (invisible resize borders), in px.
        var chromeW = AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var chromeH = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        var w = (int)Math.Round(Root.Width * scale) + chromeW;
        var h = (int)Math.Round(contentHeight * scale) + chromeH;
        // Invisible frame: half of chromeW on each side, chromeH below.
        var x = work.X + work.Width - margin - (w - chromeW / 2);
        var bottom = work.Y + work.Height - margin + chromeH;

        (_x, _bottom, _width) = (x, bottom, w);
        _height.To(h, animate);
    }

    /// <summary>Re-reads the service state into the controls.</summary>
    public void Refresh()
    {
        var state = _service.State;
        var connected = _service.Status == LinkStatus.Connected;
        DeviceText.Text = _service.DeviceName ?? "WH-1000XM6";

        var connecting = _service.Status == LinkStatus.Connecting
            || (_service.Status == LinkStatus.Idle && _visible); // about to connect
        // Header right side: battery when connected, a ring while connecting, a word otherwise.
        var battery = connected ? state.Battery : null;
        BatteryPanel.Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;
        BatteryLevel.Show(battery, animate: _visible);
        WornText.Visibility = state.Worn == false ? Visibility.Visible : Visibility.Collapsed;
        ConnectingRing.IsActive = connecting;
        ConnectingRing.Visibility = connecting ? Visibility.Visible : Visibility.Collapsed;
        var inUse = _service.Status == LinkStatus.InUse;
        StatusText.Text = inUse ? "In use by another app" : "Disconnected";
        StatusPanel.Visibility = inUse || _service.Status == LinkStatus.Searching ? Visibility.Visible : Visibility.Collapsed;
        RetryButton.Visibility = inUse ? Visibility.Visible : Visibility.Collapsed;
        // A retry may well fail again; no controls until it works.
        _retrying = inUse || (_retrying && connecting);
        // While reconnecting, the last link's state stands in; commands wait for the link.
        var hadControls = Controls.Visibility == Visibility.Visible;
        Controls.Visibility = connected || (connecting && _service.HasState && !_retrying) ? Visibility.Visible : Visibility.Collapsed;
        if (_visible && !hadControls && Controls.Visibility == Visibility.Visible)
            DispatcherQueue.TryEnqueue(FocusMode); // once laid out, or it can't take focus

        _controls.Show(state, animate: _visible);
    }

    bool _retrying;

    void Retry_Click(object sender, RoutedEventArgs e) => _service.Retry();

    /// <summary>The button for the full app was clicked.</summary>
    public event Action? OpenApp;

    void Open_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        OpenApp?.Invoke();
    }

    void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape) Hide();
    }
}
