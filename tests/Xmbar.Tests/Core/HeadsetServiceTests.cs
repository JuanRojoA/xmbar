using Microsoft.Extensions.Time.Testing;
using Xmbar.Core;
using Xmbar.Tests.Fakes;

namespace Xmbar.Tests.Core;

public sealed class HeadsetServiceTests : IAsyncLifetime
{
    private readonly FakeTimeProvider _time = new();
    private readonly FakeRadio _radio = new();
    private readonly List<string> _failures = [];
    private readonly HeadsetService _service;

    public HeadsetServiceTests()
    {
        _service = new HeadsetService(_radio, _time);
        _service.LinkFailed += _failures.Add;
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync() => _service.DisposeAsync();

    [Fact]
    public async Task Leaves_the_headset_alone_until_someone_holds_the_link()
    {
        _service.Start();

        await _time.RunForAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(LinkStatus.Idle, _service.Status);
        Assert.Equal("My XM6", _service.DeviceName);
        Assert.Equal(0, _radio.Attempts);
    }

    [Fact]
    public async Task Connects_and_reads_the_settings_when_held()
    {
        await ConnectAsync();

        Assert.Equal(78, _service.State.Battery?.Level);
        Assert.Equal(NoiseMode.NoiseCancelling, _service.State.NoiseControl?.Mode);
    }

    [Fact]
    public async Task Frees_the_link_15_seconds_after_the_last_release()
    {
        await ConnectAsync();
        _service.Hold();
        _service.Release();
        await _time.RunForAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(LinkStatus.Connected, _service.Status);

        _service.Release();
        var took = await StatusAsync(LinkStatus.Idle);

        Assert.InRange(took.TotalSeconds, 14.9, 16);
        Assert.True(Assert.Single(_radio.Links).IsClosed);
        Assert.Equal(78, _service.State.Battery?.Level); // still what it said last
    }

    [Fact]
    public async Task Held_again_while_lingering_it_keeps_the_same_link()
    {
        await ConnectAsync();

        _service.Release();
        await _time.RunForAsync(TimeSpan.FromSeconds(10));
        _service.Hold();
        await _time.RunForAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(LinkStatus.Connected, _service.Status);
        Assert.Single(_radio.Links);
    }

    [Fact]
    public async Task Follows_the_headset_as_it_connects_and_disconnects()
    {
        _radio.SetConnected(false);
        _service.Start();
        _service.Hold();
        await StatusAsync(LinkStatus.Searching);

        _radio.SetConnected(true);
        await StatusAsync(LinkStatus.Connected);

        _radio.SetConnected(false);
        _radio.Links[0].Close();
        await StatusAsync(LinkStatus.Searching);
        Assert.Empty(_failures);
    }

    [Fact]
    public async Task Reopens_a_link_the_headset_closed()
    {
        await ConnectAsync();

        _radio.Links[0].Close();
        await _time.RunUntilAsync(() => _radio.Links.Count == 2);

        await StatusAsync(LinkStatus.Connected);
    }

    [Fact]
    public async Task Looks_for_a_headset_paired_later()
    {
        _radio.IsPaired = false;
        _service.Start();
        await StatusAsync(LinkStatus.Searching);

        _radio.IsPaired = true;

        Assert.InRange((await StatusAsync(LinkStatus.Idle)).TotalSeconds, 1, 31);
    }

    [Fact]
    public async Task One_refusal_is_not_in_use()
    {
        _radio.Refuses = true;
        _service.Start();
        _service.Hold();
        await _time.RunUntilAsync(() => _radio.Attempts == 1);

        _radio.Refuses = false;
        await StatusAsync(LinkStatus.Connected);

        Assert.Empty(_failures);
    }

    [Fact]
    public async Task Says_in_use_after_a_couple_of_seconds_of_refusals_and_only_once()
    {
        _radio.Refuses = true;
        _service.Start();
        _service.Hold();

        var took = await StatusAsync(LinkStatus.InUse);
        var statuses = RecordStatuses();
        await _time.RunForAsync(TimeSpan.FromSeconds(90));

        Assert.InRange(took.TotalSeconds, 1.75, 3);
        Assert.Contains("Refused", Assert.Single(_failures), StringComparison.Ordinal);
        Assert.Empty(statuses); // the retries are quiet
        Assert.InRange(_radio.Attempts, 7, 9); // after 4, 8, 16, 30 and 30 seconds
    }

    [Fact]
    public async Task Says_in_use_when_the_headset_accepts_but_never_answers()
    {
        _radio.Prepare = headset => headset.IsBusy = true;
        _service.Start();
        _service.Hold();

        var took = await StatusAsync(LinkStatus.InUse);

        Assert.InRange(took.TotalSeconds, 4, 6);
        Assert.All(_radio.Links, headset => Assert.True(headset.IsClosed));
    }

    [Fact]
    public async Task In_use_it_connects_by_itself_once_the_other_app_lets_go()
    {
        await GoInUseAsync();

        _radio.Refuses = false;

        Assert.InRange((await StatusAsync(LinkStatus.Connected)).TotalSeconds, 0, 5);
    }

    [Fact]
    public async Task Retry_shows_at_once_and_starts_over()
    {
        await GoInUseAsync();
        var attempts = _radio.Attempts;

        _service.Retry();

        Assert.Equal(LinkStatus.Connecting, _service.Status);
        await _time.RunUntilAsync(() => _radio.Attempts > attempts, TimeSpan.FromSeconds(1));
        await _time.RunUntilAsync(() => _failures.Count == 2);
        Assert.Equal(LinkStatus.InUse, _service.Status);
    }

    [Fact]
    public async Task Retry_does_nothing_unless_the_link_is_held()
    {
        await GoInUseAsync();
        _service.Release();
        await StatusAsync(LinkStatus.Idle);

        _service.Retry();
        await _time.RunForAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(LinkStatus.Idle, _service.Status);
    }

    [Fact]
    public async Task A_command_waits_for_a_link_that_is_opening_and_goes_before_the_settings()
    {
        _service.Start();
        _service.Hold();

        var ran = _service.RunAsync(headset => headset.SetDseeAsync(true));
        await _time.RunUntilAsync(() => ran.IsCompleted);
        await StatusAsync(LinkStatus.Connected);

        Assert.True(await ran);
        Assert.Equal(["00 00", "e8 01 01", "f2 10"], _radio.Links[0].Received.Take(3));
    }

    [Fact]
    public async Task A_command_gives_up_as_soon_as_the_link_is_in_use()
    {
        _radio.Refuses = true;
        _service.Start();
        _service.Hold();

        var ran = _service.RunAsync(headset => headset.SetDseeAsync(true));
        var took = await _time.RunUntilAsync(() => ran.IsCompleted);

        Assert.False(await ran);
        Assert.InRange(took.TotalSeconds, 1.75, 3);
    }

    [Fact]
    public async Task A_command_gives_up_as_soon_as_theres_no_headset()
    {
        _radio.SetConnected(false);
        _service.Start();
        _service.Hold();

        var ran = _service.RunAsync(headset => headset.SetDseeAsync(true));
        var took = await _time.RunUntilAsync(() => ran.IsCompleted);

        Assert.False(await ran);
        Assert.InRange(took.TotalSeconds, 0, 1);
        Assert.False(await _service.RunAsync(headset => headset.SetDseeAsync(true))); // and at once from then on
    }

    [Fact]
    public async Task A_command_without_a_link_fails_right_away()
    {
        _service.Start();
        await StatusAsync(LinkStatus.Idle);

        Assert.False(await _service.RunAsync(headset => headset.SetDseeAsync(true)));
    }

    [Fact]
    public async Task Replaces_a_link_the_headset_stopped_answering()
    {
        await ConnectAsync();
        _radio.Links[0].IsSilent = true;

        for (var i = 0; i < 3; i++)
        {
            var ran = _service.RunAsync(headset => headset.SetDseeAsync(true));
            await _time.RunUntilAsync(() => ran.IsCompleted);
            Assert.False(await ran);
        }

        await _time.RunUntilAsync(() => _radio.Links.Count == 2);
        await StatusAsync(LinkStatus.Connected);
        Assert.True(await _service.RunAsync(headset => headset.SetDseeAsync(true)));
    }

    [Fact]
    public async Task Reads_the_battery_every_5_minutes()
    {
        await ConnectAsync();
        _radio.Links[0].Answer("23 00 28 00");

        var took = await _time.RunUntilAsync(() => _service.State.Battery?.Level == 40, TimeSpan.FromMinutes(6));

        Assert.InRange(took.TotalMinutes, 4.9, 5.1);
    }

    [Fact]
    public async Task Announced_changes_are_passed_on()
    {
        await ConnectAsync();
        var changed = 0;
        _service.Changed += () => changed++;

        _radio.Links[0].Announce("69 19 01 01 01 00 05 00 00");
        await _time.RunUntilAsync(() => changed > 0);

        Assert.Equal(new NoiseControl(NoiseMode.Ambient, 5, false), _service.State.NoiseControl);
    }

    [Fact]
    public async Task Shows_the_settings_from_an_earlier_run_until_it_connects()
    {
        var last = new HeadsetState { NoiseControl = new NoiseControl(NoiseMode.Off, 3, false) };

        _service.Start(address: 1, last);
        await StatusAsync(LinkStatus.Idle);

        Assert.Equal(last, _service.State);
    }

    [Fact]
    public async Task Disposing_closes_the_link()
    {
        await ConnectAsync();

        await _service.DisposeAsync();

        Assert.True(_radio.Links[0].IsClosed);
    }

    private Task<TimeSpan> StatusAsync(LinkStatus status) => _time.RunUntilAsync(() => _service.Status == status);

    private async Task ConnectAsync()
    {
        _service.Start();
        _service.Hold();
        await StatusAsync(LinkStatus.Connected);
    }

    private async Task GoInUseAsync()
    {
        _radio.Refuses = true;
        _service.Start();
        _service.Hold();
        await StatusAsync(LinkStatus.InUse);
    }

    private List<LinkStatus> RecordStatuses()
    {
        var statuses = new List<LinkStatus>();
        var last = _service.Status;
        _service.Changed += () =>
        {
            if (_service.Status != last)
            {
                statuses.Add(last = _service.Status);
            }
        };
        return statuses;
    }
}
