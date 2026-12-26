using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Xmbar.Core;

namespace Xmbar.App;

public partial class App : Application
{
    static Mutex? _instance;

    HeadsetService? _service;
    TrayIcon? _tray;
    FlyoutWindow? _flyout;

    public App()
    {
        InitializeComponent();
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
        _instance = new Mutex(true, @"Local\xmbar", out var created);
        if (!created)
        {
            Exit();
            return;
        }

        var dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();
        _service = new HeadsetService();
        _flyout = new FlyoutWindow(_service);
        _tray = new TrayIcon();
        _tray.Clicked += anchor => _flyout.Toggle(anchor);
        _tray.ExitRequested += Quit;

        _service.Changed += () => dispatcher.TryEnqueue(() =>
        {
            _tray.Update(_service.Status, _service.DeviceName, _service.State.Battery);
            _flyout.Refresh();
        });
#if DEBUG
        _service.Trace += s => Log(s);
        _service.Changed += () => Log($"status {_service.Status} battery {_service.State.Battery?.Level}");
#endif
        _tray.Update(_service.Status, _service.DeviceName, null);

        var cli = Environment.GetCommandLineArgs();
        var demo = Array.IndexOf(cli, "--demo") is var i and >= 0 && i + 1 < cli.Length ? cli[i + 1] : null;
        if (demo is null) _service.Start();
        else
        {
            static HeadsetState Connected(int battery, NoiseControl nc, bool charging = false, int eq = 0) => new()
            {
                Battery = new Battery(battery, charging),
                NoiseControl = nc,
                Equalizer = new Equalizer(eq, [6, 6, 6, 6, 6, 6, 6, 6, 6, 6]),
                Dsee = false,
                SpeakToChat = false,
            };
            var anc = new NoiseControl(NoiseMode.NoiseCancelling, 12, false);
            var (status, state) = demo switch
            {
                "connecting" => (LinkStatus.Connecting, new HeadsetState()),
                "anc" => (LinkStatus.Connected, Connected(87, anc)),
                "ambient" => (LinkStatus.Connected, Connected(87, new NoiseControl(NoiseMode.Ambient, 12, true))),
                "off" => (LinkStatus.Connected, Connected(87, anc with { Mode = NoiseMode.Off })),
                "charging" => (LinkStatus.Connected, Connected(45, anc, charging: true)),
                "low" => (LinkStatus.Connected, Connected(12, anc, eq: 0x30)),
                _ => (LinkStatus.Searching, new HeadsetState()),
            };
            _service.SetDemo(status, state);
        }

        if (Environment.GetCommandLineArgs().Contains("--show"))
            dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => _flyout.Toggle(null));
    }

    async void Quit()
    {
        _tray?.Dispose();
        if (_service is not null) await _service.DisposeAsync();
        _flyout?.Close();
        Exit();
    }
}
