using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>
/// The flyout process. The tray (xmbar.exe) starts it when a click is likely; it exits on its
/// own after <see cref="Idle"/> hidden, giving WinUI's memory back.
/// </summary>
public partial class App : Application
{
    static readonly TimeSpan Idle = TimeSpan.FromMinutes(2);

    readonly HeadsetService _service = new();
    FlyoutWindow? _flyout;
    ModePopup? _popup;
    BatteryPopup? _battery;
    ShortcutWindow? _shortcut;
    MainWindow? _main;
    TrayLink? _tray;
    bool _refreshQueued;

    public App()
    {
        InitializeComponent();
        if (Environment.GetCommandLineArgs().Contains("--light")) RequestedTheme = ApplicationTheme.Light; // screenshots
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) => Log($"unhandled: {e.Exception}");
    }

    public static void Log(string text)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "xmbar");
        Directory.CreateDirectory(dir);
        File.AppendAllText(Path.Combine(dir, "xmbar.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        var cli = Environment.GetCommandLineArgs();
        string? Option(string name) => Array.IndexOf(cli, name) is var i and >= 0 && i + 1 < cli.Length ? cli[i + 1] : null;

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _flyout = new FlyoutWindow(_service);

        // Hidden, there is nothing to redraw: opening re-reads the state. Bursts collapse into one pass.
        _service.Changed += () =>
        {
            if ((!_flyout.IsOpen && _main is null) || Interlocked.Exchange(ref _refreshQueued, true)) return;
            dispatcher.TryEnqueue(() => { _refreshQueued = false; if (_flyout.IsOpen) _flyout.Refresh(); _main?.Refresh(); });
        };
        _service.LinkFailed += Log;
        _flyout.OpenApp += OpenMain;
#if DEBUG
        _service.Trace += Log;
        _service.Changed += () => Log($"status {_service.Status}");
#endif

        if (nint.TryParse(Option("--tray"), out var tray))
        {
            _tray = new TrayLink(tray);
            _tray.Toggle += anchor => _flyout.Toggle(anchor);
            _tray.Quit += Quit;
            _tray.Cycle += modes => Popup().Cycle(modes);
            _tray.OpenShortcut += OpenShortcut;
            _tray.LowBattery += level => BatteryNotice().Show(_service.DeviceName ?? "WH-1000XM6", level);
            _idle = dispatcher.CreateTimer();
            _idle.Interval = Idle;
            _idle.IsRepeating = false;
            _idle.Tick += (_, _) => { if (_flyout.IsOpen || _shortcut is not null || _main is not null) _idle.Start(); else Quit(); };
            _flyout.Hidden += _idle.Start;
            _idle.Start();
            _tray.Open();
        }

        if (Option("--demo") is { } demo) ShowDemo(demo);
        else
        {
            ulong.TryParse(Option("--device"), System.Globalization.NumberStyles.HexNumber, null, out var address);
            _service.Start(address, TrayLink.Load(Option("--state")));
        }

        if (Option("--demo-popup") is { } mode) Popup().Demo(mode);
        if (int.TryParse(Option("--demo-low"), out var low)) BatteryNotice().Show("WH-1000XM6", low, stay: true);
        if (cli.Contains("--demo-shortcut")) OpenShortcut();
        if (cli.Contains("--app")) OpenMain();
        if (cli.Contains("--show")) dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => _flyout.Toggle(null));
    }

    DispatcherQueueTimer? _idle;

    ModePopup Popup()
    {
        if (_popup is not null) return _popup;
        _popup = new ModePopup(_service);
        if (_idle is not null) _popup.Hidden += _idle.Start; // start over: two minutes from the last use
        return _popup;
    }

    BatteryPopup BatteryNotice()
    {
        if (_battery is not null) return _battery;
        _battery = new BatteryPopup();
        if (_idle is not null) _battery.Hidden += _idle.Start;
        return _battery;
    }

    void OpenMain()
    {
        if (_main is null)
        {
            _main = new MainWindow(_service, OpenShortcut, Environment.GetCommandLineArgs().Contains("--demo") ? BatteryHistory.Demo : BatteryHistory.Read);
            _main.Closed += (_, _) => { _main = null; _idle?.Start(); };
        }
        _main.Open(_flyout!.AppWindow.Id);
    }

    void OpenShortcut()
    {
        if (_shortcut is null)
        {
            _shortcut = new ShortcutWindow(_tray);
            _shortcut.Closed += (_, _) => { _shortcut = null; _idle?.Start(); };
        }
        _shortcut.Open();
    }

    void ShowDemo(string demo)
    {
        static HeadsetState Connected(int battery, NoiseControl nc, bool charging = false, int eq = 0) => new()
        {
            Battery = new Battery(battery, charging),
            NoiseControl = nc,
            Equalizer = new Equalizer(eq, [6, 6, 6, 6, 6, 6, 6, 6, 6, 6]),
            Dsee = false,
            SpeakToChat = false,
            PauseWhenTakenOff = true,
            PowerOffWhenTakenOff = true,
            AutoSwitch = true,
        };
        var anc = new NoiseControl(NoiseMode.NoiseCancelling, 12, false);
        if (demo == "motion")
        {
            HeadsetState[] loop = [Connected(87, anc), Connected(34, new NoiseControl(NoiseMode.Ambient, 12, true)), Connected(87, anc with { Mode = NoiseMode.Off }), Connected(34, new NoiseControl(NoiseMode.Ambient, 12, true))];
            var at = 0;
            var timer = DispatcherQueue.GetForCurrentThread().CreateTimer();
            timer.Interval = TimeSpan.FromMilliseconds(1200);
            timer.Tick += (_, _) => _service.SetDemo(LinkStatus.Connected, loop[++at % loop.Length]);
            timer.Start();
            _service.SetDemo(LinkStatus.Connected, loop[0]);
            return;
        }
        var (status, state) = demo switch
        {
            "connecting" => (LinkStatus.Connecting, new HeadsetState()),
            "anc" => (LinkStatus.Connected, Connected(87, anc)),
            "ambient" => (LinkStatus.Connected, Connected(87, new NoiseControl(NoiseMode.Ambient, 12, true))),
            "off" => (LinkStatus.Connected, Connected(87, anc with { Mode = NoiseMode.Off })),
            "charging" => (LinkStatus.Connected, Connected(45, anc, charging: true)),
            "notworn" => (LinkStatus.Connected, Connected(87, anc) with { Worn = false }),
            "low" => (LinkStatus.Connected, Connected(12, anc, eq: 0x30)),
            "devices" => (LinkStatus.Connected, Connected(87, anc) with { Devices = [new("1", "JUAN-PC", false), new("2", "Juan\u2019s iPhone", true)] }),
            "longnames" => (LinkStatus.Connected, Connected(87, new NoiseControl(NoiseMode.Ambient, 12, true)) with { Devices = [new("1", "DESKTOP-7QK2M4X-OFFICE", true), new("2", "Living room television", false)] }),
            "eq" => (LinkStatus.Connected, Connected(87, anc) with { Equalizer = new Equalizer(0xa1, [9, 10, 8, 6, 5, 5, 6, 7, 9, 8]) }),
            "inuse" => (LinkStatus.InUse, new HeadsetState()),
            _ => (LinkStatus.Searching, new HeadsetState()),
        };
        _service.SetDemo(status, state);
    }

    async void Quit()
    {
        _tray?.Save(_service.State);
        await _service.DisposeAsync();
        Environment.Exit(0);
    }
}
