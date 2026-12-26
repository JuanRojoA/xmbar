using System.Globalization;

namespace Xmbar.Common;

/// <summary>What the tray tells the flyout process when it starts it.</summary>
/// <param name="Tray">The window that takes <see cref="TrayMessages"/>.</param>
/// <param name="Device">The headset's Bluetooth address; 0 if there's none.</param>
/// <param name="Settings">What the last flyout process handed over, to open with. No spaces.</param>
public sealed record FlyoutLaunch(nint Tray, ulong Device, string? Settings)
{
    public const string ExeName = "xmbar-flyout.exe";

    public string ToArguments()
    {
        var arguments = string.Create(CultureInfo.InvariantCulture, $"--tray {Tray} --device {Device:X}");
        return Settings is null ? arguments : $"{arguments} --settings {Settings}";
    }

    /// <returns>Null when it wasn't the tray that started this process.</returns>
    public static FlyoutLaunch? Parse(string[] args)
    {
        if (!nint.TryParse(CommandLine.Option(args, "--tray"), CultureInfo.InvariantCulture, out var tray))
        {
            return null;
        }

        _ = ulong.TryParse(
            CommandLine.Option(args, "--device"),
            NumberStyles.HexNumber,
            CultureInfo.InvariantCulture,
            out var device
        );
        return new FlyoutLaunch(tray, device, CommandLine.Option(args, "--settings"));
    }
}
