namespace Xmbar.Core;

public enum NoiseMode { Off, NoiseCancelling, Ambient }

public sealed record NoiseControl(NoiseMode Mode, int AmbientLevel, bool FocusOnVoice);

public sealed record Battery(int Level, bool Charging);

public sealed record Equalizer(int Preset, int[] Bands)
{
    public string PresetName => EqPresets.Name(Preset);
}

public sealed record HeadsetState
{
    public Battery? Battery { get; init; }
    public NoiseControl? NoiseControl { get; init; }
    public Equalizer? Equalizer { get; init; }
    public bool? Dsee { get; init; }
    public bool? SpeakToChat { get; init; }
    public string? Codec { get; init; }
    public string? Firmware { get; init; }
}

public static class EqPresets
{
    // IDs the WH-1000XM6 lists in its 51 04 capability reply, named as in Sound Connect.
    public static readonly IReadOnlyList<(int Id, string Name)> Xm6 =
    [
        (0x00, "Off"),
        (0x10, "Bright"),
        (0x11, "Excited"),
        (0x12, "Mellow"),
        (0x13, "Relaxed"),
        (0x14, "Vocal"),
        (0x15, "Treble Boost"),
        (0x16, "Bass Boost"),
        (0x17, "Speech"),
        (0x20, "Game"),
        (0x30, "Heavy"),
        (0x31, "Clear"),
        (0x32, "Hard"),
        (0x33, "Soft"),
        (0xa0, "Manual"),
        (0xa1, "Custom 1"),
        (0xa2, "Custom 2"),
    ];

    public static string Name(int id) =>
        Xm6.FirstOrDefault(p => p.Id == id).Name ?? $"Preset 0x{id:x2}";

    public static int? Parse(string text)
    {
        var norm = text.Replace("-", " ").Replace("_", " ").Trim();
        foreach (var (id, name) in Xm6)
            if (string.Equals(name, norm, StringComparison.OrdinalIgnoreCase)) return id;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out var hex)) return hex;
        return int.TryParse(text, out var n) ? n : null;
    }
}
