namespace Xmbar.App;

public readonly record struct BatteryReading(DateTime Time, int Level);

/// <summary>Reads what the tray writes to <see cref="BatteryFile"/>.</summary>
static class BatteryHistory
{
    const int MaxBytes = 64 * 1024; // about a month of all-day use
    static readonly TimeSpan Kept = TimeSpan.FromDays(8);

    /// <summary>The readings since <paramref name="start"/>, oldest first, in local time.</summary>
    public static List<BatteryReading> Read(DateTime start)
    {
        try
        {
            using var file = new FileStream(BatteryFile.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var readings = Parse(new StreamReader(file).ReadToEnd());
            var size = file.Length;
            file.Dispose();
            if (size > MaxBytes) Trim(readings);
            return [.. readings.Where(r => r.Time >= start)];
        }
        catch (IOException) { return []; } // none yet
        catch (UnauthorizedAccessException) { return []; }
    }

    static List<BatteryReading> Parse(string text)
    {
        var readings = new List<BatteryReading>();
        foreach (var line in text.Split('\n'))
            if (line.Split(' ') is [var time, var level] && long.TryParse(time, out var seconds) && seconds is > 0 and < 253402300800 && int.TryParse(level, out var l) && l is > 0 and <= 100)
                readings.Add(new(DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime, l));
        readings.Sort((a, b) => a.Time.CompareTo(b.Time)); // the clock may have been set back
        return readings;
    }

    static void Trim(List<BatteryReading> readings)
    {
        var from = DateTime.Now - Kept;
        var temp = BatteryFile.Path + ".new";
        File.WriteAllText(temp, string.Concat(readings.Where(r => r.Time >= from).Select(r => $"{new DateTimeOffset(r.Time).ToUnixTimeSeconds()} {r.Level}\n")));
        File.Move(temp, BatteryFile.Path, overwrite: true);
    }

    /// <summary>A made-up week, for --demo.</summary>
    public static List<BatteryReading> Demo(DateTime start)
    {
        (double Day, double Hours, int From, int To)[] sessions =
            [(0.4, 5, 84, 69), (1.38, 3, 66, 57), (1.62, 4, 57, 45), (2.4, 6, 41, 23), (3.36, 2, 100, 94), (3.6, 5, 94, 79), (5.45, 4, 71, 59)];
        var readings = new List<BatteryReading>();
        foreach (var (day, hours, from, to) in sessions)
            for (var m = 0; m <= hours * 60; m += 10)
                readings.Add(new(start.AddDays(day).AddMinutes(m), (int)Math.Round(from + (to - from) * m / (hours * 60))));
        for (var m = 90; m > 0; m -= 10) readings.Add(new(DateTime.Now.AddMinutes(-m), 87 + m / 20));
        return [.. readings.Where(r => r.Time < DateTime.Now)];
    }
}
