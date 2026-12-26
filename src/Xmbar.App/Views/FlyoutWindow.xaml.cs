using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.Controls;
using Xmbar.App.Animation;
using Xmbar.App.Interop;
using Xmbar.ViewModels;
using VirtualKey = Windows.System.VirtualKey;

namespace Xmbar.App.Views;

/// <summary>
/// The panel above the tray icon. The window is as tall as its content and grows and shrinks with
/// it, the bottom edge in place. It hides as soon as something else gets the focus.
/// </summary>
public sealed partial class FlyoutWindow : Window
{
    private const int Gap = 12; // to the edges of the work area, in XAML units

    /// <summary>A click on the tray icon first deactivates the open flyout. It mustn't open it again.</summary>
    private static readonly TimeSpan SameClick = TimeSpan.FromMilliseconds(300);

    private readonly bool _staysOpen;
    private readonly Tween _height;
    private readonly Entrance _entrance;
    private readonly ForegroundWatch _foreground;

    private PointInt32? _icon;
    private bool _isOpen;
    private long _hiddenAt;
    private int _left;
    private int _bottom;
    private int _width;

    /// <param name="staysOpen">Keeps it open without the focus, for screenshots.</param>
    public FlyoutWindow(HeadsetViewModel viewModel, bool staysOpen)
    {
        ViewModel = viewModel;
        _staysOpen = staysOpen;
        InitializeComponent();
        Bindings.Update(); // or it would wait for the window to be activated

        _height = new Tween(TimeSpan.FromMilliseconds(250), Resize);
        _entrance = new Entrance(
            Root,
            distance: 14,
            slide: TimeSpan.FromMilliseconds(280),
            fade: TimeSpan.FromMilliseconds(180)
        );
        _foreground = new ForegroundWatch(this.Handle, lost: Hide);
        SetUpFrame();

        Root.SizeChanged += Root_SizeChanged;
        Settings.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) => FocusModes());
        Activated += Window_Activated;
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
    }

    /// <summary>The button for the app window was clicked.</summary>
    public event Action? AppRequested;

    public HeadsetViewModel ViewModel { get; }

    /// <param name="icon">Where the tray icon is, for the screen to open on; null for the main one.</param>
    public void Toggle(PointInt32? icon)
    {
        if (_isOpen)
        {
            Hide();
        }
        else if (TimeSpan.FromMilliseconds(Environment.TickCount64 - _hiddenAt) > SameClick)
        {
            _icon = icon;
            Show();
        }
    }

    private void SetUpFrame()
    {
        AppWindow.Title = "xmbar";
        SystemBackdrop = new DesktopAcrylicBackdrop();
        this.MakePanel(hasBorder: true);

        // While the window grows, its content is a frame behind. This puts Mica there, close to the
        // panel's color, instead of black.
        PInvoke.DwmExtendFrameIntoClientArea(
            this.Handle,
            new MARGINS
            {
                cxLeftWidth = -1,
                cxRightWidth = -1,
                cyTopHeight = -1,
                cyBottomHeight = -1,
            }
        );
        this.SetFrameAttribute(
            DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE,
            Root.ActualTheme == ElementTheme.Dark ? 1 : 0
        );
        this.SetFrameAttribute(
            DWMWINDOWATTRIBUTE.DWMWA_SYSTEMBACKDROP_TYPE,
            (int)DWM_SYSTEMBACKDROP_TYPE.DWMSBT_MAINWINDOW
        );
    }

    private void Show()
    {
        ViewModel.IsActive = true;
        Root.Measure(new Size(Root.Width, double.PositiveInfinity));
        Place(Root.DesiredSize.Height, animate: false);
        AppWindow.Show(activateWindow: true);
        this.BringToFront();
        _isOpen = true;
        if (!_staysOpen)
        {
            _foreground.Start();
        }

        _entrance.Play();
        FocusModes();
    }

    private void Hide()
    {
        if (!_isOpen)
        {
            return;
        }

        _isOpen = false;
        _hiddenAt = Environment.TickCount64;
        _foreground.Stop();
        AppWindow.Hide();
        ViewModel.IsActive = false;
    }

    /// <summary>Lets the arrow keys work at once.</summary>
    private void FocusModes()
    {
        if (_isOpen && ViewModel.HasSettings)
        {
            // Once laid out: before that, it can't take the focus.
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Modes.FocusSelected);
        }
    }

    /// <summary>Sizes the window for its content and puts it in the corner, above the taskbar.</summary>
    private void Place(double contentHeight, bool animate)
    {
        var display = _icon is { } icon
            ? DisplayArea.GetFromPoint(icon, DisplayAreaFallback.Primary)
            : DisplayArea.Primary;
        var area = display.WorkArea;
        var scale = Root.XamlRoot?.RasterizationScale ?? this.Scale;
        var gap = (int)(Gap * scale);

        // The invisible borders Windows keeps around the content: left, right and below
        var frameWidth = AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var frameHeight = AppWindow.Size.Height - AppWindow.ClientSize.Height;

        _width = (int)Math.Round(Root.Width * scale) + frameWidth;
        _left = area.X + area.Width - gap - _width + frameWidth / 2;
        _bottom = area.Y + area.Height - gap + frameHeight;
        _height.To((int)Math.Round(contentHeight * scale) + frameHeight, animate);
    }

    private void Resize(double height)
    {
        var rounded = (int)Math.Round(height);
        AppWindow.MoveAndResize(new RectInt32(_left, _bottom - rounded, _width, rounded));
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_isOpen && Math.Abs(e.NewSize.Height - e.PreviousSize.Height) > 0.5)
        {
            // While the ambient settings open or close, the height is already moving.
            Place(e.NewSize.Height, animate: !AmbientSettings.IsMoving);
        }
    }

    private void Window_Activated(object sender, WindowActivatedEventArgs e)
    {
        if (e.WindowActivationState == WindowActivationState.Deactivated && !_staysOpen)
        {
            Hide();
        }
    }

    private void Root_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            Hide();
        }
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        AppRequested?.Invoke();
    }
}
