using System.Globalization;
using Xmbar.Core;
using Xmbar.Core.Protocol;

namespace Xmbar.Cli;

/// <summary>What xmctl can do with a headset.</summary>
/// <param name="Usage">Its name and arguments, for the help.</param>
internal sealed record Command(string Usage, string Description, Func<Headset, string[], Task> RunAsync)
{
    private static readonly TimeSpan ListenAfterRaw = TimeSpan.FromSeconds(1.5);

    private static readonly Command[] All =
    [
        new("status", "everything the headset says", ShowStatusAsync),
        new("anc", "noise cancelling", (h, _) => SetNoiseAsync(h, nc => nc with { Mode = NoiseMode.NoiseCancelling })),
        new("ambient [1-20]", "ambient sound, at a level", SetAmbientAsync),
        new("off", "neither", (h, _) => SetNoiseAsync(h, nc => nc with { Mode = NoiseMode.Off })),
        new("voice on|off", "focus on voice, in ambient", (h, args) =>
        {
            var on = ParseSwitch(args);
            return SetNoiseAsync(h, nc => nc with { FocusOnVoice = on });
        }),
        new("eq [preset]", "show or pick the equalizer: off, heavy, custom-1, 0xa0...", UseEqualizerAsync),
        new("eq bands <b1>...<b10>", "its levels, 0 to 12; 6 is flat. Saved in Manual", UseEqualizerAsync),
        Switch("dsee", "DSEE Extreme", h => h.State.Dsee, (h, on) => h.SetDseeAsync(on)),
        Switch("stc", "Speak-to-Chat", h => h.State.SpeakToChat, (h, on) => h.SetSpeakToChatAsync(on)),
        Switch(
            "pause",
            "pause when taken off",
            h => h.State.PauseWhenTakenOff,
            (h, on) => h.SetPauseWhenTakenOffAsync(on)
        ),
        Switch(
            "poweroff",
            "turn off when taken off",
            h => h.State.PowerOffWhenTakenOff,
            (h, on) => h.SetPowerOffWhenTakenOffAsync(on)
        ),
        Switch(
            "switch",
            "switch to the device that starts playing",
            h => h.State.AutoSwitch,
            (h, on) => h.SetAutoSwitchAsync(on)
        ),
        new("play <name>", "play from that connected device", PlayFromAsync),
        new("watch", "print what the headset announces, until Ctrl+C", WatchAsync),
        new("raw <hex>[, <hex>...]", "send payloads and print the traffic; \"wait <ms>\" works too", SendRawAsync),
        new("raw2 <hex>[, <hex>...]", "the same on command table 2", SendRaw2Async),
    ];

    public static string Help { get; } =
        "xmctl [-v] <command>\n\n"
        + string.Concat(
            All.Prepend(new Command("list", "paired Sony headsets", (_, _) => Task.CompletedTask))
                .Select(command => $"  {command.Usage, -24}{command.Description}\n")
        )
        + "\n-v prints the traffic of any of them.";

    private string Name => Usage.Split(' ')[0];

    public static Command? Find(string name) => Array.Find(All, command => command.Name == name);

    /// <summary>The payloads and waits in what "raw" was given.</summary>
    internal static IEnumerable<(byte[] Payload, TimeSpan Wait)> ParseRaw(string text)
    {
        foreach (var step in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            yield return step.StartsWith("wait ", StringComparison.Ordinal)
                ? ([], TimeSpan.FromMilliseconds(ParseNumber(step["wait ".Length..])))
                : (Hex.Parse(step), TimeSpan.Zero);
        }
    }

    private static Command Switch(
        string name,
        string description,
        Func<Headset, bool?> read,
        Func<Headset, bool, Task> write
    ) => new($"{name} on|off", description, async (headset, args) =>
        {
            await write(headset, ParseSwitch(args));
            Console.WriteLine($"{name} {Describe(read(headset))}");
        });

    private static async Task ShowStatusAsync(Headset headset, string[] args)
    {
        await headset.RefreshAsync();
        await headset.RefreshDetailsAsync();
        var state = headset.State;
        var charging = state.Battery is { IsCharging: true } ? ", charging" : "";
        Print("battery", state.Battery is { } battery ? $"{battery.Level}%{charging}" : "?");
        Print("worn", state.IsWorn is { } isWorn ? (isWorn ? "yes" : "no") : "?");
        Print("noise", Describe(state.NoiseControl));
        Print("eq", Describe(state.Equalizer));
        Print("dsee", Describe(state.Dsee));
        Print("stc", Describe(state.SpeakToChat));
        Print("pause", Describe(state.PauseWhenTakenOff));
        Print("poweroff", Describe(state.PowerOffWhenTakenOff));
        Print("switch", Describe(state.AutoSwitch));
        foreach (var device in state.Devices ?? [])
        {
            Print("device", Describe(device));
        }

        Print("codec", state.Codec ?? "?");
        Print("firmware", state.Firmware ?? "?");

        static void Print(string name, string value) => Console.WriteLine($"{name, -10}{value}");
    }

