using Xmbar.Common;

namespace Xmbar.App.Demo;

/// <summary>A made-up week of battery readings.</summary>
internal static class DemoBattery
{
    private static readonly TimeSpan Step = TimeSpan.FromMinutes(10);

    private static readonly (double StartDay, double Hours, int From, int To)[] Sessions =
    [
        (0.4, 5, 84, 69),
        (1.38, 3, 66, 57),
        (1.62, 4, 57, 45),
        (2.4, 6, 41, 23),
        (3.36, 2, 100, 94),
        (3.6, 5, 94, 79),
        (5.45, 4, 71, 59),
    ];

    public static IReadOnlyList<BatteryReading> Week(DateTimeOffset start)
    {
        var now = DateTimeOffset.Now;
        var current = (StartDay: (now - start).TotalDays - 1.5 / 24, Hours: 1.4, From: 91, To: 87);
        return
        [
            .. Sessions
                .Append(current)
                .SelectMany(session => Read(start.AddDays(session.StartDay), session.Hours, session.From, session.To))
                .Where(reading => reading.Time < now)
                .OrderBy(reading => reading.Time),
        ];
    }

    private static IEnumerable<BatteryReading> Read(DateTimeOffset start, double hours, int from, int to)
    {
        var length = TimeSpan.FromHours(hours);
        for (var passed = TimeSpan.Zero; passed <= length; passed += Step)
        {
            yield return new BatteryReading(start + passed, (int)Math.Round(from + (to - from) * (passed / length)));
        }
    }
}
