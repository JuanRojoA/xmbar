using Microsoft.Extensions.Time.Testing;
using Xmbar.Common;
using Xmbar.Tray;

namespace Xmbar.Tests.Tray;

public sealed class BatteryRecorderTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"xmbar-tests-{Guid.NewGuid():N}");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 5, 20, 18, 0, 0, TimeSpan.Zero));
    private readonly BatteryRecorder _recorder;

    public BatteryRecorderTests() => _recorder = new BatteryRecorder(Log, _time);

    private string Log => Path.Combine(_folder, "battery.txt");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Writes_changes_at_once_and_a_steady_level_now_and_then()
    {
        _recorder.Record(80);
        _time.Advance(TimeSpan.FromMinutes(1));
        _recorder.Record(80);
        _recorder.Record(79);
        _time.Advance(TimeSpan.FromMinutes(10));
        _recorder.Record(79);

        Assert.Equal([80, 79, 79], BatteryLog.Parse(File.ReadAllText(Log)).Select(reading => reading.Level));
    }

    [Fact]
    public void Tries_again_after_the_file_was_locked()
    {
        _recorder.Record(80);
        using (File.Open(Log, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            _recorder.Record(79);
        }

        _recorder.Record(79);

        Assert.Equal([80, 79], BatteryLog.Parse(File.ReadAllText(Log)).Select(reading => reading.Level));
    }

    [Fact]
    public void Writes_while_the_app_window_reads()
    {
        _recorder.Record(80);
        using var reader = new FileStream(Log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        _recorder.Record(79);

        Assert.Equal(2, File.ReadAllLines(Log).Length);
    }
}
