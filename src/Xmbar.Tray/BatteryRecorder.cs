using Xmbar.Common;

namespace Xmbar.Tray;

/// <summary>Adds readings to <see cref="BatteryLog"/>.</summary>
/// <param name="path">The log; other than the usual one in tests.</param>
internal sealed class BatteryRecorder(string? path = null, TimeProvider? time = null)
{
    /// <summary>
    /// A steady level is written this often, to tell it from not knowing. Just under how often the
    /// battery is read.
    /// </summary>
    private static readonly TimeSpan SteadyInterval = TimeSpan.FromMinutes(9);

    private readonly string _path = path ?? BatteryLog.FilePath;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private BatteryReading _last;

    public void Record(int level)
    {
        var reading = new BatteryReading(_time.GetUtcNow(), level);
        if (level == _last.Level && (reading.Time - _last.Time).Duration() < SteadyInterval)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.AppendAllText(_path, BatteryLog.Format(reading));
            _last = reading;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The next reading tries again.
        }
    }
}
