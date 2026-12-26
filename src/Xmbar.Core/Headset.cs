using Windows.Devices.Bluetooth;

namespace Xmbar.Core;

/// <summary>
/// WH-1000XM6 command set (protocol V2, noise-control type 0x19, 10-band EQ).
/// Opcode notes come from Sony Device Center (MIT) and its Sound Connect captures.
/// </summary>
public sealed class Headset : IAsyncDisposable
{
    const byte NcType = 0x19;
    const byte EqType = 0x04;

    readonly ProtocolSession _session;

    public HeadsetState State { get; private set; } = new();

    /// <summary>Raised when the headset reports a change on its own (buttons, charger, app on phone).</summary>
    public event Action<HeadsetState>? StateChanged;
    public event Action<Frame>? UnknownNotification;
    public event Action? Disconnected;

    public ProtocolSession Session => _session;
    public bool IsConnected => _session.IsOpen;

    Headset(ProtocolSession session)
    {
        _session = session;
        _session.Notification += OnNotification;
        _session.Closed += () => Disconnected?.Invoke();
    }

    public static async Task<Headset> ConnectAsync(ulong address, Action<string>? trace = null, CancellationToken ct = default)
    {
        using var device = await BluetoothDevice.FromBluetoothAddressAsync(address)
            ?? throw new SonyDisconnectedException("Headset not found");
        return await ConnectAsync(device, trace, ct);
    }

    public static async Task<Headset> ConnectAsync(BluetoothDevice device, Action<string>? trace = null, CancellationToken ct = default, NoiseControl? last = null)
    {
        var transport = new RfcommTransport();
        await transport.ConnectAsync(device, ct);
        var session = new ProtocolSession(transport);
        if (trace is not null) session.Trace += trace;
        session.Start();
        // The last known mode settles what the headset won't tell while it's off the head.
        var headset = new Headset(session) { State = new HeadsetState { NoiseControl = last } };
        try
        {
            // Handshake: 00 00 -> 01. A headset busy with another multipoint host
            // ACKs but never answers; that link is unusable and must be reopened.
            await session.RequestAsync([0x00, 0x00], 0x01, timeout: TimeSpan.FromSeconds(2));
        }
        catch
        {
            await headset.DisposeAsync();
            throw;
        }
        return headset;
    }

    /// <summary>Reads everything the flyout shows.</summary>
    public async Task<HeadsetState> RefreshAsync()
    {
        await Try(GetWornAsync);
        await Try(GetNoiseControlAsync);
        await Try(GetBatteryAsync);
        await Try(GetEqualizerAsync);
        await Try(GetDseeAsync);
        await Try(GetSpeakToChatAsync);
        await Try(GetDevicesAsync);
        return State;
    }

    /// <summary>Reads what only the app window shows.</summary>
    public async Task<HeadsetState> RefreshDetailsAsync()
    {
        await Try(GetPauseWhenTakenOffAsync);
        await Try(GetPowerOffWhenTakenOffAsync);
        await Try(GetAutoSwitchAsync);
        await Try(GetCodecAsync);
        await Try(GetFirmwareAsync);
        return State;
    }

    static async Task Try<T>(Func<Task<T>> f)
    {
        try { await f(); } catch (SonyException) { }
    }

    // Battery: 22 00 -> 23 00 <level> <charging>
    public async Task<Battery> GetBatteryAsync()
    {
        var r = await _session.RequestAsync([0x22, 0x00], 0x23, 0x00);
        var battery = ParseBattery(r.Payload) ?? throw new SonyException("Malformed battery reply");
        Update(State with { Battery = battery });
        return battery;
    }

    // Worn: f2 10 -> f3 10 <0 = worn>; notifies f5 10 <changed> <0 = worn>
    public async Task<bool> GetWornAsync()
    {
        var r = await _session.RequestAsync([0xf2, 0x10], 0xf3, 0x10);
        if (r.Payload.Length < 3) throw new SonyException("Malformed wear reply");
        var worn = r.Payload[2] == 0;
        Update(State with { Worn = worn });
        return worn;
    }

    // Noise control: 66 19 -> 67 19 01 <effect> <ambient> <voice> <level> ...
    public async Task<NoiseControl> GetNoiseControlAsync()
    {
        if (State.Worn is null) try { await GetWornAsync(); } catch (SonyTimeoutException) { }
        var r = await _session.RequestAsync([0x66, NcType], 0x67, NcType);
        var nc = ReadNoiseControl(r.Payload) ?? throw new SonyException($"Malformed noise-control reply: {Hex.Format(r.Payload)}");
        Update(State with { NoiseControl = nc });
        return nc;
    }

