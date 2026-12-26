using System.Globalization;

namespace Xmbar.Core;

/// <param name="Id">The headset's.</param>
/// <param name="Name">As in Sony's app.</param>
/// <param name="IsEditable">Whether its bands can be changed. The headset stores them.</param>
public sealed record EqualizerPreset(int Id, string Name, bool IsEditable = false)
{
    public static EqualizerPreset Off { get; } = new(0x00, "Off");
    public static EqualizerPreset Manual { get; } = new(0xa0, "Manual", IsEditable: true);

    /// <summary>The ones an XM6 says it has, in the order of Sony's app.</summary>
    public static IReadOnlyList<EqualizerPreset> All { get; } =
    [
        Off,
        new(0x30, "Heavy"),
        new(0x31, "Clear"),
        new(0x32, "Hard"),
        new(0x33, "Soft"),
        new(0x20, "Game"),
        Manual,
        new(0xa1, "Custom 1", IsEditable: true),
        new(0xa2, "Custom 2", IsEditable: true),
    ];

    /// <summary>The preset with this ID, made up if it isn't one of <see cref="All"/>.</summary>
    public static EqualizerPreset FromId(int id) =>
        All.FirstOrDefault(preset => preset.Id == id) ?? new EqualizerPreset(id, $"0x{id:x2}");

    /// <summary>Finds a preset by what someone typed: "custom 1", "custom-1" or "0xa1".</summary>
    public static EqualizerPreset? Find(string text)
    {
        var name = text.Replace('-', ' ');
        if (All.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } preset)
        {
            return preset;
        }

        return
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && byte.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id)
            ? FromId(id)
            : null;
    }
}
