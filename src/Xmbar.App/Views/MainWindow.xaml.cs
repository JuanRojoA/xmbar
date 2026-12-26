using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using Windows.System;
using Xmbar.App.Controls;
using Xmbar.App.Interop;
using Xmbar.Common;
using Xmbar.ViewModels;

namespace Xmbar.App.Views;

/// <summary>
/// The full app: every setting on one page. It has the headset's control link only while it's the
/// active window, so leaving it open doesn't keep the phone app out.
/// </summary>
public sealed partial class MainWindow : Window
{
    private static readonly SizeInt32 DefaultSize = new(1000, 720); // in XAML units, like the next
    private static readonly SizeInt32 MinimumSize = new(820, 480);

    private readonly Func<DateTimeOffset, IReadOnlyList<BatteryReading>> _readHistory;
    private int? _chartedLevel;
    private bool _hasOpened;

    /// <param name="readHistory">Gives the battery readings since a time, oldest first.</param>
    public MainWindow(HeadsetViewModel viewModel, Func<DateTimeOffset, IReadOnlyList<BatteryReading>> readHistory)
    {
        ViewModel = viewModel;
        _readHistory = readHistory;
        InitializeComponent();
        Bindings.Update(); // or it would wait for the window to be activated

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "xmbar.ico"));
        MatchCaptionButtons();
        Root.ActualThemeChanged += (_, _) => MatchCaptionButtons();

        BatteryWeek.Pointed += reading => ReadingText.Text = reading;
        ViewModel.PropertyChanged += OnViewModelChanged;
        Activated += Window_Activated;
        Closed += Window_Closed;
    }

    public event Action? ShortcutRequested;

    public HeadsetViewModel ViewModel { get; }

    public ShortcutViewModel Shortcut { get; } = new(new ShortcutSettings());

    /// <summary>What the headset says now; it goes at the end of the chart.</summary>
    private int? CurrentLevel => ViewModel is { IsConnected: true, HasBattery: true } ? ViewModel.BatteryLevel : null;

    /// <summary>Brings the window to the front.</summary>
    /// <param name="near">A window on the screen to open on. After that it stays where it's put.</param>
    public void Open(WindowId near)
    {
        if (_hasOpened)
        {
            if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
            {
                presenter.Restore();
            }

            this.BringToFront();
            return;
        }

        _hasOpened = true;
        PlaceOn(DisplayArea.GetFromWindowId(near, DisplayAreaFallback.Primary).WorkArea);
        this.BringToFront();
        Modes.FocusSelected();
    }

    /// <summary>The headset fades while it's away.</summary>
    internal static double PictureOpacity(bool isAway) => isAway ? 0.4 : 1;

    private void PlaceOn(RectInt32 area)
    {
        AppWindow.Move(new PointInt32(area.X, area.Y)); // there first: the scale is that screen's
        var scale = this.Scale;
        var width = Math.Min((int)(DefaultSize.Width * scale), area.Width);
        var height = Math.Min((int)(DefaultSize.Height * scale), area.Height);
        AppWindow.MoveAndResize(
            new RectInt32(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height)
        );

        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.PreferredMinimumWidth = (int)(MinimumSize.Width * scale);
        presenter.PreferredMinimumHeight = (int)(MinimumSize.Height * scale);
    }

    private void MatchCaptionButtons() =>
        AppWindow.TitleBar.PreferredTheme =
            Root.ActualTheme == ElementTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;

    private void ShowBatteryWeek()
    {
        _chartedLevel = CurrentLevel;
        var readings = _readHistory(BatteryChart.FirstDay);
        BatteryWeek.Show(
            _chartedLevel is { } level ? [.. readings, new BatteryReading(DateTimeOffset.Now, level)] : readings
        );
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (CurrentLevel != _chartedLevel)
        {
            ShowBatteryWeek();
        }
    }

    private void Window_Activated(object sender, WindowActivatedEventArgs e)
    {
        var isActive = e.WindowActivationState != WindowActivationState.Deactivated;
        if (isActive)
        {
            // Either may have changed since.
            ShowBatteryWeek();
            Shortcut.Refresh();
        }

        ViewModel.IsActive = isActive;
    }

    private void Window_Closed(object sender, WindowEventArgs e)
    {
        // Nothing may touch the controls from here on.
        Activated -= Window_Activated;
        ViewModel.PropertyChanged -= OnViewModelChanged;
        Bindings.StopTracking();
        ViewModel.Dispose();
    }

    private void AwayAction_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsInUse)
        {
            ViewModel.Retry();
        }
        else
        {
            _ = Launcher.LaunchUriAsync(new Uri("ms-settings:bluetooth"));
        }
    }

    private void ChangeShortcut_Click(object sender, RoutedEventArgs e) => ShortcutRequested?.Invoke();
}