    // 68 19 01 <effect> <ambient> <voice> <level> 00 00
    public async Task SetNoiseControlAsync(NoiseControl nc)
    {
        var level = (byte)Math.Clamp(nc.AmbientLevel, 1, 20);
        await _session.SendAsync(
        [
            0x68, NcType, 0x01,
            (byte)(nc.Mode == NoiseMode.Off ? 0 : 1),
            (byte)(nc.Mode == NoiseMode.Ambient ? 1 : 0),
            (byte)(nc.FocusOnVoice ? 1 : 0),
            level, 0x00, 0x00,
        ]);
        Update(State with { NoiseControl = nc with { AmbientLevel = level } });
    }

    public Task SetNoiseModeAsync(NoiseMode mode)
    {
        var current = State.NoiseControl ?? new NoiseControl(NoiseMode.NoiseCancelling, 20, false);
        return SetNoiseControlAsync(current with { Mode = mode });
    }

    // EQ: 56 04 -> 57 04 <preset> 0a <b1..b10> (raw 0..12, 6 = flat)
    public async Task<Equalizer> GetEqualizerAsync()
    {
        var r = await _session.RequestAsync([0x56, EqType], 0x57, EqType);
        var eq = ParseEqualizer(r.Payload) ?? throw new SonyException($"Malformed EQ reply: {Hex.Format(r.Payload)}");
        Update(State with { Equalizer = eq });
        return eq;
    }

    // 58 04 <preset> 00
    public async Task SetEqualizerPresetAsync(int preset)
    {
        await _session.SendAsync([0x58, EqType, (byte)preset, 0x00]);
        await GetEqualizerAsync();
    }

    // 58 04 <preset> <n> <b1..bn>: saves them in an editable preset and selects it
    public async Task SetEqualizerBandsAsync(IReadOnlyList<int> bands, int preset = EqPresets.Manual)
    {
        var payload = new List<byte> { 0x58, EqType, (byte)preset, (byte)bands.Count };
        payload.AddRange(bands.Select(b => (byte)Math.Clamp(b, 0, 12)));
        await _session.SendAsync([.. payload]);
        await GetEqualizerAsync();
    }

    // DSEE: e6 01 -> e7 01 <on>; set e8 01 <on>
    public async Task<bool> GetDseeAsync()
    {
        var r = await _session.RequestAsync([0xe6, 0x01], 0xe7, 0x01);
        if (r.Payload.Length < 3) throw new SonyException("Malformed DSEE reply");
        var on = r.Payload[2] != 0;
        Update(State with { Dsee = on });
        return on;
    }

    public async Task SetDseeAsync(bool on)
    {
        await _session.SendAsync([0xe8, 0x01, (byte)(on ? 1 : 0)]);
        Update(State with { Dsee = on });
    }

    // Speak-to-Chat: f6 0c -> f7 0c <0 = on>; set f8 0c <0 = on> 01
    public async Task<bool> GetSpeakToChatAsync()
    {
        var r = await _session.RequestAsync([0xf6, 0x0c], 0xf7, 0x0c);
        if (r.Payload.Length < 3) throw new SonyException("Malformed Speak-to-Chat reply");
        var on = r.Payload[2] == 0;
        Update(State with { SpeakToChat = on });
        return on;
    }

    public async Task SetSpeakToChatAsync(bool on)
    {
        await _session.SendAsync([0xf8, 0x0c, (byte)(on ? 0 : 1), 0x01]);
        Update(State with { SpeakToChat = on });
    }

    // Pause when taken off: f6 01 -> f7 01 <0 = on>; set f8 01 <0 = on>; notifies f9 01 <0 = on>
    public async Task<bool> GetPauseWhenTakenOffAsync()
    {
        var r = await _session.RequestAsync([0xf6, 0x01], 0xf7, 0x01);
        if (r.Payload.Length < 3) throw new SonyException("Malformed pause reply");
        var on = r.Payload[2] == 0;
        Update(State with { PauseWhenTakenOff = on });
        return on;
    }

