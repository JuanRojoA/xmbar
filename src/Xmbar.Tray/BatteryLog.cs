using System.Text;
using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>Adds readings to <see cref="BatteryFile"/>. Win32 directly: FileStream would add to the process.</summary>
static unsafe class BatteryLog
{
    static int _level;
    static long _time;

    public static void Add(int level)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (level == _level && Math.Abs(now - _time) < BatteryFile.EverySeconds) return;
        var path = BatteryFile.Path;
        CreateDirectory(path[..path.LastIndexOf('\\')], 0);
        var file = CreateFile(path, FILE_APPEND_DATA, FILE_SHARE_ALL, 0, OPEN_ALWAYS, 0, 0);
        if (file == -1) return; // the next reading tries again
        var line = Encoding.ASCII.GetBytes($"{now} {level}\n");
        fixed (byte* p = line)
            if (WriteFile(file, p, line.Length, out _, 0) != 0) (_level, _time) = (level, now);
        CloseHandle(file);
    }
}
