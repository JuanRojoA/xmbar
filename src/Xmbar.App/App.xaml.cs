using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Xmbar.App.Demo;
using Xmbar.App.Views;
using Xmbar.Common;
using Xmbar.Core;
using Xmbar.Core.Bluetooth;
using Xmbar.ViewModels;

namespace Xmbar.App;

/// <summary>
/// The flyout process. The tray (xmbar.exe) starts it when a click is likely; it exits on its
/// own after <see cref="IdleTime"/> without a window, giving WinUI's memory back.
/// </summary>
public sealed partial class App : Application
{
    private static readonly TimeSpan IdleTime = TimeSpan.FromMinutes(2);

    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly DemoOptions _demo;
    private readonly FlyoutLaunch? _launch;
    private readonly List<Window> _windows = [];

    // Set on launch
    private IHeadsetService _service = null!;
    private FlyoutWindow _flyout = null!;
    private TrayLink? _tray;
    private DispatcherQueueTimer? _idle;

    // Set when first needed
    private ModeSwitcher? _modeSwitcher;
    private ModePopup? _modePopup;
    private BatteryPopup? _batteryPopup;
    private MainWindow? _main;
    private ShortcutWindow? _shortcut;

    public App()
    {
        var args = Environment.GetCommandLineArgs();
        _demo = DemoOptions.Parse(args);
        _launch = FlyoutLaunch.Parse(args);

        InitializeComponent();
        if (_demo.IsLight)
        {
            RequestedTheme = ApplicationTheme.Light;
        }

        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
        UnhandledException += (_, e) => Log.Write($"unhandled: {e.Exception}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _service = _demo.State is { } state ? new DemoHeadsetService(state) : StartService();
        _flyout = Track(new FlyoutWindow(new HeadsetViewModel(_service), staysOpen: _demo.IsPinned));
        _flyout.AppRequested += OpenMain;
        if (_launch is not null)
        {
            ListenTo(new TrayLink(_launch.Tray));
        }

        ShowDemo();
    }

    private HeadsetService StartService()
    {
        var service = new HeadsetService(new BluetoothRadio());
        service.LinkFailed += Log.Write;
#if DEBUG
        service.Trace += Log.Write;
#endif
        service.Start(_launch?.Device ?? 0, SavedSettings.Read(_launch?.Settings));
        return service;
    }

    private void ListenTo(TrayLink tray)
    {
        _tray = tray;
        tray.ToggleRequested += icon => _flyout.Toggle(icon);
        tray.ModeSwitchRequested += SwitchMode;
        tray.ShortcutRequested += OpenShortcut;
        tray.BatteryLow += level => ShowLowBattery(level);
        tray.QuitRequested += Quit;

        _idle = _dispatcher.CreateTimer();
        _idle.Interval = IdleTime;
        _idle.Tick += (_, _) =>
        {
            if (!_windows.Exists(window => window.AppWindow.IsVisible))
            {
                Quit();
            }
        };
        _idle.Start();
        tray.Open();
    }

    /// <summary>Counts the idle time from when a window was last on screen.</summary>
    private T Track<T>(T window)
        where T : Window
    {
        _windows.Add(window);
        window.AppWindow.Changed += (_, e) =>
        {
            if (e.DidVisibilityChange)
            {
                _idle?.Start(); // over
            }
        };
        window.Closed += (_, _) => _windows.Remove(window);
        return window;
    }

    private ModePopup GetModePopup() => _modePopup ??= Track(new ModePopup());

    private void SwitchMode(NoiseModes among)
    {
        if (_modeSwitcher is null)
        {
            _modeSwitcher = new ModeSwitcher(_service);
            _modeSwitcher.Noticed += notice => GetModePopup().Show(notice);
        }

        _ = _modeSwitcher.SwitchAsync(among);
    }

    private void ShowLowBattery(int level, bool stays = false)
    {
        _batteryPopup ??= Track(new BatteryPopup());
        _batteryPopup.Show(_service.DeviceName, level, stays);
    }

    private void OpenMain()
    {
        if (_main is null)
        {
            _main = Track(
                new MainWindow(
                    new HeadsetViewModel(_service, isAppWindow: true),
                    _demo.State is null ? new BatteryHistory().Read : DemoBattery.Week
                )
            );
            _main.ShortcutRequested += OpenShortcut;
            _main.Closed += (_, _) => _main = null;
        }

        _main.Open(near: _flyout.AppWindow.Id);
    }

    private void OpenShortcut()
    {
        if (_shortcut is null)
        {
            _shortcut = Track(new ShortcutWindow(new ShortcutViewModel(new ShortcutSettings(), _tray)));
            _shortcut.Closed += (_, _) => _shortcut = null;
        }

        _shortcut.Open();
    }

    private void ShowDemo()
    {
        if (_demo.Popup is { } text)
        {
            GetModePopup().Show(new ModeNotice(text, IsBusy: text == "busy"), stays: true);
        }

        if (_demo.LowBattery is { } level)
        {
            ShowLowBattery(level, stays: true);
        }

        if (_demo.ShowsShortcut)
        {
            OpenShortcut();
        }

        if (_demo.ShowsApp)
        {
            OpenMain();
        }

        if (_demo.ShowsFlyout)
        {
            _dispatcher.TryEnqueue(DispatcherQueuePriority.Low, () => _flyout.Toggle(icon: null));
        }
    }

    private async void Quit()
    {
        if (SavedSettings.Write(_service.State) is { } settings)
        {
            _tray?.Save(settings);
        }

        if (_service is IAsyncDisposable service)
        {
            await service.DisposeAsync();
        }

        Environment.Exit(0);
    }
}
