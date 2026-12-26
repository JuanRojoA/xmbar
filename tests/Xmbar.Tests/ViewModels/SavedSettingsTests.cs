using Xmbar.Core;
using Xmbar.ViewModels;

namespace Xmbar.Tests.ViewModels;

public class SavedSettingsTests
{
    [Fact]
    public void Comes_back_as_it_was()
    {
        var state = new HeadsetState
        {
            NoiseControl = new NoiseControl(NoiseMode.Ambient, 7, true),
            Dsee = true,
            SpeakToChat = false,
            Devices = [new("00:11:22:33:44:55", "Ana’s \"PC\", 2 🎧", true), new("66:77:88:99:AA:BB", "", false)],
        };

        var text = SavedSettings.Write(state);
        var read = SavedSettings.Read(text);

        Assert.DoesNotContain(' ', text!); // it goes on a command line
        Assert.DoesNotContain('"', text!);
        Assert.Equal(state.Devices, read?.Devices);
        Assert.Equal(state with { Devices = null }, read! with { Devices = null });
    }

    [Fact]
    public void Keeps_only_the_equalizers_preset()
    {
        var state = new HeadsetState
        {
            NoiseControl = NoiseControl.Default,
            Equalizer = new Equalizer(0xa1, [1, 2, 3]),
        };

        var read = SavedSettings.Read(SavedSettings.Write(state));

        Assert.Equal(0xa1, read?.Equalizer?.Preset);
        Assert.Empty(read!.Equalizer!.Bands);
    }

    [Fact]
    public void What_isnt_known_stays_unknown()
    {
        var read = SavedSettings.Read(SavedSettings.Write(new HeadsetState { NoiseControl = NoiseControl.Default }));

        Assert.Equal((null, null, null), (read?.Dsee, read?.SpeakToChat, read?.Equalizer));
    }

    [Fact]
    public void Theres_nothing_to_save_before_the_headset_said_anything() =>
        Assert.Null(SavedSettings.Write(new HeadsetState()));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("9,7,1,0,1,0,")]
    [InlineData("2,x,1,0,1,0,")]
    [InlineData("2,7,1,0,1,0")]
    public void Refuses_anything_else(string? text) => Assert.Null(SavedSettings.Read(text));

    [Theory]
    [InlineData("xyz")]
    [InlineData("41")]
    public void Leaves_out_devices_it_cant_read(string devices)
    {
        var read = SavedSettings.Read($"2,7,1,0,1,0,{devices}");

        Assert.NotNull(read);
        Assert.Null(read.Devices);
    }
}