    private static Task SetAmbientAsync(Headset headset, string[] args)
    {
        int? level = args is [var text, ..] ? ParseNumber(text) : null;
        return SetNoiseAsync(headset, nc =>
            nc with
            {
                Mode = NoiseMode.Ambient,
                AmbientLevel = level ?? nc.AmbientLevel,
            }
        );
    }

    /// <summary>Changes the current settings, and prints what the headset made of it.</summary>
    private static async Task SetNoiseAsync(Headset headset, Func<NoiseControl, NoiseControl> change)
    {
        await headset.ReadNoiseControlAsync();
        await headset.SetNoiseControlAsync(change(headset.State.NoiseControl ?? NoiseControl.Default));
        await headset.ReadNoiseControlAsync();
        Console.WriteLine(Describe(headset.State.NoiseControl));
    }

    private static async Task UseEqualizerAsync(Headset headset, string[] args)
    {
        if (args is ["bands", .. var levels])
        {
            await SetBandsAsync(headset, levels);
        }
        else if (args is [var name, ..])
        {
            var preset = EqualizerPreset.Find(name) ?? throw new SonyException($"Unknown preset {name}");
            await headset.SetEqualizerPresetAsync(preset.Id);
        }

        await headset.ReadEqualizerAsync();
        Console.WriteLine(Describe(headset.State.Equalizer));
    }

    private static Task SetBandsAsync(Headset headset, string[] levels) =>
        levels.Length == Equalizer.Frequencies.Count
            ? headset.SetEqualizerBandsAsync(EqualizerPreset.Manual.Id, [.. levels.Select(ParseNumber)])
            : throw new SonyException($"Give all {Equalizer.Frequencies.Count} levels");

    private static async Task PlayFromAsync(Headset headset, string[] args)
    {
        var name = string.Join(' ', args);
        await headset.ReadDevicesAsync();
        var device = headset.State.Devices?.FirstOrDefault(d =>
            d.Name.Contains(name, StringComparison.OrdinalIgnoreCase)
        )
            ?? throw new SonyException($"Not connected: {name}");
        await headset.PlayFromAsync(device.Address);
        await headset.ReadDevicesAsync();
        foreach (var connected in headset.State.Devices ?? [])
        {
            Console.WriteLine(Describe(connected));
        }
    }

    private static async Task WatchAsync(Headset headset, string[] args)
    {
        await headset.RefreshAsync();
        Print();
        headset.StateChanged += Print;
        headset.UnknownNotification += frame => PrintLine($"unknown: {frame}");
        await headset.Completion;

        void Print()
        {
            var state = headset.State;
            PrintLine($"{state.Battery?.Level}%  {Describe(state.NoiseControl)}  {Describe(state.Equalizer)}");
        }

        static void PrintLine(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss} {text}");
    }

    private static Task SendRawAsync(Headset headset, string[] args) =>
        SendRawAsync(headset, FrameType.Table1, string.Join(' ', args));

    private static Task SendRaw2Async(Headset headset, string[] args) =>
        SendRawAsync(headset, FrameType.Table2, string.Join(' ', args));

    private static async Task SendRawAsync(Headset headset, FrameType table, string text)
    {
        headset.Session.Trace += Console.WriteLine;
        foreach (var (payload, wait) in ParseRaw(text))
        {
            await (payload.Length > 0 ? headset.Session.SendAsync(payload, table) : Task.Delay(wait));
        }

        await Task.Delay(ListenAfterRaw);
    }

    private static bool ParseSwitch(string[] args) =>
        args switch
        {
            ["on"] => true,
            ["off"] => false,
            _ => throw new SonyException("Say on or off"),
        };

    private static int ParseNumber(string text) =>
        int.TryParse(text, CultureInfo.InvariantCulture, out var number)
            ? number
            : throw new SonyException($"Not a number: {text}");

    private static string Describe(bool? value) =>
        value switch
        {
            true => "on",
            false => "off",
            null => "?",
        };

    private static string Describe(NoiseControl? noise) =>
        noise switch
        {
            null or { Mode: NoiseMode.Unknown } => "?",
            { Mode: NoiseMode.NoiseCancelling } => "noise cancelling",
            { Mode: NoiseMode.Ambient } => $"ambient {noise.AmbientLevel}{(noise.FocusOnVoice ? ", voice" : "")}",
            _ => "off",
        };

    private static string Describe(Equalizer? equalizer) =>
        equalizer is null
            ? "?"
            : $"{EqualizerPreset.FromId(equalizer.Preset).Name} [{string.Join(' ', equalizer.Bands)}]";

    private static string Describe(ConnectedDevice device) => $"{device.Name}{(device.IsPlaying ? " (playing)" : "")}";
}
