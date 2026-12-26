namespace Xmbar.Core;

/// <remarks>Unknown: off the head, the headset reports ANC and Off alike.</remarks>
public enum NoiseMode { Unknown = -1, Off, NoiseCancelling, Ambient }

public sealed record NoiseControl(NoiseMode Mode, int AmbientLevel, bool FocusOnVoice);

public sealed record Battery(int Level, bool Charging);

public sealed record Equalizer(int Preset, int[] Bands)
{
    public string PresetName => EqPresets.Name(Preset);
}

/// <summary>A computer or phone connected to the headset now.</summary>
/// <param name="Playing">The one the headset plays from; with nothing playing, the last one.</param>
public sealed record ConnectedDevice(string Address, string Name, bool Playing);

public sealed record HeadsetState
{
    public Battery? Battery { get; init; }
    /// <summary>On the head, from the headset's sensor.</summary>
    public bool? Worn { get; init; }
    public NoiseControl? NoiseControl { get; init; }
    public Equalizer? Equalizer { get; init; }
    public bool? Dsee { get; init; }
    public bool? SpeakToChat { get; init; }
    public bool? PauseWhenTakenOff { get; init; }
    public bool? PowerOffWhenTakenOff { get; init; }
    /// <summary>Moves to the other connected device when that one starts playing.</summary>
    public bool? AutoSwitch { get; init; }
    /// <summary>Up to two (multipoint).</summary>
    public IReadOnlyList<ConnectedDevice>? Devices { get; init; }
    public string? Codec { get; init; }
    public string? Firmware { get; init; }
}

public static class EqPresets
{
    // The XM6's capability reply (51 04) lists these IDs; order and names as in Sound Connect.
    public static readonly IReadOnlyList<(int Id, string Key, string Label)> Xm6 =
    [
        (0x00, "off", "Off"),
        (0x30, "heavy", "Heavy"),
        (0x31, "clear", "Clear"),
        (0x32, "hard", "Hard"),
        (0x33, "soft", "Soft"),
        (0x20, "game", "Game"),
        (0xa0, "manual", "Manual"),
        (0xa1, "custom-1", "Custom 1"),
        (0xa2, "custom-2", "Custom 2"),
    ];

    public const int Manual = 0xa0;

    /// <summary>Whether its bands can be changed; the headset keeps them.</summary>
    public static bool IsEditable(int id) => id is >= Manual and <= 0xa2;

    public static int IndexOf(int id)
    {
        for (var i = 0; i < Xm6.Count; i++) if (Xm6[i].Id == id) return i;
        return -1;
    }

    public static string Name(int id) =>
        Xm6.FirstOrDefault(p => p.Id == id).Label ?? $"0x{id:x2}";

    public static int? Parse(string text)
    {
        foreach (var (id, key, label) in Xm6)
            if (key.Equals(text, StringComparison.OrdinalIgnoreCase) || label.Equals(text, StringComparison.OrdinalIgnoreCase)) return id;
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out var hex)) return hex;
        return int.TryParse(text, out var n) ? n : null;
    }
}
