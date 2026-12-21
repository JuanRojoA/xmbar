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
        _service.Trace += s => System.Diagnostics.Debug.WriteLine(s);
#endif
        _tray.Update(_service.Status, _service.DeviceName, null);
        _service.Start();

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
