using Microsoft.Extensions.Time.Testing;
using Xmbar.Core;
using Xmbar.Tests.Fakes;
using Xmbar.ViewModels;

namespace Xmbar.Tests.ViewModels;

public sealed class HeadsetViewModelTests : IDisposable
{
    private const int Heavy = 1;
    private const int Manual = 6;
    private const int Custom1 = 7;

    private static readonly HeadsetState Known = new()
    {
        NoiseControl = new NoiseControl(NoiseMode.Ambient, 12, true),
        Battery = new Battery(78, false),
    };

    private readonly FakeTimeProvider _time = new();
    private readonly FakeHeadsetService _service = new();
    private readonly HeadsetViewModel _flyout;

    public HeadsetViewModelTests()
    {
        _flyout = InlineContext.Create(() => new HeadsetViewModel(_service, time: _time));
        _flyout.IsActive = true;
    }

    public void Dispose() => _flyout.Dispose();

    [Fact]
    public void Holds_the_link_only_while_active()
    {
        Assert.Equal(1, _service.Holds);

        _flyout.IsActive = true;
        Assert.Equal(1, _service.Holds);

        _flyout.IsActive = false;
        _flyout.Dispose();
        Assert.Equal(0, _service.Holds);
    }

    [Theory]
    [InlineData(LinkStatus.Searching, "Disconnected", false, false, true)]
    [InlineData(LinkStatus.InUse, "In use by another app", false, false, true)]
    [InlineData(LinkStatus.Connecting, "Connecting", true, false, false)]
    [InlineData(LinkStatus.Idle, "Connecting", true, false, false)] // about to
    [InlineData(LinkStatus.Connected, "", true, true, false)]
    public void Shows_what_fits_the_connection(LinkStatus status, string text, bool settings, bool battery, bool away)
    {
        _service.Show(status, Known);

        Assert.Equal(text, _flyout.StatusText);
        Assert.Equal((settings, battery, away), (_flyout.HasSettings, _flyout.HasBattery, _flyout.IsAway));
    }

    [Fact]
    public void Without_settings_seen_before_connecting_shows_none()
    {
        _service.Show(LinkStatus.Connecting, new HeadsetState());

        Assert.False(_flyout.HasSettings);
    }

    [Fact]
    public void Trying_again_after_a_failure_shows_no_settings_until_it_works()
    {
        _service.Show(LinkStatus.InUse, Known);

        _service.Show(LinkStatus.Connecting);
        Assert.False(_flyout.HasSettings);

        _service.Show(LinkStatus.Connected);
        Assert.True(_flyout.HasSettings);

        _service.Show(LinkStatus.Connecting);
        Assert.True(_flyout.HasSettings);
    }

    [Fact]
    public void A_closed_flyout_ignores_changes_but_the_app_window_follows_them()
    {
        using var window = InlineContext.Create(() => new HeadsetViewModel(_service, isAppWindow: true));
        _flyout.IsActive = false;
        var (flyout, app) = (0, 0);
        _flyout.PropertyChanged += (_, _) => flyout++;
        window.PropertyChanged += (_, _) => app++;

        _service.Show(LinkStatus.Idle, Known);

        Assert.Equal((0, 1), (flyout, app));
        Assert.True(window.HasSettings);
        Assert.True(window.HasBattery);
        Assert.Equal("", window.StatusText);
    }

    [Fact]
    public async Task Only_the_app_window_reads_the_details_once_per_link()
    {
        using var window = InlineContext.Create(() => new HeadsetViewModel(_service, isAppWindow: true));
        await _service.ConnectAsync();
        _service.Show(LinkStatus.Connected);
        _service.LetThrough();

        await Eventually.TrueAsync(() => _service.State.Firmware is not null);
        Assert.Equal(1, _service.Commands);
        Assert.True(window.HasDetails);
        Assert.True(window.KnowsAutoSwitch && window.KnowsPauseWhenTakenOff && window.KnowsPowerOffWhenTakenOff);

        _service.Show(LinkStatus.Idle);
        _service.Show(LinkStatus.Connected);
        Assert.Equal(2, _service.Commands);
    }

    [Fact]
    public async Task A_pick_shows_at_once_and_reaches_the_headset()
    {
        await _service.ConnectAsync();

        _flyout.ModeIndex = 1;
        Assert.True(_flyout.IsAmbient);
        Assert.Equal(NoiseMode.NoiseCancelling, _service.State.NoiseControl?.Mode);

        _service.LetThrough();
        await Eventually.TrueAsync(() => _service.State.NoiseControl?.Mode == NoiseMode.Ambient);
        Assert.True(_flyout.IsAmbient);
    }

    [Fact]
    public async Task A_pick_that_fails_goes_back()
    {
        _service.Show(LinkStatus.Connected, Known);

        _flyout.ModeIndex = 2;
        Assert.Equal(2, _flyout.ModeIndex);
        _service.LetThrough();

        await Eventually.TrueAsync(() => _flyout.ModeIndex == 1);
    }

    [Fact]
    public async Task Of_quick_picks_only_the_first_and_last_are_sent()
    {
        await _service.ConnectAsync();

        _flyout.ModeIndex = 1;
        _flyout.ModeIndex = 2;
        _flyout.ModeIndex = 0;
        _flyout.ModeIndex = 2;
        _service.LetThrough(5);

        await Eventually.TrueAsync(() => _service.State.NoiseControl?.Mode == NoiseMode.Off);
        Assert.Equal(["68 19 01 01 01 01 14 00 00", "68 19 01 00 00 01 14 00 00"], _service.Device.Received);
    }

