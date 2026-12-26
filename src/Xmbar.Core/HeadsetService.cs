using Xmbar.Common;
using Xmbar.Core.Bluetooth;

namespace Xmbar.Core;

/// <summary>
/// Opens the control link to the paired headset only while someone holds it, and closes it
/// <see cref="Linger"/> after the last release: the headset accepts one at a time, so keeping it
/// would lock out the phone app. Waits for Bluetooth events rather than polling.
/// </summary>
/// <remarks>One loop owns the link; everyone else changes a field and wakes it.</remarks>
public sealed class HeadsetService(IHeadsetRadio radio, TimeProvider? time = null) : IHeadsetService, IAsyncDisposable
{
    internal static readonly TimeSpan Linger = TimeSpan.FromSeconds(15);

    private const int MaxTimeouts = 3; // in a row

    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReopenPause = TimeSpan.FromSeconds(1); // after the headset closes the link
    private static readonly TimeSpan BatteryPoll = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan PairingPoll = TimeSpan.FromSeconds(30); // while no headset is paired
    private static readonly TimeSpan CommandPoll = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan CommandLinkTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly RetrySchedule _retries = new(time ?? TimeProvider.System);
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _statusLock = new(); // Retry changes it from the caller's thread

    private readonly Signal _wake = new();
    private readonly Signal _linkSettled = new(); // opened, or known not to for now

    private Task _loop = Task.CompletedTask;
    private Task _woken = Task.CompletedTask; // the wake the loop is listening for
    private ulong _address;
    private IHeadsetDevice? _device;
    private volatile Headset? _headset;
    private volatile HeadsetState _last = new(); // from the last link
    private volatile int _holders;
    private volatile int _commands; // running, or waiting for the link
    private int _timeouts;

    public event Action? Changed;

    public event Action<string>? Trace;

    /// <summary>Raised once per run of failures, on reaching <see cref="LinkStatus.InUse"/>, with the reason.</summary>
    public event Action<string>? LinkFailed;

    public LinkStatus Status { get; private set; } = LinkStatus.Idle;

    public string DeviceName => _device?.Name ?? HeadsetModel.Name;

    public HeadsetState State => _headset?.State ?? _last;

    private bool IsHeld => _holders > 0;

    /// <summary>There's no point in waiting for a link.</summary>
    private bool IsOutOfReach => Status is LinkStatus.Searching or LinkStatus.InUse;

    /// <param name="address">The headset's address if known; saves looking through the paired devices.</param>
    /// <param name="last">Settings from an earlier run, shown until the link delivers fresh ones.</param>
    public void Start(ulong address = 0, HeadsetState? last = null)
    {
        _address = address;
        _last = last ?? _last;
        _loop = Task.Run(RunAsync);
    }

    public void Hold()
    {
        if (Interlocked.Increment(ref _holders) == 1)
        {
            _wake.Raise();
        }
    }

    public void Release()
    {
        if (Interlocked.Decrement(ref _holders) == 0)
        {
            _wake.Raise();
        }
    }

    public void Retry()
    {
        if (!IsHeld)
        {
            return;
        }

        // Shown at once, even if a background attempt is still running.
        SetStatus(LinkStatus.Connecting, onlyFrom: LinkStatus.InUse);
        _wake.Raise();
    }

    public async Task<bool> RunAsync(Func<Headset, Task> command)
    {
        Interlocked.Increment(ref _commands);
        try
        {
            return await FindLinkAsync() is { } headset && await RunAsync(headset, command);
        }
        finally
        {
            Interlocked.Decrement(ref _commands);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        if (_headset is { } headset)
        {
            await headset.DisposeAsync();
        }

        await Task.WhenAny(_loop, Task.Delay(StopTimeout, _time));
        _device?.Dispose();
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            // Taken first, so that a wake during an attempt also cuts the pause after it short.
            _woken = _wake.Next;
            TimeSpan pause;
            try
            {
                pause = await TryOnceAsync();
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                pause = OnFailure(ex);
            }

            await WaitAsync(pause);
            if (_woken.IsCompleted)
            {
                _retries.Reset();
            }
        }
    }

    /// <summary>Uses the link if there's one to be had and someone wants it.</summary>
    /// <returns>How long to wait before looking again, unless woken.</returns>
    private async Task<TimeSpan> TryOnceAsync()
    {
        _device ??= await FindDeviceAsync();
        if (_device is not { IsConnected: true })
        {
            _retries.Reset();
            SetStatus(LinkStatus.Searching);
            return _device is null ? PairingPoll : Timeout.InfiniteTimeSpan;
        }

        if (!IsHeld)
        {
            _retries.Reset();
            SetStatus(LinkStatus.Idle);
            return Timeout.InfiniteTimeSpan;
        }

        // Only a new run shows as connecting; retries while in use stay quiet.
        if (_retries.Failures == 0)
        {
            _retries.Start();
            SetStatus(LinkStatus.Connecting);
        }

        await using var headset = await OpenAsync(_device);
        try
        {
            _headset = headset;
            await UseAsync(headset);
        }
        finally
        {
            _last = headset.State;
            _headset = null;
        }

        return IsHeld ? ReopenPause : TimeSpan.Zero;
    }

