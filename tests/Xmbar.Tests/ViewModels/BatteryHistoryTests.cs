using System.Globalization;
using Microsoft.Extensions.Time.Testing;
using Xmbar.Common;
using Xmbar.ViewModels;

namespace Xmbar.Tests.ViewModels;

public sealed class BatteryHistoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 5, 20, 18, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.GetTempFileName();
    private readonly BatteryHistory _history;

    public BatteryHistoryTests() => _history = new BatteryHistory(_path, new FakeTimeProvider(Now));

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Reads_what_was_written_since_a_moment()
    {
        Write(new(Now.AddDays(-9), 50), new(Now.AddHours(-2), 80), new(Now.AddHours(-1), 79));

        Assert.Equal([80, 79], _history.Read(Now.AddDays(-1)).Select(reading => reading.Level));
    }

    [Fact]
    public void Without_a_log_there_are_no_readings()
    {
        File.Delete(_path);

        Assert.Empty(_history.Read(DateTimeOffset.MinValue));
    }

    [Fact]
    public void Reads_while_the_tray_has_it_open()
    {
        Write(new BatteryReading(Now, 80));
        using var tray = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);

        Assert.Single(_history.Read(DateTimeOffset.MinValue));
    }

    [Fact]
    public void Shortens_a_long_log_to_the_last_8_days()
    {
        var month = Enumerable.Range(0, 6 * 24 * 40).Select(i => new BatteryReading(Now.AddMinutes(-10 * i), 50));
        Write([.. month]);
        Assert.True(new FileInfo(_path).Length > 64 * 1024);

        var shown = _history.Read(Now.AddDays(-7));

        var kept = BatteryLog.Parse(File.ReadAllText(_path));
        Assert.Equal((6 * 24 * 7) + 1, shown.Count);
        Assert.Equal((6 * 24 * 8) + 1, kept.Count);
        Assert.False(File.Exists(_path + ".new"));
    }

    [Fact]
    public void Skips_lines_that_arent_readings_and_sorts_the_rest()
    {
        const string text = "200 80\n100 81\r\nnonsense\n300\n300 0\n300 101\n-5 50\n99999999999999 50\n 300 50\n300 5";

        var readings = BatteryLog.Parse(text);

        Assert.Equal(
            ["100 81", "200 80"],
            readings
                .Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Time.ToUnixTimeSeconds()} {r.Level}"))
                .Take(2)
        );
        Assert.Equal(3, readings.Count); // and "300 5", the last line, still being written or not
    }

    [Fact]
    public void Splits_where_the_headset_was_away()
    {
        BatteryReading[] readings =
        [
            new(Now, 80),
            new(Now.AddMinutes(10), 79),
            new(Now.AddMinutes(35), 78), // exactly the longest there can be between two
            new(Now.AddMinutes(61), 70),
        ];

        Assert.Equal([3, 1], BatteryHistory.SplitAtGaps(readings).Select(stretch => stretch.Count));
        Assert.Empty(BatteryHistory.SplitAtGaps([]));
    }

    private void Write(params BatteryReading[] readings) =>
        File.WriteAllText(_path, string.Concat(readings.Select(BatteryLog.Format)));
}
