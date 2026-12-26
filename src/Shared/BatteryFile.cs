namespace Xmbar;

/// <summary>
/// The battery history: the tray adds a line for each reading, the app window draws them.
/// A line is the Unix time in seconds, a space and the level.
/// </summary>
static class BatteryFile
{
    public static string Path => $@"{Environment.GetEnvironmentVariable("LOCALAPPDATA")}\xmbar\battery.txt";

    /// <summary>A steady level is written this often, to tell it from not knowing.</summary>
    public const int EverySeconds = 9 * 60; // just under the tray's timer
    /// <summary>Readings further apart have a stretch without the headset, or with the PC asleep, between them.</summary>
    public const int GapSeconds = 25 * 60;
}