    private async Task<IHeadsetDevice?> FindDeviceAsync()
    {
        var device = await radio.FindAsync(_address);
        if (device is null)
        {
            _address = 0; // it may have been paired again, or replaced
            return null;
        }

        device.ConnectionChanged += _wake.Raise;
        return device;
    }

    private async Task<Headset> OpenAsync(IHeadsetDevice device)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        using var timer = _time.CreateTimer(_ => limit.Cancel(), null, OpenTimeout, Timeout.InfiniteTimeSpan);
        var transport = await device.OpenAsync(limit.Token);
        return await Headset.ConnectAsync(transport, _last, Trace, _time);
    }

    /// <summary>Returns when the link was released or the headset closed it.</summary>
    private async Task UseAsync(Headset headset)
    {
        _timeouts = 0;
        _retries.Opened();
        _linkSettled.Raise();

        // Commands that were waiting go first. With the headset busy streaming from a phone,
        // reading the settings takes over a second.
        while (_commands > 0 && headset.IsConnected)
        {
            await Task.Delay(CommandPoll, _time, _stop.Token);
        }

        headset.StateChanged += () => Changed?.Invoke();
        await headset.RefreshAsync();
        if (!headset.IsConnected)
        {
            throw new SonyDisconnectedException("The link closed while reading the settings");
        }

        _retries.Reset();
        SetStatus(LinkStatus.Connected);

        var polled = _time.GetTimestamp();
        while (headset.IsConnected)
        {
            _woken = _wake.Next;
            if (IsHeld)
            {
                await WaitAsync(BatteryPoll, headset.Completion);
            }
            else
            {
                await WaitAsync(Linger, headset.Completion);
                if (!IsHeld)
                {
                    return;
                }
            }

            if (_time.GetElapsedTime(polled) >= BatteryPoll)
            {
                polled = _time.GetTimestamp();
                await RunAsync(headset, h => h.ReadBatteryAsync());
            }
        }
    }

    private TimeSpan OnFailure(Exception ex)
    {
        Trace?.Invoke($"link: {ex.Message}");
        _retries.Failed();
        if (_device is not { IsConnected: true })
        {
            SetStatus(LinkStatus.Searching);
            return _retries.NextBackoff();
        }

        if (_woken.IsCompleted) // asked again meanwhile: a new run
        {
            return TimeSpan.Zero;
        }

        if (!_retries.IsInUse)
        {
            SetStatus(LinkStatus.Connecting);
        }
        else if (SetStatus(LinkStatus.InUse))
        {
            LinkFailed?.Invoke(
                $"in use after {_retries.Failures} failures in {_retries.Elapsed.TotalMilliseconds:0} ms: "
                    + $"{ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message.ReplaceLineEndings(" ")}"
            );
        }

        return _retries.NextPause();
    }

    /// <summary>The link, waiting for it while it's still opening.</summary>
    private async Task<Headset?> FindLinkAsync()
    {
        var settled = _linkSettled.Next; // before looking, or it could settle in between
        if (IsHeld && _headset is null && !IsOutOfReach)
        {
            await Task.WhenAny(settled, Task.Delay(CommandLinkTimeout, _time, _stop.Token));
        }

        return _headset;
    }

    private async Task<bool> RunAsync(Headset headset, Func<Headset, Task> command)
    {
        try
        {
            await command(headset);
            _timeouts = 0;
            Changed?.Invoke();
            return true;
        }
        catch (SonyException ex)
        {
            Trace?.Invoke(ex.Message);
            // A link the headset stopped answering stays open; drop it, and the loop opens another.
            if (ex is SonyTimeoutException && ++_timeouts >= MaxTimeouts)
            {
                await headset.DisposeAsync();
            }

            return false;
        }
    }

    /// <summary>Waits until woken, for at most this long, or until <paramref name="end"/>.</summary>
    private async Task WaitAsync(TimeSpan timeout, Task? end = null)
    {
        using var done = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        var delay = Task.Delay(timeout, _time, done.Token);
        await Task.WhenAny(_woken, delay, end ?? delay);
        await done.CancelAsync();
        _stop.Token.ThrowIfCancellationRequested();
    }

    /// <returns>Whether it changed.</returns>
    private bool SetStatus(LinkStatus status, LinkStatus? onlyFrom = null)
    {
        lock (_statusLock)
        {
            if (Status == status || (onlyFrom is not null && Status != onlyFrom))
            {
                return false;
            }

            Status = status;
        }

        if (IsOutOfReach)
        {
            _linkSettled.Raise(); // commands waiting for the link give up
        }

        Changed?.Invoke();
        return true;
    }
}
