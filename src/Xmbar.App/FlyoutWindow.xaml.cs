using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

public sealed partial class FlyoutWindow : Window
{
    const int Margin = 12;

    readonly HeadsetService _service;
    readonly DispatcherQueueTimer _levelTimer;
    readonly Tween _height, _ambient, _battery;
    DateTime _hiddenAt;
    static readonly bool Pinned = Environment.GetCommandLineArgs().Contains("--pin"); // screenshots
    bool _updating;
    bool _visible;

    public FlyoutWindow(HeadsetService service)
    {
        _service = service;
        InitializeComponent();
        _height = new(250, h => AppWindow.MoveAndResize(new RectInt32(_x, _bottom - (int)Math.Round(h), _width, (int)Math.Round(h))));
        _ambient = new(250, ShowAmbient);
        _battery = new(400, level =>
        {
            BatteryFill.Width = 19 * level / 100;
            BatteryText.Text = $"{Math.Round(level)}%";
        });
        LevelSlider.ValueChanged += LevelSlider_ValueChanged;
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

        foreach (var (id, _, label) in EqPresets.Xm6) EqBox.Items.Add(new ComboBoxItem { Content = label, Tag = id });

        _levelTimer = DispatcherQueue.CreateTimer();
        _levelTimer.Interval = TimeSpan.FromMilliseconds(180);
        _levelTimer.IsRepeating = false;
        _levelTimer.Tick += (_, _) => SendLevel();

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
    void FocusMode() => (Array.Find(Modes, m => m.IsChecked == true) ?? AncButton).Focus(FocusState.Pointer);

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

    /// <summary>Opens the ambient options to <paramref name="shown"/>, 0 to 1.</summary>
    void ShowAmbient(double shown)
    {
        const double height = 80; // two rows
        AmbientHost.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        AmbientHost.Height = height * shown;
        AmbientHost.Opacity = shown;
        AmbientClip.Rect = new Windows.Foundation.Rect(0, 0, Root.Width, height * shown);
    }

    /// <summary>Re-reads the service state into the controls.</summary>
    public void Refresh()
    {
        _updating = true;
        try
        {
            var state = _service.State;
            var connected = _service.Status == LinkStatus.Connected;
            DeviceText.Text = _service.DeviceName ?? "WH-1000XM6";

            var connecting = _service.Status == LinkStatus.Connecting
                || (_service.Status == LinkStatus.Idle && _visible); // about to connect
            // Header right side: battery when connected, a ring while connecting, a word otherwise.
            var battery = connected ? state.Battery : null;
            BatteryPanel.Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;
            if (battery is not null)
            {
                _battery.To(battery.Level, animate: _visible && _batteryShown);
                ChargingIcon.Visibility = battery.Charging ? Visibility.Visible : Visibility.Collapsed;
            }
            _batteryShown = battery is not null;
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

            var nc = state.NoiseControl;
            ShowMode(_wanted ?? nc?.Mode);
            if (_visible && !hadControls && Controls.Visibility == Visibility.Visible)
                DispatcherQueue.TryEnqueue(FocusMode); // once laid out, or it can't take focus
            if (nc is not null)
            {
                LevelSlider.Value = Math.Clamp(nc.AmbientLevel, 1, 20);
                LevelText.Text = ((int)LevelSlider.Value).ToString();
                VoiceSwitch.IsOn = nc.FocusOnVoice;
            }
            ShowSources(state.Devices);
            EqBox.SelectedIndex = state.Equalizer is { } eq ? EqPresets.IndexOf(eq.Preset) : -1;
            DseeSwitch.IsOn = state.Dsee == true;
            StcSwitch.IsOn = state.SpeakToChat == true;
        }
        finally { _updating = false; }
    }

    bool _batteryShown, _retrying;

    void Retry_Click(object sender, RoutedEventArgs e) => _service.Retry();

    // --- Noise control

    RadioButton[] Modes => [AncButton, AmbientButton, OffButton];
    static readonly NoiseMode[] ModeOrder = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];

    NoiseMode? _wanted; // picked here, not yet confirmed by the headset
    bool _sending;

    void ShowMode(NoiseMode? mode)
    {
        var selected = mode is { } m ? Array.IndexOf(ModeOrder, m) : -1;
        var buttons = Modes;
        for (var i = 0; i < buttons.Length; i++)
        {
            buttons[i].IsChecked = i == selected;
            buttons[i].IsTabStop = i == Math.Max(0, selected);
        }
        _ambient.To(mode == NoiseMode.Ambient ? 1 : 0, animate: _visible);

        SlideThumb(Thumb, ThumbSlide, ThumbStoryboard, selected,
            (Root.Width - Root.Padding.Left - Root.Padding.Right - ModeGroup.Padding.Left - ModeGroup.Padding.Right) / buttons.Length);
    }

    void SlideThumb(Grid thumb, DoubleAnimation move, Storyboard storyboard, int selected, double step)
    {
        // Nothing to slide from before the first choice is known.
        var slide = _visible && Tween.Enabled && thumb.Visibility == Visibility.Visible;
        thumb.Visibility = selected < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (selected < 0 || move.To == selected * step) return;
        move.To = selected * step;
        storyboard.Begin();
        if (!slide) storyboard.SkipToFill();
    }

