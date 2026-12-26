namespace Xmbar.Core;

public enum NoiseMode
{
    /// <summary>Off the head, the headset reports ANC and Off alike.</summary>
    Unknown = -1,
    Off,
    NoiseCancelling,
    Ambient,
}

/// <param name="AmbientLevel">How much of the surroundings Ambient lets through.</param>
public sealed record NoiseControl(NoiseMode Mode, int AmbientLevel, bool FocusOnVoice)
{
    public const int MinAmbientLevel = 1;
    public const int MaxAmbientLevel = 20;

    /// <summary>What a change starts from when the headset hasn't said.</summary>
    public static NoiseControl Default { get; } = new(NoiseMode.NoiseCancelling, MaxAmbientLevel, false);
}
