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
    TrayLink? _tray;
    bool _refreshQueued;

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
        var cli = Environment.GetCommandLineArgs();
        string? Option(string name) => Array.IndexOf(cli, name) is var i and >= 0 && i + 1 < cli.Length ? cli[i + 1] : null;

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        _flyout = new FlyoutWindow(_service);

        // Hidden, there is nothing to redraw: opening re-reads the state. Bursts collapse into one pass.
        _service.Changed += () =>
        {
            if (!_flyout.IsOpen || Interlocked.Exchange(ref _refreshQueued, true)) return;
            dispatcher.TryEnqueue(() => { _refreshQueued = false; _flyout.Refresh(); });
        };
#if DEBUG
        _service.Trace += Log;
        _service.Changed += () => Log($"status {_service.Status}");
#endif

        if (nint.TryParse(Option("--tray"), out var tray))
        {
            _tray = new TrayLink(tray);
            _tray.Toggle += anchor => _flyout.Toggle(anchor);
            _tray.Quit += Quit;
            var idle = dispatcher.CreateTimer();
            idle.Interval = Idle;
            idle.IsRepeating = false;
            idle.Tick += (_, _) => Quit();
            _flyout.Shown += idle.Stop;
            _flyout.Hidden += idle.Start;
            idle.Start();
            _tray.Open();
        }

        if (Option("--demo") is { } demo) ShowDemo(demo);
        else
        {
            ulong.TryParse(Option("--device"), System.Globalization.NumberStyles.HexNumber, null, out var address);
            _service.Start(address, TrayLink.Load(Option("--state")));
        }

        if (cli.Contains("--show")) dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => _flyout.Toggle(null));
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

    async void Quit()
    {
        _tray?.Save(_service.State);
        await _service.DisposeAsync();
        Environment.Exit(0);
    }
}
