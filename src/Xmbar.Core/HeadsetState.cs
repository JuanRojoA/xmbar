namespace Xmbar.Core;

public sealed record Battery(int Level, bool IsCharging);

/// <summary>A computer or phone connected to the headset now.</summary>
/// <param name="IsPlaying">The one the headset plays from; with nothing playing, the last one.</param>
public sealed record ConnectedDevice(string Address, string Name, bool IsPlaying);

/// <summary>What the headset has said so far. Null is not known.</summary>
public sealed record HeadsetState
{
    public Battery? Battery { get; init; }

    /// <summary>On the head, from the headset's sensor.</summary>
    public bool? IsWorn { get; init; }
    public NoiseControl? NoiseControl { get; init; }
    public Equalizer? Equalizer { get; init; }

    /// <summary>DSEE Extreme, Sony's upscaling.</summary>
    public bool? Dsee { get; init; }
    public bool? SpeakToChat { get; init; }
    public bool? PauseWhenTakenOff { get; init; }
    public bool? PowerOffWhenTakenOff { get; init; }

    /// <summary>Moves to the other connected device when that one starts playing.</summary>
    public bool? AutoSwitch { get; init; }

    /// <summary>Two at most (multipoint).</summary>
    public IReadOnlyList<ConnectedDevice>? Devices { get; init; }
    public string? Codec { get; init; }
    public string? Firmware { get; init; }
}
