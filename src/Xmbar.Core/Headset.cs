using Xmbar.Core.Protocol;

namespace Xmbar.Core;

/// <summary>
/// An open control link to the headset. Reading updates <see cref="State"/>, and so do the
/// changes the headset announces: its buttons, the sensor, an app on the phone.
/// </summary>
public sealed class Headset : IAsyncDisposable
{
    private static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(2);

    private readonly ProtocolSession _session;
    private readonly Lock _stateLock = new(); // announcements arrive on the reading thread

    private Headset(ProtocolSession session, HeadsetState state)
    {
        (_session, State) = (session, state);
        _session.Notification += OnNotification;
    }

    /// <summary>Raised on the reading thread when the headset announces a change.</summary>
    public event Action? StateChanged;

    /// <summary>An announcement we don't know, for exploring the protocol.</summary>
    public event Action<Frame>? UnknownNotification;

    public HeadsetState State { get; private set; }

    /// <summary>Ends when the link closes, from either side.</summary>
    public Task Completion => _session.Completion;

    public bool IsConnected => !Completion.IsCompleted;

    /// <summary>The raw exchange, for exploring the protocol.</summary>
    public ProtocolSession Session => _session;

    /// <param name="transport">Already open. Closed with the headset, or if this fails.</param>
    /// <param name="last">What an earlier link saw; stands in for what isn't read again.</param>
    public static async Task<Headset> ConnectAsync(
        IHeadsetTransport transport,
        HeadsetState? last = null,
        Action<string>? trace = null,
        TimeProvider? time = null
    )
    {
        var session = new ProtocolSession(transport, time);
        session.Trace += trace;
        // Whether it's worn decides how the noise mode reads, so an old answer won't do.
        var headset = new Headset(session, (last ?? new HeadsetState()) with { IsWorn = null, Battery = null });
        session.Start();
        try
        {
            // A headset busy with another host's control link acknowledges this but never answers.
            await session.RequestAsync(Messages.Handshake, timeout: HandshakeTimeout);
            return headset;
        }
        catch
        {
            await headset.DisposeAsync();
            throw;
        }
    }

    /// <summary>Reads everything the flyout shows. What can't be read stays as it was.</summary>
    public Task RefreshAsync() =>
        TryAllAsync(
            ReadWornAsync, // first: see ConnectAsync
            ReadNoiseControlAsync,
            ReadBatteryAsync,
            ReadEqualizerAsync,
            ReadDseeAsync,
            ReadSpeakToChatAsync,
            ReadDevicesAsync
        );

    /// <summary>Reads what only the app window shows.</summary>
    public Task RefreshDetailsAsync() =>
        TryAllAsync(
            ReadPauseWhenTakenOffAsync,
            ReadPowerOffWhenTakenOffAsync,
            ReadAutoSwitchAsync,
            () => ReadAsync(Messages.GetCodec),
            () => ReadAsync(Messages.GetFirmware)
        );

    public Task ReadBatteryAsync() => ReadAsync(Messages.GetBattery);

    public Task ReadWornAsync() => ReadAsync(Messages.GetWorn);

    public Task ReadEqualizerAsync() => ReadAsync(Messages.GetEqualizer);

    public Task ReadDseeAsync() => ReadAsync(Messages.GetDsee);

    public Task ReadSpeakToChatAsync() => ReadAsync(Messages.GetSpeakToChat);

    public Task ReadPauseWhenTakenOffAsync() => ReadAsync(Messages.GetPauseWhenTakenOff);

    public Task ReadPowerOffWhenTakenOffAsync() => ReadAsync(Messages.GetPowerOffWhenTakenOff);

    public Task ReadAutoSwitchAsync() => ReadAsync(Messages.GetAutoSwitch, FrameType.Table2);

    public Task ReadDevicesAsync() => ReadAsync(Messages.GetDevices, FrameType.Table2);

    public async Task ReadNoiseControlAsync()
    {
        if (State.IsWorn is null)
        {
            await TryAllAsync(ReadWornAsync);
        }

        await ReadAsync(Messages.GetNoiseControl);
    }

