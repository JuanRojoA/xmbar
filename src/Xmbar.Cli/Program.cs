using Xmbar.Core;

var argList = args.ToList();
var verbose = argList.Remove("-v");
if (argList.Count == 0 || argList[0] is "-h" or "--help" or "help")
{
    Console.WriteLine("""
        xmctl [-v] <command>

          list                     paired Sony headsets
          status                   battery, noise control, EQ, DSEE, codec, firmware
          anc | ambient [1-20] | off
          voice on|off             focus on voice (ambient)
          eq                       show EQ
          eq <preset>              off, bright, heavy, custom-1, 0xa0 ...
          eq bands b1..b10         raw 0-12 (6 = flat)
          dsee on|off
          stc on|off               speak-to-chat
          pause on|off             pause when taken off
          poweroff on|off          turn off when taken off
          switch on|off            switch to the device that starts playing
          play <name>              play from that connected device
          raw <hex>                send payload, print replies for 3 s
          raw2 <hex>               same, on command table 2
          watch                    print notifications until Ctrl+C
        """);
    return 0;
}

try
{
    var headsets = await RfcommTransport.FindPairedAsync(n => n.Contains("WH-", StringComparison.OrdinalIgnoreCase) || n.Contains("WF-", StringComparison.OrdinalIgnoreCase));
    if (argList[0] == "list")
    {
        foreach (var h in headsets) Console.WriteLine($"{h.Name,-20} {h.AddressText}  {(h.Connected ? "connected" : "")}");
        return 0;
    }

    var target = headsets.FirstOrDefault(h => h.Connected) ?? headsets.FirstOrDefault()
        ?? throw new SonyException("No paired Sony headset");
    Action<string>? trace = verbose ? s => Console.Error.WriteLine($"  {s}") : null;
    await using var hs = await Headset.ConnectAsync(target.Address, trace);

    switch (argList[0])
    {
        case "status":
            await hs.RefreshAsync();
            var s = await hs.RefreshDetailsAsync();
            Console.WriteLine($"{target.Name} ({target.AddressText})");
            Console.WriteLine($"  battery   {(s.Battery is { } b ? $"{b.Level}%{(b.Charging ? " charging" : "")}" : "?")}");
            Console.WriteLine($"  worn      {(s.Worn switch { true => "yes", false => "no", null => "?" })}");
            Console.WriteLine($"  noise     {Describe(s.NoiseControl)}");
            Console.WriteLine($"  eq        {(s.Equalizer is { } e ? $"{e.PresetName} [{string.Join(' ', e.Bands)}]" : "?")}");
            Console.WriteLine($"  dsee      {OnOff(s.Dsee)}");
            Console.WriteLine($"  stc       {OnOff(s.SpeakToChat)}");
            Console.WriteLine($"  pause     {OnOff(s.PauseWhenTakenOff)}");
            Console.WriteLine($"  poweroff  {OnOff(s.PowerOffWhenTakenOff)}");
            Console.WriteLine($"  switch    {OnOff(s.AutoSwitch)}");
            foreach (var d in s.Devices ?? []) Console.WriteLine($"  device    {d.Name}{(d.Playing ? " (playing)" : "")}");
            Console.WriteLine($"  codec     {s.Codec ?? "?"}");
            Console.WriteLine($"  firmware  {s.Firmware ?? "?"}");
            break;

        case "anc":
            await hs.SetNoiseControlAsync(await CurrentNc() with { Mode = NoiseMode.NoiseCancelling });
            Console.WriteLine(Describe(await hs.GetNoiseControlAsync()));
            break;
        case "off":
            await hs.SetNoiseControlAsync(await CurrentNc() with { Mode = NoiseMode.Off });
            Console.WriteLine(Describe(await hs.GetNoiseControlAsync()));
            break;
        case "ambient":
            var nc = await CurrentNc();
            var level = argList.Count > 1 ? int.Parse(argList[1]) : nc.AmbientLevel;
            await hs.SetNoiseControlAsync(nc with { Mode = NoiseMode.Ambient, AmbientLevel = level });
            Console.WriteLine(Describe(await hs.GetNoiseControlAsync()));
            break;
        case "voice":
            await hs.SetNoiseControlAsync(await CurrentNc() with { FocusOnVoice = Arg(1) == "on" });
            Console.WriteLine(Describe(await hs.GetNoiseControlAsync()));
            break;

        case "eq" when argList.Count == 1:
            var eq = await hs.GetEqualizerAsync();
            Console.WriteLine($"{eq.PresetName} [{string.Join(' ', eq.Bands)}]");
            break;
        case "eq" when Arg(1) == "bands":
            var eqb = await Xm(hs.SetEqualizerBandsAsync(argList.Skip(2).Select(int.Parse).ToArray()), hs.GetEqualizerAsync);
            Console.WriteLine($"{eqb.PresetName} [{string.Join(' ', eqb.Bands)}]");
            break;
        case "eq":
            var preset = EqPresets.Parse(argList[1]) ?? throw new SonyException($"Unknown preset {argList[1]}");
            var eqp = await Xm(hs.SetEqualizerPresetAsync(preset), hs.GetEqualizerAsync);
            Console.WriteLine($"{eqp.PresetName} [{string.Join(' ', eqp.Bands)}]");
            break;

        case "dsee":
            await hs.SetDseeAsync(Arg(1) == "on");
            Console.WriteLine($"dsee {OnOff(await hs.GetDseeAsync())}");
            break;
        case "pause":
            await hs.SetPauseWhenTakenOffAsync(Arg(1) == "on");
            Console.WriteLine($"pause {OnOff(hs.State.PauseWhenTakenOff)}");
            break;

        case "poweroff":
            await hs.SetPowerOffWhenTakenOffAsync(Arg(1) == "on");
            Console.WriteLine($"poweroff {OnOff(hs.State.PowerOffWhenTakenOff)}");
            break;

        case "switch":
            await hs.SetAutoSwitchAsync(Arg(1) == "on");
            Console.WriteLine($"switch {OnOff(hs.State.AutoSwitch)}");
            break;

        case "stc":
            await hs.SetSpeakToChatAsync(Arg(1) == "on");
            Console.WriteLine($"stc {OnOff(await hs.GetSpeakToChatAsync())}");
            break;

        case "play":
            var devices = await hs.GetDevicesAsync();
            var to = devices.FirstOrDefault(d => d.Name.Contains(Arg(1), StringComparison.OrdinalIgnoreCase)) ?? throw new SonyException($"Not connected: {Arg(1)}");
            await hs.PlayFromAsync(to.Address);
            foreach (var d in await hs.GetDevicesAsync()) Console.WriteLine($"{d.Name}{(d.Playing ? " (playing)" : "")}");
            break;

        case "raw" or "raw2":
            var table = argList[0] == "raw2" ? DataType.DataMdrNo2 : DataType.DataMdr;
            // "raw 66 19, wait 500, 68 19 01 01 00 00 0c 00 00, 66 19"
            var t0 = DateTime.Now;
            hs.Session.Notification += f => Console.WriteLine($"{(DateTime.Now - t0).TotalMilliseconds,6:0} <- {Hex.Format(f.Payload)}");
            foreach (var step in string.Join(" ", argList.Skip(1)).Split(',', StringSplitOptions.TrimEntries))
            {
                if (step.StartsWith("wait ")) { await Task.Delay(int.Parse(step[5..])); continue; }
                var bytes = Hex.Parse(step);
                Console.WriteLine($"{(DateTime.Now - t0).TotalMilliseconds,6:0} -> {Hex.Format(bytes)}");
                if (bytes[0] % 2 == 0 && bytes[0] is not (0x58 or 0x68 or 0xe8 or 0xf8 or 0x28))
                {
                    var reply = await hs.Session.RequestAsync(bytes, (byte)(bytes[0] + 1), bytes.Length > 1 ? bytes[1] : -1, type: table);
                    Console.WriteLine($"{(DateTime.Now - t0).TotalMilliseconds,6:0} <= {Hex.Format(reply.Payload)}");
                }
                else await hs.Session.SendAsync(bytes, type: table);
            }
            await Task.Delay(1500);
            break;

        case "watch":
            hs.StateChanged += st => Console.WriteLine($"{DateTime.Now:HH:mm:ss} battery {st.Battery?.Level}%  {Describe(st.NoiseControl)}  eq {st.Equalizer?.PresetName}");
            hs.UnknownNotification += f => Console.WriteLine($"{DateTime.Now:HH:mm:ss} ?? {Hex.Format(f.Payload)}");
            var done = new TaskCompletionSource();
            hs.Disconnected += () => done.TrySetResult();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; done.TrySetResult(); };
            await done.Task;
            break;

        default:
            throw new SonyException($"Unknown command {argList[0]}");
    }
    return 0;

    async Task<NoiseControl> CurrentNc() =>
        await Safe(hs.GetNoiseControlAsync) ?? hs.State.NoiseControl ?? new NoiseControl(NoiseMode.NoiseCancelling, 10, false);
}
catch (SonyException ex)
{
    Console.Error.WriteLine($"error: {ex.Message}");
    return 1;
}

string? Arg(int i) => i < argList.Count ? argList[i].ToLowerInvariant() : null;

static string OnOff(bool? v) => v switch { true => "on", false => "off", null => "?" };

static string Describe(NoiseControl? nc) => nc switch
{
    null or { Mode: NoiseMode.Unknown } => "?",
    { Mode: NoiseMode.NoiseCancelling } => "noise cancelling",
    { Mode: NoiseMode.Ambient } => $"ambient {nc.AmbientLevel}{(nc.FocusOnVoice ? " voice" : "")}",
    _ => "off",
};

static async Task<T?> Safe<T>(Func<Task<T>> f) where T : class
{
    try { return await f(); } catch (SonyException) { return null; }
}

static async Task<T> Xm<T>(Task first, Func<Task<T>> then)
{
    await first;
    return await then();
}
