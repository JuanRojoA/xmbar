using Microsoft.UI.Xaml;
using Windows.UI.ViewManagement;

namespace Xmbar.App.Animation;

internal static class Motion
{
    private static readonly UISettings Settings = new();

    /// <summary>"Animation effects" in Windows' accessibility settings.</summary>
    public static bool IsEnabled => Settings.AnimationsEnabled;

    /// <summary>
    /// Whether a change to an element should animate: only when someone sees it. A window about to
    /// open gets its content in place first.
    /// </summary>
    public static bool IsWantedFor(UIElement element) => IsEnabled && element.XamlRoot is { IsHostVisible: true };
}
