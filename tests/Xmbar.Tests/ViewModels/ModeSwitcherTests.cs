using Xmbar.Common;
using Xmbar.Core;
using Xmbar.Tests.Fakes;
using Xmbar.ViewModels;

namespace Xmbar.Tests.ViewModels;

public class ModeSwitcherTests
{
    private const NoiseModes AncAndAmbient = NoiseModes.NoiseCancelling | NoiseModes.Ambient;
    private const NoiseModes All = AncAndAmbient | NoiseModes.Off;

    private readonly FakeHeadsetService _service = new();
    private readonly List<ModeNotice> _notices = [];
    private readonly ModeSwitcher _switcher;

    public ModeSwitcherTests()
    {
        _switcher = new ModeSwitcher(_service);
        _switcher.Noticed += _notices.Add;
    }

    [Theory]
    [InlineData(NoiseMode.NoiseCancelling, All, NoiseMode.Ambient)]
    [InlineData(NoiseMode.Ambient, All, NoiseMode.Off)]
    [InlineData(NoiseMode.Off, All, NoiseMode.NoiseCancelling)]
    [InlineData(NoiseMode.Ambient, AncAndAmbient, NoiseMode.NoiseCancelling)]
    [InlineData(NoiseMode.Off, AncAndAmbient, NoiseMode.NoiseCancelling)]
    [InlineData(NoiseMode.Unknown, All, NoiseMode.NoiseCancelling)]
    [InlineData(NoiseMode.Unknown, NoiseModes.Off | NoiseModes.Ambient, NoiseMode.Ambient)]
    [InlineData(NoiseMode.Ambient, NoiseModes.Ambient, NoiseMode.Ambient)]
    [InlineData(NoiseMode.Off, NoiseModes.None, NoiseMode.Off)]
    public void Goes_through_the_chosen_modes(NoiseMode current, NoiseModes among, NoiseMode next) =>
        Assert.Equal(next, ModeSwitcher.Next(current, among));

    [Fact]
    public async Task Switches_and_says_the_mode()
    {
        await _service.ConnectAsync();
        _service.LetThrough();

        await _switcher.SwitchAsync(AncAndAmbient);

        Assert.Equal([new ModeNotice("Ambient")], _notices);
        Assert.Equal(NoiseMode.Ambient, _service.State.NoiseControl?.Mode);
        Assert.Equal(0, _service.Holds);
    }

    [Fact]
    public async Task Asks_for_the_mode_first_as_it_may_have_changed()
    {
        await _service.ConnectAsync();
        _service.Device.Answer("67 19 01 01 01 00 0c 00 00");
        _service.LetThrough();

        await _switcher.SwitchAsync(AncAndAmbient);

        Assert.Equal([new ModeNotice("ANC")], _notices);
    }

    [Fact]
    public async Task Presses_while_switching_add_up()
    {
        await _service.ConnectAsync();

        var first = _switcher.SwitchAsync(All);
        await _switcher.SwitchAsync(All);
        _service.LetThrough(2);
        await first;

        Assert.Equal([new ModeNotice("Noise control off")], _notices);
        Assert.Equal(1, _service.Commands);
    }

    [Fact]
    public async Task Mentions_that_its_not_worn()
    {
        _service.Device.Answer("f3 10 01");
        _service.Device.Answer("67 19 01 00 01 00 0c 00 00");
        await _service.ConnectAsync();
        _service.LetThrough();

        await _switcher.SwitchAsync(AncAndAmbient);

        Assert.Equal([new ModeNotice("ANC, not worn")], _notices);
    }

    [Fact]
    public async Task Says_why_it_cant()
    {
        _service.Show(LinkStatus.Connecting);
        var switching = _switcher.SwitchAsync(All);
        Assert.Equal([new ModeNotice("My XM6", IsBusy: true)], _notices);

        _service.Show(LinkStatus.InUse);
        _service.LetThrough();
        await switching;
        Assert.Equal(new ModeNotice("In use by another app"), _notices[^1]);
        Assert.Equal(0, _service.Holds);
    }

    [Fact]
    public async Task Doesnt_look_busy_when_theres_no_headset()
    {
        _service.Show(LinkStatus.Searching);
        _service.LetThrough();

        await _switcher.SwitchAsync(All);

        Assert.Equal([new ModeNotice("Disconnected")], _notices);
    }

    [Fact]
    public async Task Works_again_after_a_failure()
    {
        _service.LetThrough(2);
        await _switcher.SwitchAsync(All);
        Assert.Equal([new ModeNotice("Couldn’t change the mode")], _notices);

        await _service.ConnectAsync();
        await _switcher.SwitchAsync(All);

        Assert.Equal(new ModeNotice("Ambient"), _notices[^1]);
    }
}
