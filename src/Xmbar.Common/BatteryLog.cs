using System.Globalization;

namespace Xmbar.Common;

public readonly record struct BatteryReading(DateTimeOffset Time, int Level);

/// <summary>
/// The battery history as a file: the tray adds a line for each reading, the app window draws
/// them. A line is the Unix time in seconds, a space and the level.
/// </summary>
public static class BatteryLog
{
    /// <summary>Readings further apart have a stretch without the headset, or with the PC asleep, between them.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(25);

    public static string FilePath { get; } = Path.Combine(AppFolder.Path, "battery.txt");

    public static string Format(BatteryReading reading) =>
        string.Create(CultureInfo.InvariantCulture, $"{reading.Time.ToUnixTimeSeconds()} {reading.Level}\n");

    /// <summary>The readings, oldest first. Lines that aren't one are skipped.</summary>
    public static List<BatteryReading> Parse(string text)
    {
        var readings = new List<BatteryReading>();
        foreach (var line in text.AsSpan().EnumerateLines())
        {
            if (TryParse(line, out var reading))
            {
                readings.Add(reading);
            }
        }

        readings.Sort((a, b) => a.Time.CompareTo(b.Time)); // the clock may have been set back
        return readings;
    }

    private static bool TryParse(ReadOnlySpan<char> line, out BatteryReading reading)
    {
        reading = default;
        var space = line.IndexOf(' ');
        if (
            space < 0
            || !long.TryParse(line[..space], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || !int.TryParse(line[(space + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var level)
            || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds()
            || level is < 1 or > 100
        )
        {
            return false;
        }

        reading = new BatteryReading(DateTimeOffset.FromUnixTimeSeconds(seconds), level);
        return true;
    }
}