    public async Task SetPauseWhenTakenOffAsync(bool on)
    {
        await _session.SendAsync([0xf8, 0x01, (byte)(on ? 0 : 1)]);
        await GetPauseWhenTakenOffAsync();
    }

    // Auto power-off: 26 05 -> 27 05 <10 = when taken off, 11 = never> 00; set 28 05, notifies 29 05
    // with the same. Other models also have timers here; the XM6 ignores them.
    public async Task<bool> GetPowerOffWhenTakenOffAsync()
    {
        var r = await _session.RequestAsync([0x26, 0x05], 0x27, 0x05);
        if (r.Payload.Length < 3) throw new SonyException("Malformed power-off reply");
        var on = r.Payload[2] == 0x10;
        Update(State with { PowerOffWhenTakenOff = on });
        return on;
    }

    public async Task SetPowerOffWhenTakenOffAsync(bool on)
    {
        await _session.SendAsync([0x28, 0x05, (byte)(on ? 0x10 : 0x11), 0x00]);
        await GetPowerOffWhenTakenOffAsync();
    }

    // Auto-switch, on command table 2: 36 01 -> 37 01 <1 = on>; 38 01 <1 = on> -> 39 01 <1 = on> <0 = done>
    public async Task<bool> GetAutoSwitchAsync()
    {
        var r = await _session.RequestAsync([0x36, 0x01], 0x37, 0x01, type: DataType.DataMdrNo2);
        if (r.Payload.Length < 3) throw new SonyException("Malformed auto-switch reply");
        var on = r.Payload[2] != 0;
        Update(State with { AutoSwitch = on });
        return on;
    }

    public async Task SetAutoSwitchAsync(bool on)
    {
        await _session.RequestAsync([0x38, 0x01, (byte)(on ? 1 : 0)], 0x39, 0x01, type: DataType.DataMdrNo2);
        await GetAutoSwitchAsync(); // refused, during a call for one: it stays as it was
    }

    // Connected devices, on command table 2: 36 02 -> 37 02 <n> n*(<address, 17 ascii> <slot, 0 = not
    // connected> <class, 3 bytes> <len> <name>) <slot playing>; notifies 39 02 with the same.
    // From mos9527/SonyHeadphonesClient by way of pkhr/multipoint-switcher.
    public async Task<IReadOnlyList<ConnectedDevice>> GetDevicesAsync()
    {
        var r = await _session.RequestAsync([0x36, 0x02], 0x37, 0x02, type: DataType.DataMdrNo2);
        var devices = ParseDevices(r.Payload) ?? throw new SonyException("Malformed device list");
        Update(State with { Devices = devices });
        return devices;
    }

    // 3c 01 <address> -> 3d 01 <0 = done> <address>
    public async Task PlayFromAsync(string address)
    {
        var r = await _session.RequestAsync([0x3c, 0x01, .. System.Text.Encoding.ASCII.GetBytes(address)], 0x3d, 0x01, type: DataType.DataMdrNo2);
        var result = r.Payload.Length > 2 ? r.Payload[2] : 0xff;
        if (result != 0) throw new SonyException(result switch
        {
            0x02 => "Can't switch devices during a call",
            0x03 => "That device has no audio connection to the headset",
            0x04 => "Can't switch devices while the voice assistant is active",
            _ => $"The headset refused to switch devices (0x{result:x2})",
        });
        if (State.Devices is { } devices)
            Update(State with { Devices = [.. devices.Select(d => d with { Playing = d.Address == address })] });
    }

    // Codec: 12 02 -> 13 02 <code>
    public async Task<string?> GetCodecAsync()
    {
        var r = await _session.RequestAsync([0x12, 0x02], 0x13);
        var codec = r.Payload.Length >= 3 ? r.Payload[2] switch
        {
            0x01 => "SBC",
            0x02 => "AAC",
            0x10 => "LDAC",
            0x20 => "aptX",
            0x21 => "aptX HD",
            var c => $"0x{c:x2}",
        } : null;
        Update(State with { Codec = codec });
        return codec;
    }

    // Firmware: 04 02 -> 05 02 <len> <ascii>
    public async Task<string> GetFirmwareAsync()
    {
        var r = await _session.RequestAsync([0x04, 0x02], 0x05);
        var fw = r.Payload.Length > 3 ? System.Text.Encoding.ASCII.GetString(r.Payload, 3, r.Payload.Length - 3) : "";
        Update(State with { Firmware = fw });
        return fw;
    }

