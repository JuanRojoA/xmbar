namespace Xmbar.Core;

/// <param name="Preset">One of <see cref="EqualizerPreset.All"/>, by ID.</param>
/// <param name="Bands">From <see cref="MinLevel"/> to <see cref="MaxLevel"/>; empty when only the preset is known.</param>
public sealed record Equalizer(int Preset, IReadOnlyList<int> Bands)
{
    public const int MinLevel = 0;
    public const int FlatLevel = 6;
    public const int MaxLevel = 12;

    /// <summary>The middle of each band, in hertz.</summary>
    public static IReadOnlyList<int> Frequencies { get; } = [31, 63, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
}
