using Xmbar.Core;
using Xmbar.Core.Bluetooth;

namespace Xmbar.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var isVerbose = args.Contains("-v");
        string[] words = [.. args.Where(arg => arg != "-v")];
        if (words is [] or ["help" or "-h" or "--help", ..])
        {
            Console.WriteLine(Command.Help);
            return 0;
        }

        try
        {
            await RunAsync(words[0], words[1..], isVerbose);
            return 0;
        }
        catch (SonyException ex)
        {
            await Console.Error.WriteLineAsync($"error: {ex.Message}");
            return 1;
        }
    }

    private static async Task RunAsync(string name, string[] args, bool isVerbose)
    {
        if (name == "list")
        {
            foreach (var paired in await FindPairedAsync())
            {
                Console.WriteLine($"{paired.Name, -20} {paired.Address}  {(paired.IsConnected ? "connected" : "")}");
            }

            return;
        }

        var command = Command.Find(name) ?? throw new SonyException($"Unknown command {name}. Try xmctl help");
        var all = await FindPairedAsync();
        var device = all.FirstOrDefault(paired => paired.IsConnected)
            ?? (all is [var first, ..] ? first : throw new SonyException("No paired Sony headset"));
        Action<string>? trace = isVerbose ? line => Console.Error.WriteLine($"  {line}") : null;
        await using var headset = await Headset.ConnectAsync(
            await device.OpenAsync(CancellationToken.None),
            trace: trace
        );
        await command.RunAsync(headset, args);
    }

    /// <summary>Any Sony headset or earbuds, not just the one the app is for.</summary>
    private static Task<IReadOnlyList<BluetoothHeadset>> FindPairedAsync() =>
        BluetoothRadio.FindPairedAsync(name =>
            name.Contains("WH-", StringComparison.OrdinalIgnoreCase)
            || name.Contains("WF-", StringComparison.OrdinalIgnoreCase)
        );
}