    [Fact]
    public async Task A_control_repeating_what_it_shows_sends_nothing()
    {
        await _service.ConnectAsync();

        _flyout.ModeIndex = _flyout.ModeIndex;
        _flyout.AmbientLevel = _flyout.AmbientLevel;
        _flyout.FocusOnVoice = _flyout.FocusOnVoice;
        _flyout.PresetIndex = _flyout.PresetIndex;
        _flyout.Bands = [.. _flyout.Bands];
        _flyout.Dsee = _flyout.Dsee;
        _flyout.SpeakToChat = _flyout.SpeakToChat;
        _flyout.SourceIndex = _flyout.SourceIndex;
        _flyout.ModeIndex = -1;
        _flyout.PresetIndex = -1;
        _flyout.SourceIndex = -1;

        Assert.Equal(0, _service.Commands);
    }

    [Fact]
    public async Task A_level_out_of_range_shows_as_the_slider_would()
    {
        _service.Device.Answer("67 19 01 00 00 00 00 00 00");
        await _service.ConnectAsync();

        Assert.Equal(1, _flyout.AmbientLevel);
        _flyout.AmbientLevel = 1; // the slider, saying it shows 1

        Assert.Equal(0, _service.Commands);
    }

    [Fact]
    public async Task The_level_is_sent_once_the_slider_rests()
    {
        await _service.ConnectAsync();
        _service.LetThrough(10);

        foreach (var level in new[] { 19, 15, 11, 8 })
        {
            _flyout.AmbientLevel = level;
            Assert.Equal(level, _flyout.AmbientLevel);
            await _time.RunForAsync(TimeSpan.FromMilliseconds(50));
        }

        Assert.Empty(_service.Device.Received);
        await _time.RunUntilAsync(() => _service.State.NoiseControl?.AmbientLevel == 8);
        Assert.Equal(["68 19 01 01 01 01 08 00 00"], _service.Device.Received);
    }

    [Fact]
    public async Task Bands_moved_on_a_fixed_preset_are_saved_in_manual()
    {
        _service.LetThrough(5);
        await _service.ConnectAsync();
        _flyout.PresetIndex = Heavy;
        await Eventually.TrueAsync(() => _service.State.Equalizer?.Preset == 0x30 && _flyout.Bands.Count == 10);

        _flyout.Bands = [7, 6, 6, 6, 6, 6, 6, 6, 6, 6];

        Assert.Equal(Manual, _flyout.PresetIndex);
        Assert.True(_flyout.CanFlatten);
        await Eventually.TrueAsync(() => _service.State.Equalizer is { Preset: 0xa0, Bands: [7, ..] });
    }

    [Fact]
    public async Task Bands_moved_on_an_editable_preset_stay_in_it()
    {
        _service.LetThrough(5);
        await _service.ConnectAsync();
        _flyout.PresetIndex = Custom1;
        await Eventually.TrueAsync(() => _service.State.Equalizer?.Preset == 0xa1 && _flyout.Bands.Count == 10);

        _flyout.Bands = [7, 6, 6, 6, 6, 6, 6, 6, 6, 6];
        await Eventually.TrueAsync(() => _service.State.Equalizer is { Preset: 0xa1, Bands: [7, ..] });
        Assert.Equal(Custom1, _flyout.PresetIndex);

        _flyout.Flatten();
        await Eventually.TrueAsync(() => _service.State.Equalizer is { Preset: 0xa1, Bands: [6, ..] });
        Assert.False(_flyout.CanFlatten);
    }

    [Fact]
    public async Task Bands_of_the_last_preset_are_not_saved_in_one_just_picked()
    {
        await _service.ConnectAsync();
        _flyout.PresetIndex = Custom1; // its own bands aren't in yet

        _flyout.Bands = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        _service.LetThrough(5);
        await Eventually.TrueAsync(() => _service.State.Equalizer?.Preset == 0xa1);

        Assert.DoesNotContain(_service.Device.Received, command =>
            command.StartsWith("58 04 a1 0a", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Switches_devices()
    {
        await _service.ConnectAsync();
        Assert.Equal(["DESK", "Ana’s 5"], _flyout.SourceNames);
        Assert.Equal(0, _flyout.SourceIndex);

        _flyout.SourceIndex = 1;
        Assert.Equal(1, _flyout.SourceIndex);
        _service.LetThrough();

        await Eventually.TrueAsync(() => _service.State.Devices![1].IsPlaying);
        Assert.Equal(1, _flyout.SourceIndex);
    }

    [Fact]
    public void One_device_leaves_nothing_to_choose()
    {
        _service.Show(LinkStatus.Connected, Known with { Devices = [new("1", "DESK", true)] });

        Assert.False(_flyout.HasSources);
    }

    [Fact]
    public async Task Changes_made_on_the_headset_show()
    {
        await _service.ConnectAsync();
        var changes = 0;
        _flyout.PropertyChanged += (_, _) => changes++;

        _service.Device.Announce("69 19 01 01 01 00 05 00 00");

        await Eventually.TrueAsync(() => changes > 0);
        Assert.Equal((1, 5, false), (_flyout.ModeIndex, _flyout.AmbientLevel, _flyout.FocusOnVoice));
    }
}
