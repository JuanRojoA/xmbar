using System.Globalization;
using Xmbar.Common;

namespace Xmbar.App;

/// <summary>What went wrong, for looking into later: %LOCALAPPDATA%\xmbar\xmbar.log.</summary>
internal static class Log
{
    private static readonly string FilePath = Path.Combine(AppFolder.Path, "xmbar.log");
    private static readonly Lock Writing = new();

    public static void Write(string text)
    {
        lock (Writing)
        {
            Directory.CreateDirectory(AppFolder.Path);
            File.AppendAllText(
                FilePath,
                string.Create(CultureInfo.InvariantCulture, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}\n")
            );
        }
    }
}