    void Mode_Click(object sender, RoutedEventArgs e) => Pick(ModeOrder[Array.IndexOf(Modes, (RadioButton)sender)]);

    void ModeGroup_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Step(e, Modes) is not { } next) return;
        Pick(ModeOrder[next]);
        Modes[next].Focus(FocusState.Keyboard);
    }

    /// <summary>The button an arrow key moves to, from the checked one; null for other keys.</summary>
    static int? Step(KeyRoutedEventArgs e, RadioButton[] buttons)
    {
        var step = e.Key switch
        {
            Windows.System.VirtualKey.Left or Windows.System.VirtualKey.Up => -1,
            Windows.System.VirtualKey.Right or Windows.System.VirtualKey.Down => 1,
            _ => 0,
        };
        if (step == 0) return null;
        e.Handled = true;
        var at = Math.Max(0, Array.FindIndex(buttons, b => b.IsChecked == true));
        return (at + step + buttons.Length) % buttons.Length;
    }

    /// <summary>Shows the mode at once and sends it; of several quick picks only the last matters.</summary>
    async void Pick(NoiseMode mode)
    {
        _wanted = mode;
        Refresh();
        if (_sending) return;
        _sending = true;
        while (_wanted is { } next)
        {
            await _service.RunAsync(h => h.SetNoiseModeAsync(next));
            if (_wanted == next) _wanted = null;
        }
        _sending = false;
        Refresh();
    }

    // --- Which connected device plays

    RadioButton[] Sources => [Source1, Source2];
    string? _wantedSource; // address, as _wanted
    bool _sendingSource;

    void ShowSources(IReadOnlyList<ConnectedDevice>? devices)
    {
        // The headset takes two at most; with one there's nothing to choose.
        SourceRow.Visibility = devices is { Count: 2 } ? Visibility.Visible : Visibility.Collapsed;
        if (devices is not { Count: 2 }) return;
        var selected = -1;
        for (var i = 0; i < 2; i++)
            if (_wantedSource is { } wanted ? devices[i].Address == wanted : devices[i].Playing) selected = i;
        TextBlock[] labels = [Source1Text, Source2Text];
        var buttons = Sources;
        for (var i = 0; i < 2; i++)
        {
            labels[i].Text = devices[i].Name;
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(buttons[i], devices[i].Name);
            buttons[i].Tag = devices[i].Address;
            buttons[i].IsChecked = i == selected;
            buttons[i].IsTabStop = i == Math.Max(0, selected);
        }
        SlideThumb(SourceThumb, SourceSlide, SourceStoryboard, selected,
            (SourceGroup.Width - SourceGroup.Padding.Left - SourceGroup.Padding.Right) / 2);
    }

    void Source_Click(object sender, RoutedEventArgs e) => PickSource((string)((RadioButton)sender).Tag);

    void SourceGroup_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (Step(e, Sources) is not { } next) return;
        PickSource((string)Sources[next].Tag);
        Sources[next].Focus(FocusState.Keyboard);
    }

    /// <summary>As <see cref="Pick"/>; if the headset refuses, the selection goes back.</summary>
    async void PickSource(string address)
    {
        _wantedSource = address;
        Refresh();
        if (_sendingSource) return;
        _sendingSource = true;
        while (_wantedSource is { } next)
        {
            await _service.RunAsync(h => h.PlayFromAsync(next));
            if (_wantedSource == next) _wantedSource = null;
        }
        _sendingSource = false;
        Refresh();
    }

    void LevelSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        LevelText.Text = ((int)e.NewValue).ToString();
        if (_updating) return;
        _levelTimer.Stop();
        _levelTimer.Start();
    }

    async void SendLevel()
    {
        var level = (int)LevelSlider.Value;
        await _service.RunAsync(h => h.SetNoiseControlAsync(
            (h.State.NoiseControl ?? new NoiseControl(NoiseMode.Ambient, level, false)) with { Mode = NoiseMode.Ambient, AmbientLevel = level }));
    }

    async void VoiceSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var on = VoiceSwitch.IsOn;
        await _service.RunAsync(h => h.SetNoiseControlAsync(
            (h.State.NoiseControl ?? new NoiseControl(NoiseMode.Ambient, 10, on)) with { FocusOnVoice = on }));
        Refresh();
    }

    async void EqBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || EqBox.SelectedItem is not ComboBoxItem { Tag: int preset }) return;
        await _service.RunAsync(h => h.SetEqualizerPresetAsync(preset));
        Refresh();
    }

    async void DseeSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var on = DseeSwitch.IsOn;
        await _service.RunAsync(h => h.SetDseeAsync(on));
        Refresh();
    }

    async void StcSwitch_Toggled(object sender, RoutedEventArgs e)
    {
        if (_updating) return;
        var on = StcSwitch.IsOn;
        await _service.RunAsync(h => h.SetSpeakToChatAsync(on));
        Refresh();
    }

    void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Escape) Hide();
    }
}
