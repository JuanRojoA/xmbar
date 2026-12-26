using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Xmbar.App.Interop;

/// <summary>
/// The system's desktop acrylic for a window that never takes focus. The stock backdrop turns
/// solid while its window is inactive, which such a window always is.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "Losing the window disposes of the controller")]
internal sealed partial class ActiveAcrylic : SystemBackdrop
{
    private DesktopAcrylicController? _controller;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        var isLight = root.Content is FrameworkElement { ActualTheme: ElementTheme.Light };
        _controller = new DesktopAcrylicController();
        _controller.SetSystemBackdropConfiguration(
            new SystemBackdropConfiguration
            {
                IsInputActive = true,
                Theme = isLight ? SystemBackdropTheme.Light : SystemBackdropTheme.Dark,
            }
        );
        _controller.AddSystemBackdropTarget(target);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        _controller?.RemoveSystemBackdropTarget(target);
        _controller?.Dispose();
        _controller = null;
    }
}
