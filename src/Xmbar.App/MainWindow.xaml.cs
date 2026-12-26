using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>
/// The full app: every setting on one page. It holds the headset's control link only while
/// it's the active window, so leaving it open doesn't keep the phone app out.
/// </summary>
public sealed partial class MainWindow : Window
{
    readonly HeadsetService _service;
    readonly HeadsetControls _controls;
    readonly Action _changeShortcut;
    readonly Func<DateTime, List<BatteryReading>> _history;
    int? _charted; // the live level in the chart
    bool _held, _shown, _retrying, _askedDetails, _closed;

    public MainWindow(HeadsetService service, Action changeShortcut, Func<DateTime, List<BatteryReading>> history)
    {
        (_service, _changeShortcut, _history) = (service, changeShortcut, history);
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        void MatchCaptionButtons() => AppWindow.TitleBar.PreferredTheme = Root.ActualTheme == ElementTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;
        MatchCaptionButtons();
        Root.ActualThemeChanged += (_, _) => MatchCaptionButtons();
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "xmbar.ico"));

        _controls = new HeadsetControls(service, DispatcherQueue, Refresh)
        {
            Modes = ModeGroup, Ambient = new Reveal(AmbientHost, 110), Level = LevelSlider, LevelText = LevelText, Voice = VoiceSwitch,
            Equalizer = EqBox, Bands = BandsView, FlattenButton = FlattenButton, Dsee = DseeSwitch, SpeakToChat = StcSwitch,
            PauseOff = PauseSwitch, PowerOff = PowerSwitch, AutoSwitch = AutoSwitch, Sources = SourceGroup, SourcesHost = SourcePanel,
        }.Attach();

        BatteryWeek.Pointing += text => ReadingText.Text = text;

        Activated += (_, e) =>
        {
            if (_closed) return;
            Hold(e.WindowActivationState != WindowActivationState.Deactivated);
            if (e.WindowActivationState != WindowActivationState.Deactivated) ShowBatteryWeek();
            RefreshShortcut(); // may have changed in its window
        };
        Closed += (_, _) =>
        {
            _closed = true; // nothing may touch the controls from here on
            Hold(false);
        };
        Refresh();
    }

    void Hold(bool hold)
    {
        if (_held == hold) return;
        _held = hold;
        _service.Hold(hold);
        Refresh();
    }

    /// <summary>Shows the window, in the middle of the screen <paramref name="near"/> is on the first time.</summary>
    public void Open(WindowId near)
    {
        var hwnd = Win32Interop.GetWindowFromWindowId(AppWindow.Id);
        if (!_shown)
        {
            var work = DisplayArea.GetFromWindowId(near, DisplayAreaFallback.Primary).WorkArea;
            // On the right screen first: the scale is that screen's.
            AppWindow.Move(new PointInt32(work.X, work.Y));
            var scale = Native.GetDpiForWindow(hwnd) / 96.0;
            var size = new SizeInt32(Math.Min((int)(1000 * scale), work.Width), Math.Min((int)(720 * scale), work.Height));
            AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2, size.Width, size.Height));
            var presenter = (OverlappedPresenter)AppWindow.Presenter;
            presenter.PreferredMinimumWidth = (int)(820 * scale);
            presenter.PreferredMinimumHeight = (int)(480 * scale);
        }
        else if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } minimized) minimized.Restore();
        Activate();
        Native.SetForegroundWindow(hwnd);
        if (!_shown) ModeGroup.FocusSelected(FocusState.Pointer);
        _shown = true;
    }

    /// <summary>Re-reads the service state into the controls.</summary>
    public void Refresh()
    {
        if (_closed) return;
        var state = _service.State;
        var status = _service.Status;
        DeviceText.Text = _service.DeviceName ?? "WH-1000XM6";

        var connected = status == LinkStatus.Connected;
        var connecting = status == LinkStatus.Connecting || (status == LinkStatus.Idle && _held); // about to connect
        var inUse = status == LinkStatus.InUse;
        var away = inUse || status == LinkStatus.Searching;
        // A retry may well fail again; no controls until it works.
        _retrying = inUse || (_retrying && connecting);
        // Idle, the settings are the last ones seen; changing one activates the window, which connects.
        var live = connected || (!away && _service.HasState && !_retrying);

        ConnectingRing.IsActive = connecting;
        ConnectingRing.Visibility = connecting ? Visibility.Visible : Visibility.Collapsed;
        BatteryPanel.Show(connecting || away ? null : state.Battery, _shown);
        StatusText.Text = inUse ? "In use by another app" : away ? "Disconnected" : connecting ? "Connecting" : state.Worn == false ? "Not worn" : "";
        Picture.Opacity = away ? 0.4 : 1;

        ConnectionSection.Visibility = away ? Visibility.Visible : Visibility.Collapsed;
        ConnectionText.Text = inUse ? "Close Sony Device Center or the other app using it" : "Turn on the headset, or connect it in Windows";
        ConnectionButton.Content = inUse ? "Retry" : "Bluetooth settings";

        Controls.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        _controls.Show(state, _shown);
        if (!live) SourcePanel.Visibility = Visibility.Collapsed;
        ShowDetails(state, connected, live);
        if (LiveLevel != _charted) ShowBatteryWeek();
    }

    int? LiveLevel => _service.Status == LinkStatus.Connected ? _service.State.Battery?.Level : null;

    /// <summary>What the tray has written down, up to the level the headset gives now.</summary>
    void ShowBatteryWeek()
    {
        _charted = LiveLevel;
        var readings = _history(BatteryChart.FirstDay);
        if (_charted is { } level) readings.Add(new BatteryReading(DateTime.Now, level));
        BatteryWeek.Show(readings);
    }

    /// <summary>The codec and firmware. Only this window reads them, with its own switches. A new link starts without them; keep showing the last.</summary>
    void ShowDetails(HeadsetState state, bool connected, bool live)
    {
        if (state.Codec is { } codec) CodecText.Text = codec;
        if (state.Firmware is { } firmware) FirmwareText.Text = firmware;
        CodecRow.Visibility = CodecText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        FirmwareRow.Visibility = FirmwareText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailsSection.Visibility = live && (CodecText.Text.Length > 0 || FirmwareText.Text.Length > 0) ? Visibility.Visible : Visibility.Collapsed;

        if (!connected) _askedDetails = false;
        else if (!_askedDetails)
        {
            _askedDetails = true;
            _ = _service.RunAsync(h => h.RefreshDetailsAsync());
        }
    }

    void RefreshShortcut()
    {
        ShortcutText.Text = $"Switch between {ShortcutWindow.ModesText}";
        KeysText.Text = ShortcutWindow.KeysText(Shortcut.Keys);
    }

    void Shortcut_Click(object sender, RoutedEventArgs e) => _changeShortcut();

    void Connection_Click(object sender, RoutedEventArgs e)
    {
        if (_service.Status == LinkStatus.InUse) _service.Retry();
        else _ = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth"));
    }
}
