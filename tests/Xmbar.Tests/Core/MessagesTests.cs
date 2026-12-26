using Xmbar.Core;
using Xmbar.Core.Protocol;
using Xmbar.Tests.Fakes;

namespace Xmbar.Tests.Core;

public class MessagesTests
{
    private static readonly HeadsetState Nothing = new();

    [Theory]
    [InlineData("23 00 4e 00", 78, false)]
    [InlineData("25 00 64 01", 100, true)]
    public void Reads_the_battery(string payload, int level, bool charging) =>
        Assert.Equal(new Battery(level, charging), Read(Nothing, payload)?.Battery);

    [Theory]
    [InlineData("67 19 01 01 00 01 14 00 00", NoiseMode.NoiseCancelling, 20, true)]
    [InlineData("69 19 01 01 01 00 0c 00 00", NoiseMode.Ambient, 12, false)]
    [InlineData("67 19 01 00 00 00 01 00 00", NoiseMode.Off, 1, false)]
    [InlineData("67 17 01 01 00 00 05", NoiseMode.NoiseCancelling, 5, false)]
    public void Reads_noise_control_when_worn(string payload, NoiseMode mode, int level, bool voice)
    {
        var expected = new NoiseControl(mode, level, voice);

        Assert.Equal(expected, Read(Nothing with { IsWorn = true }, payload)?.NoiseControl);
        Assert.Equal(expected, Read(Nothing, payload)?.NoiseControl); // not known to be off the head
    }

    [Theory]
    [InlineData("67 19 01 00 01 00 0c", null, NoiseMode.Ambient)] // still tells Ambient
    [InlineData("67 19 01 00 00 00 0c", null, NoiseMode.Unknown)]
    [InlineData("67 19 01 00 00 00 0c", NoiseMode.NoiseCancelling, NoiseMode.NoiseCancelling)]
    [InlineData("67 19 01 00 00 00 0c", NoiseMode.Off, NoiseMode.Off)]
    [InlineData("67 19 01 00 00 00 0c", NoiseMode.Ambient, NoiseMode.Unknown)] // no longer Ambient, that's all
    [InlineData("67 19 01 01 00 00 0c", NoiseMode.Off, NoiseMode.NoiseCancelling)]
    public void Off_the_head_the_last_mode_fills_in(string payload, NoiseMode? last, NoiseMode expected)
    {
        var state = Nothing with
        {
            IsWorn = false,
            NoiseControl = last is { } mode ? new NoiseControl(mode, 12, false) : null,
        };

        Assert.Equal(expected, Read(state, payload)?.NoiseControl?.Mode);
    }

    [Theory]
    [InlineData("f3 10 00", true)]
    [InlineData("f3 10 01", false)]
    [InlineData("f5 10 01 00", true)]
    [InlineData("f5 10 00 01", false)]
    public void Reads_whether_its_worn(string payload, bool worn) => Assert.Equal(worn, Read(Nothing, payload)?.IsWorn);

    [Fact]
    public void Reads_the_equalizer()
    {
        var equalizer = Read(Nothing, "57 04 a1 0a 09 0a 08 06 05 05 06 07 09 08")?.Equalizer;

        Assert.Equal(0xa1, equalizer?.Preset);
        Assert.Equal([9, 10, 8, 6, 5, 5, 6, 7, 9, 8], equalizer?.Bands);
    }

    [Theory]
    [InlineData("e7 01 01", true)]
    [InlineData("e9 01 00", false)]
    public void Reads_dsee(string payload, bool on) => Assert.Equal(on, Read(Nothing, payload)?.Dsee);

    [Theory]
    [InlineData("f7 0c 01 01", false)]
    [InlineData("f9 0c 00 01", true)]
    public void Reads_speak_to_chat(string payload, bool on) => Assert.Equal(on, Read(Nothing, payload)?.SpeakToChat);

    [Theory]
    [InlineData("f7 01 00", true)]
    [InlineData("f9 01 01", false)]
    public void Reads_pause_when_taken_off(string payload, bool on) =>
        Assert.Equal(on, Read(Nothing, payload)?.PauseWhenTakenOff);

    [Theory]
    [InlineData("27 05 10 00", true)]
    [InlineData("29 05 11 00", false)]
    public void Reads_power_off_when_taken_off(string payload, bool on) =>
        Assert.Equal(on, Read(Nothing, payload)?.PowerOffWhenTakenOff);

    [Theory]
    [InlineData("13 02 01", "SBC")]
    [InlineData("13 02 02", "AAC")]
    [InlineData("15 02 10", "LDAC")]
    [InlineData("13 02 77", "0x77")]
    public void Reads_the_codec(string payload, string codec) => Assert.Equal(codec, Read(Nothing, payload)?.Codec);

    [Fact]
    public void Reads_the_firmware() => Assert.Equal("3.1.5", Read(Nothing, "05 02 05 33 2e 31 2e 35")?.Firmware);