    void OnNotification(Frame frame)
    {
        var p = frame.Payload;
        if (p.Length == 0) return;
        if (frame.Type == DataType.DataMdrNo2) // its opcodes mean other things
        {
            if (p[0] is 0x37 or 0x39 && ParseDevices(p) is { } devices) Update(State with { Devices = devices }, notify: true);
            else if (p[0] is 0x37 or 0x39 && p.Length >= 3 && p[1] == 0x01) Update(State with { AutoSwitch = p[2] != 0 }, notify: true);
            else UnknownNotification?.Invoke(frame);
            return;
        }
        switch (p[0])
        {
            case 0x23 or 0x25 when ParseBattery(p) is { } b:
                Update(State with { Battery = b }, notify: true);
                break;
            case 0xf5 when p.Length >= 4 && p[1] == 0x10:
                Update(State with { Worn = p[3] == 0 }, notify: true);
                break;
            case 0xf9 when p.Length >= 3 && p[1] == 0x01:
                Update(State with { PauseWhenTakenOff = p[2] == 0 }, notify: true);
                break;
            case 0x29 when p.Length >= 3 && p[1] == 0x05:
                Update(State with { PowerOffWhenTakenOff = p[2] == 0x10 }, notify: true);
                break;
            case 0x67 or 0x69 when ReadNoiseControl(p) is { } nc:
                Update(State with { NoiseControl = nc }, notify: true);
                break;
            case 0x57 or 0x59 when ParseEqualizer(p) is { } eq:
                Update(State with { Equalizer = eq }, notify: true);
                break;
            case 0x13 or 0x15 when State.Codec is not null && p.Length >= 3 && p[1] == 0x02:
                _ = Task.Run(async () => { try { await GetCodecAsync(); StateChanged?.Invoke(State); } catch { } });
                break;
            default:
                UnknownNotification?.Invoke(frame);
                break;
        }
    }

    void Update(HeadsetState next, bool notify = false)
    {
        State = next;
        if (notify) StateChanged?.Invoke(next);
    }

    static Battery? ParseBattery(byte[] p) =>
        p.Length >= 4 && p[1] == 0x00 ? new Battery(p[2], p[3] == 1) : null;

    /// <summary>
    /// Off the head the effect byte always reads 0, though the chosen mode is kept and comes back
    /// when worn. The ambient byte survives; telling ANC from Off takes the last mode we saw.
    /// </summary>
    NoiseControl? ReadNoiseControl(byte[] p)
    {
        if (p.Length < 7 || p[1] is not (0x17 or 0x19)) return null;
        var mode = p[3] != 0 ? (p[4] == 0 ? NoiseMode.NoiseCancelling : NoiseMode.Ambient)
            : State.Worn != false ? NoiseMode.Off
            : p[4] != 0 ? NoiseMode.Ambient
            : State.NoiseControl?.Mode is { } last and not NoiseMode.Ambient ? last
            : NoiseMode.Unknown;
        return new NoiseControl(mode, p[6], p[5] != 0);
    }

    static List<ConnectedDevice>? ParseDevices(byte[] p)
    {
        const int addressLength = 17, fixedLength = addressLength + 1 + 3 + 1;
        if (p.Length < 3 || p[1] != 0x02) return null;
        var found = new List<(string Address, string Name, byte Slot)>();
        var at = 3;
        for (var i = 0; i < p[2]; i++)
        {
            if (at + fixedLength > p.Length || at + fixedLength + p[at + fixedLength - 1] > p.Length) return null;
            var name = p.AsSpan(at + fixedLength, p[at + fixedLength - 1]);
            found.Add((System.Text.Encoding.ASCII.GetString(p, at, addressLength), System.Text.Encoding.UTF8.GetString(name), p[at + addressLength]));
            at += fixedLength + name.Length;
        }
        var playing = at < p.Length ? p[at] : 0;
        return [.. found.Where(d => d.Slot != 0).Select(d => new ConnectedDevice(d.Address, d.Name, d.Slot == playing))];
    }

    static Equalizer? ParseEqualizer(byte[] p)
    {
        if (p.Length < 4 || p[1] != EqType) return null;
        var count = p[3];
        if (p.Length < 4 + count) return null;
        return new Equalizer(p[2], p.Skip(4).Take(count).Select(b => (int)b).ToArray());
    }

    public ValueTask DisposeAsync() => _session.DisposeAsync();
}
