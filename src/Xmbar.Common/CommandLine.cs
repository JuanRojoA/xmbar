namespace Xmbar.Common;

/// <summary>Finds "--name value" among a program's arguments.</summary>
public static class CommandLine
{
    public static bool Has(string[] args, string name) => Array.IndexOf(args, name) >= 0;

    public static string? Option(string[] args, string name)
    {
        var at = Array.IndexOf(args, name);
        return at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
    }
}