    [Fact]
    public void Table_2_gives_the_same_opcodes_other_meanings()
    {
        Assert.True(Read(Nothing, "37 01 01", FrameType.Table2)?.AutoSwitch);
        Assert.False(Read(Nothing, "39 01 00 00", FrameType.Table2)?.AutoSwitch);
        Assert.Null(Read(Nothing, "37 01 01"));
        Assert.Null(Read(Nothing, "e7 01 01", FrameType.Table2));
    }

    [Fact]
    public void Reads_the_connected_devices() =>
        Assert.Equal(
            [
                new ConnectedDevice(FakeHeadset.PcAddress, "DESK", false),
                new ConnectedDevice(FakeHeadset.PhoneAddress, "Ana’s 5", true),
            ],
            Read(Nothing, FakeHeadset.Devices(0x37, playing: 1), FrameType.Table2)?.Devices
        );

    [Fact]
    public void Leaves_out_devices_that_are_only_paired()
    {
        var payload = Hex.Parse(FakeHeadset.Devices(0x39, playing: 1));
        payload[3 + 17] = 0; // the computer's slot

        var devices = Messages.Read(Nothing, FrameType.Table2, payload)?.Devices;

        Assert.Equal("Ana’s 5", Assert.Single(devices!).Name);
    }

    [Fact]
    public void No_message_cut_short_is_read_or_crashes()
    {
        string[] whole =
        [
            "23 00 4e 00",
            "67 19 01 01 00 01 14",
            "57 04 00 0a 06 06 06 06 06 06 06 06 06 06",
            "f5 10 01 00",
            "e7 01 00",
            "27 05 10",
        ];
        foreach (var payload in whole.Select(Hex.Parse))
        {
            Assert.All(Enumerable.Range(0, payload.Length), length =>
                Assert.Null(Messages.Read(Nothing, FrameType.Table1, payload.AsSpan(0, length)))
            );
        }

        var devices = Hex.Parse(FakeHeadset.Devices(0x37, playing: 1));
        Assert.All(
            Enumerable.Range(0, devices.Length - 1), // without the last byte it's only unknown who plays
            length => Assert.Null(Messages.Read(Nothing, FrameType.Table2, devices.AsSpan(0, length)))
        );
    }

    [Fact]
    public void Reading_one_setting_keeps_the_others()
    {
        var state = Read(Read(Nothing, "e7 01 01")!, "23 00 4e 00");

        Assert.True(state?.Dsee);
        Assert.Equal(78, state?.Battery?.Level);
    }

    [Fact]
    public void Writes_the_documented_commands()
    {
        Assert.Equal("68 19 01 01 00 01 14 00 00", Write(NoiseMode.NoiseCancelling, 20, voice: true));
        Assert.Equal("68 19 01 01 01 00 0c 00 00", Write(NoiseMode.Ambient, 12));
        Assert.Equal("68 19 01 00 00 00 01 00 00", Write(NoiseMode.Off, 1));
        Assert.Equal("58 04 30 00", Hex.Format(Messages.SetEqualizerPreset(0x30)));
        Assert.Equal("e8 01 01", Hex.Format(Messages.SetDsee(true)));
        Assert.Equal("f8 0c 00 01", Hex.Format(Messages.SetSpeakToChat(true)));
        Assert.Equal("f8 01 00", Hex.Format(Messages.SetPauseWhenTakenOff(true)));
        Assert.Equal("28 05 10 00", Hex.Format(Messages.SetPowerOffWhenTakenOff(true)));
        Assert.Equal("28 05 11 00", Hex.Format(Messages.SetPowerOffWhenTakenOff(false)));
        Assert.Equal("38 01 01", Hex.Format(Messages.SetAutoSwitch(true)));
        Assert.Equal("3c 01 30 30 3a", Hex.Format(Messages.PlayFrom("00:")));

        static string Write(NoiseMode mode, int level, bool voice = false) =>
            Hex.Format(Messages.SetNoiseControl(new NoiseControl(mode, level, voice)));
    }

    [Fact]
    public void Keeps_levels_in_range()
    {
        Assert.Equal(
            "68 19 01 01 01 00 14 00 00",
            Hex.Format(Messages.SetNoiseControl(new(NoiseMode.Ambient, 99, false)))
        );
        Assert.Equal(
            "68 19 01 01 01 00 01 00 00",
            Hex.Format(Messages.SetNoiseControl(new(NoiseMode.Ambient, -5, false)))
        );
        Assert.Equal("58 04 a0 03 00 06 0c", Hex.Format(Messages.SetEqualizerBands(0xa0, [-3, 6, 40])));
    }

    [Theory]
    [InlineData("Off", 0x00)]
    [InlineData("custom-1", 0xa1)]
    [InlineData("CUSTOM 2", 0xa2)]
    [InlineData("0x31", 0x31)]
    [InlineData("0x77", 0x77)]
    [InlineData("loud", null)]
    [InlineData("0x100", null)]
    public void Finds_presets_by_what_people_type(string text, int? id) =>
        Assert.Equal(id, EqualizerPreset.Find(text)?.Id);

    private static HeadsetState? Read(HeadsetState state, string payload, FrameType table = FrameType.Table1) =>
        Messages.Read(state, table, Hex.Parse(payload));
}
