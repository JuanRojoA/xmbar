using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

public sealed partial class FlyoutWindow : Window
{
    const int Margin = 12;

    readonly HeadsetService _service;
    readonly DispatcherQueueTimer _levelTimer;
    DateTime _hiddenAt;
    static readonly bool Pinned = Environment.GetCommandLineArgs().Contains("--pin"); // screenshots
    bool _updating;
    bool _visible;

    public FlyoutWindow(HeadsetService service)
    {
        _service = service;
        InitializeComponent();
        LevelSlider.ValueChanged += LevelSlider_ValueChanged;
        // Root's height is its content's; the window follows it, animated, bottom edge fixed.
        Root.SizeChanged += (_, e) =>
        {
            if (_visible && _chromeW >= 0 && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 0.5)
                SetBounds(e.NewSize.Height, animate: true);
        };
        Root.Loaded += (_, _) => Root.XamlRoot.Changed += (_, _) => Calibrate();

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

    void Show()
    {
        Refresh();
        PlaceAboveTaskbar();
        AppWindow.Show(true);
        Activate();
        _visible = true;
        ShowStoryboard.Begin();
        AncButton.Focus(FocusState.Pointer); // keeps Esc working without a focus ring
    }

    void Hide()
    {
        if (!_visible) return;
        _visible = false;
        _hiddenAt = DateTime.UtcNow;
        AppWindow.Hide();
    }

    // Window frame the presenter keeps around the XAML area (invisible resize borders), in px.
    int _chromeW = -1, _chromeH;
    int _animFrom, _animTo, _animX, _animBottom, _animW;
    readonly System.Diagnostics.Stopwatch _animClock = new();
    bool _animating;
    static readonly TimeSpan AnimDuration = TimeSpan.FromMilliseconds(220);

    double Scale => Root.XamlRoot?.RasterizationScale is > 0 and var s
        ? s : Native.GetDpiForWindow(Win32Interop.GetWindowFromWindowId(AppWindow.Id)) / 96.0;

    void PlaceAboveTaskbar()
    {
        Root.Measure(new Windows.Foundation.Size(Root.Width, double.PositiveInfinity));
        if (_chromeW >= 0)
        {
            SetBounds(Root.DesiredSize.Height, animate: false);
            return;
        }
        // First show: size the client area, then Calibrate() measures the frame once XAML has laid out.
        var scale = Scale;
        AppWindow.ResizeClient(new SizeInt32((int)Math.Ceiling(Root.Width * scale), (int)Math.Ceiling(Root.DesiredSize.Height * scale)));
        var work = WorkArea();
        var outer = AppWindow.Size;
        AppWindow.Move(new PointInt32(work.X + work.Width - outer.Width - (int)(Margin * scale), work.Y + work.Height - outer.Height - (int)(Margin * scale)));
    }

    RectInt32 WorkArea() =>
        (_anchor is { } a ? DisplayArea.GetFromPoint(a, DisplayAreaFallback.Primary) : DisplayArea.Primary).WorkArea;

    void Calibrate()
    {
        if (_chromeW >= 0 || !_visible || Root.XamlRoot is null) return;
        var scale = Scale;
        _chromeW = AppWindow.Size.Width - (int)Math.Round(Root.XamlRoot.Size.Width * scale);
        _chromeH = AppWindow.Size.Height - (int)Math.Round(Root.XamlRoot.Size.Height * scale);
        SetBounds(Root.ActualHeight, animate: false);
    }

    /// <summary>Sizes the window to the content height (DIPs), visible edges <see cref="Margin"/> from the work area.</summary>
    void SetBounds(double contentHeight, bool animate)
    {
        var scale = Scale;
        var work = WorkArea();
        var margin = (int)(Margin * scale);
        var w = (int)Math.Round(Root.Width * scale) + _chromeW;
        var h = (int)Math.Round(contentHeight * scale) + _chromeH;
        // Invisible frame: half of chromeW on each side, chromeH below.
        var x = work.X + work.Width - margin - (w - _chromeW / 2);
        var bottom = work.Y + work.Height - margin + _chromeH;

        if (!animate)
        {
            StopAnimation();
            AppWindow.MoveAndResize(new RectInt32(x, bottom - h, w, h));
            return;
        }
        _animFrom = AppWindow.Size.Height;
        _animTo = h;
        _animX = x;
        _animW = w;
        _animBottom = bottom;
        _animClock.Restart();
        if (!_animating)
        {
            _animating = true;
            CompositionTarget.Rendering += OnAnimationFrame;
        }
    }

    void OnAnimationFrame(object? sender, object e)
    {
        var t = Math.Min(1, _animClock.Elapsed / AnimDuration);
        var eased = t >= 1 ? 1 : 1 - Math.Pow(2, -10 * t); // exponential ease-out
        var h = (int)Math.Round(_animFrom + (_animTo - _animFrom) * eased);
        AppWindow.MoveAndResize(new RectInt32(_animX, _animBottom - h, _animW, h));
        if (t >= 1) StopAnimation();
    }

    void StopAnimation()
    {
        if (!_animating) return;
        _animating = false;
        CompositionTarget.Rendering -= OnAnimationFrame;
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

            StatusText.Text = _service.Status switch
            {
                LinkStatus.Connecting => "Connecting",
                LinkStatus.Searching => "Not connected",
                _ => "",
            };
            StatusText.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;

            if (connected && state.Battery is { } b)
            {
                BatteryPanel.Visibility = Visibility.Visible;
                BatteryText.Text = $"{b.Level} %";
                BatteryIcon.Glyph = BatteryGlyph(b);
            }
            else BatteryPanel.Visibility = Visibility.Collapsed;

            var nc = state.NoiseControl;
            AncButton.IsChecked = nc?.Mode == NoiseMode.NoiseCancelling;
            AmbientButton.IsChecked = nc?.Mode == NoiseMode.Ambient;
            OffButton.IsChecked = nc?.Mode == NoiseMode.Off;
            if (nc is not null)
            {
                LevelSlider.Value = Math.Clamp(nc.AmbientLevel, 1, 20);
                LevelText.Text = ((int)LevelSlider.Value).ToString();
                VoiceSwitch.IsOn = nc.FocusOnVoice;
            }
            var ambientVisible = nc?.Mode == NoiseMode.Ambient ? Visibility.Visible : Visibility.Collapsed;
            if (ambientVisible == Visibility.Visible && AmbientPanel.Visibility == Visibility.Collapsed && _visible)
                AmbientFadeIn.Begin();
            AmbientPanel.Visibility = ambientVisible;

            EqBox.SelectedItem = EqBox.Items.Cast<ComboBoxItem>().FirstOrDefault(i => (int)i.Tag == state.Equalizer?.Preset);
            DseeSwitch.IsOn = state.Dsee == true;
            StcSwitch.IsOn = state.SpeakToChat == true;

            foreach (var control in new Control[] { AncButton, AmbientButton, OffButton, LevelSlider, VoiceSwitch, EqBox, DseeSwitch, StcSwitch })
                control.IsEnabled = connected;
        }
        finally { _updating = false; }
    }

    static string BatteryGlyph(Battery b)
    {
        var step = Math.Clamp((int)Math.Round(b.Level / 10.0), 0, 10);
        if (b.Charging) return step == 10 ? "\uEA93" : ((char)(0xE85A + step)).ToString();
        return step == 10 ? "\uE83F" : ((char)(0xE850 + step)).ToString();
    }

    async void Mode_Click(object sender, RoutedEventArgs e)
    {
        var mode = Enum.Parse<NoiseMode>((string)((FrameworkElement)sender).Tag);
        await _service.RunAsync(h => h.SetNoiseModeAsync(mode));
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
