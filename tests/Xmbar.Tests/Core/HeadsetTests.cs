using Microsoft.Extensions.Time.Testing;
using Xmbar.Core;
using Xmbar.Core.Protocol;
using Xmbar.Tests.Fakes;

namespace Xmbar.Tests.Core;

public class HeadsetTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeHeadset _device = new();

    [Fact]
    public async Task Reads_everything_a_headset_says()
    {
        await using var headset = await ConnectAsync();

        await headset.RefreshAsync();
        await headset.RefreshDetailsAsync();

        var state = headset.State;
        Assert.Equal(new Battery(78, false), state.Battery);
        Assert.Equal(new NoiseControl(NoiseMode.NoiseCancelling, 20, true), state.NoiseControl);
        Assert.Equal(0, state.Equalizer?.Preset);
        Assert.Equal(2, state.Devices?.Count);
        Assert.Equal(("AAC", "3.1.5"), (state.Codec, state.Firmware));
        Assert.Equal(
            (true, false, false, true, true, true),
            (
                state.IsWorn,
                state.Dsee,
                state.SpeakToChat,
                state.PauseWhenTakenOff,
                state.PowerOffWhenTakenOff,
                state.AutoSwitch
            )
        );
    }

    [Fact]
    public async Task Alternates_the_sequence_number()
    {
        await using var headset = await ConnectAsync();

        await headset.RefreshAsync();

        Assert.Equal(_device.Sequences.Select((_, i) => (byte)(i % 2)), _device.Sequences);
    }

    [Fact]
    public async Task Changes_reach_the_headset_and_the_state()
    {
        await using var headset = await ConnectAsync();

        await headset.SetNoiseControlAsync(new NoiseControl(NoiseMode.Ambient, 7, true));
        await headset.SetDseeAsync(true);
        await headset.SetSpeakToChatAsync(true);
        await headset.SetPauseWhenTakenOffAsync(false);
        await headset.SetPowerOffWhenTakenOffAsync(false);
        await headset.SetAutoSwitchAsync(false);
        await headset.SetEqualizerBandsAsync(0xa1, [0, 1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var remembered = headset.State;
        await headset.RefreshAsync();
        await headset.RefreshDetailsAsync();

        Assert.Equal(new NoiseControl(NoiseMode.Ambient, 7, true), headset.State.NoiseControl);
        Assert.True(headset.State.Dsee);
        Assert.True(headset.State.SpeakToChat);
        Assert.False(headset.State.PauseWhenTakenOff);
        Assert.False(headset.State.PowerOffWhenTakenOff);
        Assert.False(headset.State.AutoSwitch);
        Assert.Equal(0xa1, headset.State.Equalizer?.Preset);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9], headset.State.Equalizer?.Bands);
        Assert.Equal(remembered.NoiseControl, headset.State.NoiseControl);
    }

    [Fact]
    public async Task Changing_the_mode_keeps_the_ambient_settings()
    {
        await using var headset = await ConnectAsync();
        await headset.ReadNoiseControlAsync();

        await headset.SetNoiseModeAsync(NoiseMode.Ambient);

        Assert.Equal("68 19 01 01 01 01 14 00 00", _device.Received[^1]);
    }

    [Fact]
    public async Task Plays_from_the_chosen_device()
    {
        await using var headset = await ConnectAsync();
        await headset.ReadDevicesAsync();

        await headset.PlayFromAsync(FakeHeadset.PhoneAddress);

        Assert.Equal([false, true], headset.State.Devices!.Select(device => device.IsPlaying));
    }

    [Fact]
    public async Task Says_why_it_wont_switch_devices()
    {
        await using var headset = await ConnectAsync();
        await headset.ReadDevicesAsync();
        _device.Answer("3d 01 02", FrameType.Table2);

        var error = await Assert.ThrowsAsync<SonyException>(() => headset.PlayFromAsync(FakeHeadset.PhoneAddress));

        Assert.Contains("during a call", error.Message, StringComparison.Ordinal);
        Assert.Equal([true, false], headset.State.Devices!.Select(device => device.IsPlaying));
    }

    [Fact]
    public async Task Announced_changes_update_the_state()
    {
        await using var headset = await ConnectAsync();
        var changed = new TaskCompletionSource();
        headset.StateChanged += changed.SetResult;

        _device.Announce("25 00 32 01");
        await changed.Task.WaitAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new Battery(50, true), headset.State.Battery);
    }

    [Fact]
    public async Task Unknown_announcements_are_passed_on_and_change_nothing()
    {
        await using var headset = await ConnectAsync();
        var unknown = new TaskCompletionSource<Frame>();
        headset.UnknownNotification += unknown.SetResult;
        headset.StateChanged += () => Assert.Fail("Nothing we know changed");

        _device.Announce("c9 01 00 05 6f 70 41 53 4d 00");

        Assert.Equal(0xc9, (await unknown.Task.WaitAsync(TestContext.Current.CancellationToken)).Payload[0]);
    }

    [Fact]
    public async Task A_frame_sent_twice_counts_once()
    {
        await using var headset = await ConnectAsync();
        var seen = 0;
        headset.StateChanged += () => Interlocked.Increment(ref seen);
        var frame = new Frame(FrameType.Table1, 0, Hex.Parse("25 00 32 01"));

        _device.Send(frame);
        _device.Send(frame);
        _device.Send(frame with { Sequence = 1 });
        await headset.ReadWornAsync(); // by now they've been read

        Assert.Equal(2, seen);
    }

    [Fact]
    public async Task An_announcement_doesnt_pass_for_an_answer()
    {
        await using var headset = await ConnectAsync();
        _device.IsBusy = true;

        var read = headset.ReadBatteryAsync();
        _device.Announce("f7 0c 00 01");
        _device.Announce("23 00 0a 00");
        await read;

        Assert.Equal(10, headset.State.Battery?.Level);
        Assert.True(headset.State.SpeakToChat);
    }

    [Fact]
    public async Task What_cant_be_read_stays_as_it_was()
    {
        await using var headset = await ConnectAsync(new HeadsetState { Dsee = true });
        _device.Answer("e7 01"); // too short to mean anything

        await headset.RefreshAsync();

        Assert.True(headset.State.Dsee);
        Assert.Equal(78, headset.State.Battery?.Level);
    }

    [Fact]
    public async Task A_new_link_forgets_what_may_no_longer_be_true()
    {
        var last = new HeadsetState
        {
            IsWorn = false,
            Battery = new Battery(3, false),
            Codec = "LDAC",
        };

        await using var headset = await ConnectAsync(last);

        Assert.Null(headset.State.IsWorn);
        Assert.Null(headset.State.Battery);
        Assert.Equal("LDAC", headset.State.Codec);
    }

    [Fact]
    public async Task Without_an_answer_it_times_out()
    {
        await using var headset = await ConnectAsync();
        _device.IsSilent = true;

        var read = headset.ReadBatteryAsync();
        var set = headset.SetDseeAsync(true);

        await _time.RunUntilAsync(() => read.IsCompleted && set.IsCompleted);
        await Assert.ThrowsAsync<SonyTimeoutException>(() => read);
        await Assert.ThrowsAsync<SonyTimeoutException>(() => set);
        Assert.True(headset.IsConnected);
    }

    [Fact]
    public async Task A_headset_busy_elsewhere_fails_to_connect_and_is_let_go()
    {
        _device.IsBusy = true;

        var connect = ConnectAsync();

        await _time.RunUntilAsync(() => connect.IsCompleted);
        await Assert.ThrowsAsync<SonyTimeoutException>(() => connect);
        Assert.True(_device.IsClosed);
    }

    [Fact]
    public async Task A_closed_link_fails_what_was_waiting_and_what_comes_after()
    {
        await using var headset = await ConnectAsync();
        _device.IsBusy = true;

        var read = headset.ReadBatteryAsync();
        _device.Close();

        await Assert.ThrowsAsync<SonyDisconnectedException>(() => read);
        await headset.Completion;
        await Assert.ThrowsAsync<SonyDisconnectedException>(() => headset.ReadBatteryAsync());
        Assert.False(headset.IsConnected);
    }

    private Task<Headset> ConnectAsync(HeadsetState? last = null) => Headset.ConnectAsync(_device, last, time: _time);
}
