using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics;
using Xmbar.App.Interop;
using Xmbar.ViewModels;

namespace Xmbar.App.Views;

/// <summary>Picks the keys and modes for the noise-control shortcut. Changes apply at once.</summary>
public sealed partial class ShortcutWindow : Window
{
    private const double Width = 400;

    private readonly KeyRecorder _recorder = new();

    public ShortcutWindow(ShortcutViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Bindings.Update();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Bar);
        var presenter = (OverlappedPresenter)AppWindow.Presenter;
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;

        _recorder.Recorded += keys =>
        {
            _recorder.Stop();
            ViewModel.StopRecording(keys);
        };
        Settings.SizeChanged += (_, _) => FitContent();
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                CancelRecording();
            }
        };
        Closed += (_, _) => CancelRecording();
    }

    public ShortcutViewModel ViewModel { get; }

    /// <summary>Shows it in the middle of the main screen, or brings it to the front.</summary>
    public void Open()
    {
        if (!AppWindow.IsVisible)
        {
            FitContent();
            var area = DisplayArea.Primary.WorkArea;
            var size = AppWindow.Size;
            AppWindow.Move(
                new PointInt32(area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2)
            );
        }

        this.BringToFront();
    }

    /// <summary>Not with ResizeClient, which adds the height of the title bar we draw ourselves.</summary>
    private void FitContent()
    {
        var scale = this.Scale;
        Root.Measure(new Size(Width, double.PositiveInfinity));
        var frameWidth = AppWindow.Size.Width - AppWindow.ClientSize.Width;
        var frameHeight = AppWindow.Size.Height - AppWindow.ClientSize.Height;
        AppWindow.Resize(
            new SizeInt32(
                (int)(Width * scale) + frameWidth,
                (int)Math.Ceiling(Root.DesiredSize.Height * scale) + frameHeight
            )
        );
    }

    private void Keys_Click(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.IsRecording)
        {
            ViewModel.StartRecording();
            _recorder.Start();
        }
    }

    private void Keys_LostFocus(object sender, RoutedEventArgs e) => CancelRecording();

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        _recorder.Stop();
        ViewModel.Clear();
    }

    private void CancelRecording()
    {
        _recorder.Stop();
        ViewModel.StopRecording();
    }
}
