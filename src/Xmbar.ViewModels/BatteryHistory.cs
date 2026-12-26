using Xmbar.Common;

namespace Xmbar.ViewModels;

/// <summary>The last seven days of what the tray writes to <see cref="BatteryLog"/>.</summary>
/// <param name="path">The log; other than the usual one in tests.</param>
public sealed class BatteryHistory(string? path = null, TimeProvider? time = null)
{
    public const int Days = 7;

    private const int MaxLength = 64 * 1024; // about a month of all-day use

    private static readonly TimeSpan Kept = TimeSpan.FromDays(Days + 1);

    private readonly string _path = path ?? BatteryLog.FilePath;
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>The readings since <paramref name="start"/>, oldest first. Shortens a log that has grown too long.</summary>
    public IReadOnlyList<BatteryReading> Read(DateTimeOffset start)
    {
        if (ReadShared() is not { } text)
        {
            return []; // none yet
        }

        var readings = BatteryLog.Parse(text);
        if (text.Length > MaxLength)
        {
            Trim(readings);
        }

        return [.. readings.Where(reading => reading.Time >= start)];
    }

    /// <summary>
    /// Splits readings where there's a gap: the headset was off or away, and nobody knows its level.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<BatteryReading>> SplitAtGaps(IReadOnlyList<BatteryReading> readings)
    {
        var stretches = new List<List<BatteryReading>>();
        foreach (var reading in readings)
        {
            if (stretches is [.., var current] && reading.Time - current[^1].Time <= BatteryLog.MaxGap)
            {
                current.Add(reading);
            }
            else
            {
                stretches.Add([reading]);
            }
        }

        return stretches;
    }

    /// <summary>Reads while the tray may be writing.</summary>
    private string? ReadShared()
    {
        try
        {
            using var file = new FileStream(
                _path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete
            );
            using var reader = new StreamReader(file);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Trim(List<BatteryReading> readings)
    {
        var oldest = _time.GetUtcNow() - Kept;
        var shorter = _path + ".new";
        try
        {
            File.WriteAllText(
                shorter,
                string.Concat(readings.Where(reading => reading.Time >= oldest).Select(BatteryLog.Format))
            );
            File.Move(shorter, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The tray is writing to it; there's always a next time.
        }
    }
}
