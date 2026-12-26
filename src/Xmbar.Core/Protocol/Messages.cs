using System.Text;

namespace Xmbar.Core.Protocol;

/// <summary>
/// The WH-1000XM6's command set as bytes. An opcode's reply is one more, a change it reports on
/// its own three more: 22 asks for the battery, 23 answers and 25 announces. Settings come in
/// fours: 66 asks, 67 answers, 68 sets, 69 announces.
/// </summary>
/// <remarks>
/// From Sony Device Center and its Sound Connect captures; devices from SonyHeadphonesClient and
/// multipoint-switcher. Checked against a headset with firmware 3.1.5.
/// </remarks>
internal static class Messages
{
    private const byte NoiseControlType = 0x19;
    private const byte EqualizerType = 0x04;
    private const byte PowerOffWhenTakenOff = 0x10;
    private const byte NeverPowerOff = 0x11;

    public static readonly byte[] Handshake = [0x00, 0x00];

    public static readonly byte[] GetFirmware = [0x04, 0x02];
    public static readonly byte[] GetCodec = [0x12, 0x02];
    public static readonly byte[] GetBattery = [0x22, 0x00];
    public static readonly byte[] GetPowerOffWhenTakenOff = [0x26, 0x05];
    public static readonly byte[] GetEqualizer = [0x56, EqualizerType];
    public static readonly byte[] GetNoiseControl = [0x66, NoiseControlType];
    public static readonly byte[] GetDsee = [0xe6, 0x01];
    public static readonly byte[] GetWorn = [0xf2, 0x10];
    public static readonly byte[] GetPauseWhenTakenOff = [0xf6, 0x01];
    public static readonly byte[] GetSpeakToChat = [0xf6, 0x0c];

    // On table 2
    public static readonly byte[] GetAutoSwitch = [0x36, 0x01];
    public static readonly byte[] GetDevices = [0x36, 0x02];

    public static byte[] SetPowerOffWhenTakenOff(bool on) =>
        [0x28, 0x05, on ? PowerOffWhenTakenOff : NeverPowerOff, 0x00];

    public static byte[] SetEqualizerPreset(int preset) => [0x58, EqualizerType, (byte)preset, 0x00];

    /// <summary>Saves the bands in an editable preset and selects it.</summary>
    public static byte[] SetEqualizerBands(int preset, IReadOnlyList<int> bands) =>
        [
            0x58,
            EqualizerType,
            (byte)preset,
            (byte)bands.Count,
            .. bands.Select(level => (byte)Math.Clamp(level, Equalizer.MinLevel, Equalizer.MaxLevel)),
        ];

    public static byte[] SetNoiseControl(NoiseControl value) =>
        [
            0x68,
            NoiseControlType,
            0x01,
            Flag(value.Mode != NoiseMode.Off),
            Flag(value.Mode == NoiseMode.Ambient),
            Flag(value.FocusOnVoice),
            (byte)Math.Clamp(value.AmbientLevel, NoiseControl.MinAmbientLevel, NoiseControl.MaxAmbientLevel),
            0x00,
            0x00,
        ];

    public static byte[] SetDsee(bool on) => [0xe8, 0x01, Flag(on)];

    public static byte[] SetPauseWhenTakenOff(bool on) => [0xf8, 0x01, Flag(!on)];

    public static byte[] SetSpeakToChat(bool on) => [0xf8, 0x0c, Flag(!on), 0x01];

    // On table 2, where setting gets a reply
    public static byte[] SetAutoSwitch(bool on) => [0x38, 0x01, Flag(on)];

    public static byte[] PlayFrom(string address) => [0x3c, 0x01, .. Encoding.ASCII.GetBytes(address)];

    /// <summary>Why <see cref="PlayFrom"/> was refused; null if it wasn't.</summary>
    public static string? ReadPlayFromRefusal(ReadOnlySpan<byte> reply) =>
        reply switch
        {
            [_, _, 0x00, ..] => null,
            [_, _, 0x02, ..] => "Can't switch devices during a call",
            [_, _, 0x03, ..] => "That device has no audio connection to the headset",
            [_, _, 0x04, ..] => "Can't switch devices while the voice assistant is active",
            _ => $"The headset refused to switch devices: {Hex.Format(reply)}",
        };

    /// <summary>Takes in a reply or an announcement; null if it isn't one we know.</summary>
    public static HeadsetState? Read(HeadsetState state, FrameType table, ReadOnlySpan<byte> payload) =>
        table == FrameType.Table2 ? ReadTable2(state, payload) : ReadTable1(state, payload);

