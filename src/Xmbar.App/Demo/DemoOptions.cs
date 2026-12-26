using System.Globalization;
using Xmbar.Common;

namespace Xmbar.App.Demo;

/// <summary>Command-line options for looking at the UI without a headset, for work on it and screenshots.</summary>
/// <param name="State">--demo: what the made-up headset is like, see <see cref="DemoHeadsetService"/>.</param>
/// <param name="ShowsFlyout">--show: opens it at once.</param>
/// <param name="IsPinned">--pin: the flyout stays when something else gets the focus.</param>
/// <param name="ShowsApp">--app: opens the app window.</param>
/// <param name="ShowsShortcut">--demo-shortcut: opens the shortcut's settings.</param>
/// <param name="Popup">--demo-popup: what the mode popup says; "busy" for its ring.</param>
/// <param name="LowBattery">--demo-low: the level in the low-battery popup.</param>
/// <param name="IsLight">--light: the light theme, whatever Windows has.</param>
internal sealed record DemoOptions(
    string? State,
    bool ShowsFlyout,
    bool IsPinned,
    bool ShowsApp,
    bool ShowsShortcut,
    string? Popup,
    int? LowBattery,
    bool IsLight
)
{
    public static DemoOptions Parse(string[] args) =>
        new(
            State: CommandLine.Option(args, "--demo"),
            ShowsFlyout: CommandLine.Has(args, "--show"),
            IsPinned: CommandLine.Has(args, "--pin"),
            ShowsApp: CommandLine.Has(args, "--app"),
            ShowsShortcut: CommandLine.Has(args, "--demo-shortcut"),
            Popup: CommandLine.Option(args, "--demo-popup"),
            LowBattery: int.TryParse(
                CommandLine.Option(args, "--demo-low"),
                CultureInfo.InvariantCulture,
                out var level
            )
                ? level
                : null,
            IsLight: CommandLine.Has(args, "--light")
        );
}