    public async Task SetNoiseControlAsync(NoiseControl value)
    {
        await _session.SendAsync(Messages.SetNoiseControl(value));
        Update(state => state with { NoiseControl = value });
    }

    public Task SetNoiseModeAsync(NoiseMode mode) =>
        SetNoiseControlAsync((State.NoiseControl ?? NoiseControl.Default) with { Mode = mode });

    public async Task SetDseeAsync(bool on)
    {
        await _session.SendAsync(Messages.SetDsee(on));
        Update(state => state with { Dsee = on });
    }

    public async Task SetSpeakToChatAsync(bool on)
    {
        await _session.SendAsync(Messages.SetSpeakToChat(on));
        Update(state => state with { SpeakToChat = on });
    }

    /// <summary>Selects a preset and reads its bands.</summary>
    public async Task SetEqualizerPresetAsync(int preset)
    {
        await _session.SendAsync(Messages.SetEqualizerPreset(preset));
        await ReadEqualizerAsync();
    }

    /// <summary>Saves the bands in a preset that <see cref="EqualizerPreset.IsEditable"/>, and selects it.</summary>
    public async Task SetEqualizerBandsAsync(int preset, IReadOnlyList<int> bands)
    {
        await _session.SendAsync(Messages.SetEqualizerBands(preset, bands));
        await ReadEqualizerAsync();
    }

    public async Task SetPauseWhenTakenOffAsync(bool on)
    {
        await _session.SendAsync(Messages.SetPauseWhenTakenOff(on));
        await ReadPauseWhenTakenOffAsync();
    }

    public async Task SetPowerOffWhenTakenOffAsync(bool on)
    {
        await _session.SendAsync(Messages.SetPowerOffWhenTakenOff(on));
        await ReadPowerOffWhenTakenOffAsync();
    }

    /// <summary>The headset may refuse, during a call for one; then it stays as it was.</summary>
    public async Task SetAutoSwitchAsync(bool on)
    {
        await _session.RequestAsync(Messages.SetAutoSwitch(on), FrameType.Table2);
        await ReadAutoSwitchAsync();
    }

    /// <summary>Moves the sound to one of <see cref="HeadsetState.Devices"/>.</summary>
    /// <exception cref="SonyException">The headset refused.</exception>
    public async Task PlayFromAsync(string address)
    {
        var reply = await _session.RequestAsync(Messages.PlayFrom(address), FrameType.Table2);
        if (Messages.ReadPlayFromRefusal(reply) is { } refusal)
        {
            throw new SonyException(refusal);
        }

        Update(state =>
            state with
            {
                Devices = state.Devices?.Select(d => d with { IsPlaying = d.Address == address }).ToArray(),
            }
        );
    }

    public ValueTask DisposeAsync() => _session.DisposeAsync();

    private async Task ReadAsync(byte[] request, FrameType table = FrameType.Table1)
    {
        var reply = await _session.RequestAsync(request, table);
        if (!TryTakeIn(table, reply))
        {
            throw new SonyException($"Can't make sense of the reply {Hex.Format(reply)}");
        }
    }

    private static async Task TryAllAsync(params IEnumerable<Func<Task>> reads)
    {
        foreach (var read in reads)
        {
            try
            {
                await read();
            }
            catch (SonyException)
            {
                // One setting missing is better than none at all.
            }
        }
    }

    private void OnNotification(Frame frame)
    {
        if (TryTakeIn(frame.Type, frame.Payload))
        {
            StateChanged?.Invoke();
        }
        else
        {
            UnknownNotification?.Invoke(frame);
        }
    }

    private bool TryTakeIn(FrameType table, byte[] payload)
    {
        lock (_stateLock)
        {
            if (Messages.Read(State, table, payload) is not { } next)
            {
                return false;
            }

            State = next;
            return true;
        }
    }

    private void Update(Func<HeadsetState, HeadsetState> change)
    {
        lock (_stateLock)
        {
            State = change(State);
        }
    }
}