    private static HeadsetState? ReadTable1(HeadsetState state, ReadOnlySpan<byte> payload) =>
        payload switch
        {
            [0x05, 0x02, _, .. var text] => state with { Firmware = Encoding.ASCII.GetString(text) },
            [0x13 or 0x15, 0x02, var codec, ..] => state with { Codec = CodecName(codec) },
            [0x23 or 0x25, 0x00, var level, var charging, ..] => state with
            {
                Battery = new Battery(level, charging == 1),
            },
            [0x27 or 0x29, 0x05, var when, ..] => state with { PowerOffWhenTakenOff = when == PowerOffWhenTakenOff },
            [0x57 or 0x59, EqualizerType, var preset, var count, .. var levels] when levels.Length >= count =>
                state with
                {
                    Equalizer = new Equalizer(preset, [.. levels[..count].ToArray().Select(level => (int)level)]),
                },
            [0x67 or 0x69, 0x17 or NoiseControlType, _, var active, var ambient, var voice, var level, ..] => state with
            {
                NoiseControl = new NoiseControl(ReadMode(state, active != 0, ambient != 0), level, voice != 0),
            },
            [0xe7 or 0xe9, 0x01, var on, ..] => state with { Dsee = on != 0 },
            [0xf3, 0x10, var off, ..] => state with { IsWorn = off == 0 },
            [0xf5, 0x10, _, var off, ..] => state with { IsWorn = off == 0 },
            [0xf7 or 0xf9, 0x01, var off, ..] => state with { PauseWhenTakenOff = off == 0 },
            [0xf7 or 0xf9, 0x0c, var off, ..] => state with { SpeakToChat = off == 0 },
            _ => null,
        };

    private static HeadsetState? ReadTable2(HeadsetState state, ReadOnlySpan<byte> payload) =>
        payload switch
        {
            [0x37 or 0x39, 0x01, var on, ..] => state with { AutoSwitch = on != 0 },
            [0x37 or 0x39, 0x02, var count, .. var devices] when ReadDevices(count, devices) is { } read => state with
            {
                Devices = read,
            },
            _ => null,
        };

    /// <summary>
    /// Off the head, a headset always says it's inactive, though it keeps the chosen mode and
    /// goes back to it when worn. Ambient can still be told apart; for the other two there's only
    /// the mode seen last.
    /// </summary>
    private static NoiseMode ReadMode(HeadsetState state, bool active, bool ambient)
    {
        if (active || state.IsWorn == false)
        {
            return ambient ? NoiseMode.Ambient
                : active ? NoiseMode.NoiseCancelling
                : state.NoiseControl is { Mode: not NoiseMode.Ambient } last ? last.Mode
                : NoiseMode.Unknown;
        }

        return NoiseMode.Off;
    }

    /// <summary>
    /// Each device: address (17 characters), slot (0 when not connected), class (3), name length,
    /// name. Then the slot that's playing.
    /// </summary>
    private static ConnectedDevice[]? ReadDevices(int count, ReadOnlySpan<byte> rest)
    {
        const int addressLength = 17;
        const int slotAt = addressLength;
        const int nameLengthAt = slotAt + 4;
        const int nameAt = nameLengthAt + 1;

        var found = new List<(string Address, string Name, byte Slot)>();
        for (var i = 0; i < count; i++)
        {
            if (rest.Length < nameAt || rest.Length < nameAt + rest[nameLengthAt])
            {
                return null;
            }

            var end = nameAt + rest[nameLengthAt];
            found.Add(
                (
                    Encoding.ASCII.GetString(rest[..addressLength]),
                    Encoding.UTF8.GetString(rest[nameAt..end]),
                    rest[slotAt]
                )
            );
            rest = rest[end..];
        }

        var playing = rest is [var slot, ..] ? slot : 0;
        return
        [
            .. found
                .Where(device => device.Slot != 0)
                .Select(device => new ConnectedDevice(device.Address, device.Name, device.Slot == playing)),
        ];
    }

    private static string CodecName(byte code) =>
        code switch
        {
            0x01 => "SBC",
            0x02 => "AAC",
            0x10 => "LDAC",
            0x20 => "aptX",
            0x21 => "aptX HD",
            _ => $"0x{code:x2}",
        };

    private static byte Flag(bool on) => on ? (byte)1 : (byte)0;
}
