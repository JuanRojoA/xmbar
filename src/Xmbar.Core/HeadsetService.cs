using System.Diagnostics;
using Windows.Devices.Bluetooth;

namespace Xmbar.Core;

/// <summary>
/// Searching: the headset isn't connected to this PC. Idle: it is, but xmbar holds no control
/// link, leaving the headset's single control channel to other devices (the phone app).
/// InUse: it is, but the control link keeps failing: another program here, such as Sony Device
/// Center, has it. A phone's Sony app doesn't get in the way: the headset drops it for us.
/// Retried in the background until it opens.
/// </summary>
public enum LinkStatus { Searching, Idle, Connecting, Connected, InUse }

/// <summary>
/// Opens the control link to the paired XM6 only while someone holds it (the flyout is open),
/// and closes it <see cref="Linger"/> after the last release: the headset accepts one control
/// link at a time, so keeping it open would lock out the phone app. Waits on Bluetooth events
/// rather than polling, retries with backoff and drops a link that stops answering. All events
/// are raised on background threads.
/// </summary>
public sealed class HeadsetService : IAsyncDisposable
{
    static readonly TimeSpan[] Backoff = [.. new[] { 4, 8, 16, 30 }.Select(s => TimeSpan.FromSeconds(s))];
    static readonly TimeSpan QuickRetry = TimeSpan.FromMilliseconds(750); // until it counts as in use
    static readonly TimeSpan Reopen = TimeSpan.FromSeconds(1);            // after the headset closes a link
    // In use takes two failures and this long since the first attempt: one alone can be the
    // headset still starting up. Refusals get there in 2-3 s, unanswered handshakes (2 s each) in 5.
    static readonly TimeSpan InUseAfter = TimeSpan.FromSeconds(1.75);
    static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(5);
    static readonly TimeSpan BatteryPoll = TimeSpan.FromMinutes(5);
    static readonly TimeSpan DevicePoll = TimeSpan.FromSeconds(30); // only while no XM6 is paired
    static readonly TimeSpan Linger = TimeSpan.FromSeconds(15);
    static readonly TimeSpan LinkWait = TimeSpan.FromSeconds(6);

    readonly CancellationTokenSource _cts = new();
    TaskCompletionSource _signal = NewSignal();
    Task? _loop;
    Headset? _headset;
    BluetoothDevice? _device;
    int _consecutiveTimeouts;
    volatile int _commands;       // running or waiting for the link
    volatile bool _held;
    HeadsetState? _last;          // state of the last link, shown while reconnecting
    ulong _address;
    volatile TaskCompletionSource _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public LinkStatus Status { get; private set; } = LinkStatus.Idle;
    public string? DeviceName { get; private set; }

    public HeadsetState State => _demo ?? _headset?.State ?? _last ?? new HeadsetState();

    /// <summary>True once a link has delivered state, so the controls can show it while reconnecting.</summary>
    public bool HasState => State.NoiseControl is not null;

    /// <summary>Asks for the control link (true) or lets it close after <see cref="Linger"/> (false).</summary>
    /// <remarks>Counted: the link stays while anyone holds it. Call from one thread.</remarks>
    public void Hold(bool held)
    {
        _holders += held ? 1 : -1;
        if (_held == _holders > 0) return;
        _held = _holders > 0;
        Wake();
    }

    int _holders;

    /// <summary>Tries the link again now, as if for the first time. Does nothing unless it's held.</summary>
    public void Retry()
    {
        if (!_held) return;
        // Shown at once, even if a background attempt is still running.
        SetStatus(LinkStatus.Connecting, from: LinkStatus.InUse);
        Wake();
    }

    static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    void Wake() => Interlocked.Exchange(ref _signal, NewSignal()).TrySetResult();

    /// <summary>Waits for a wake signal captured before the caller checked its conditions.</summary>
    async Task WaitAsync(Task signal, TimeSpan timeout, Task? or = null)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        var delay = Task.Delay(timeout, timer.Token);
        await Task.WhenAny(or is null ? [signal, delay] : [signal, delay, or]);
        timer.Cancel();
        _cts.Token.ThrowIfCancellationRequested();
    }

    HeadsetState? _demo;

    /// <summary>Shows a fixed state without a headset (screenshots, UI work).</summary>
    public void SetDemo(LinkStatus status, HeadsetState state, string name = "WH-1000XM6")
    {
        _demo = state;
        DeviceName = name;
        Status = status;
        Changed?.Invoke();
    }

    public event Action? Changed;
    public event Action<string>? Trace;

    /// <summary>Raised once per run of failures, on reaching <see cref="LinkStatus.InUse"/>, with the last error.</summary>
    public event Action<string>? LinkFailed;

    /// <param name="address">The headset's address if known; saves enumerating paired devices.</param>
    /// <param name="last">Settings from an earlier run, shown until the link delivers fresh ones.</param>
    public void Start(ulong address = 0, HeadsetState? last = null)
    {
        _address = address;
        _last = last;
        _loop = Task.Run(RunAsync);
    }

    async Task RunAsync()
    {
        var failures = 0;      // in a row
        var quiet = 0;         // of those, the ones while in use
        var run = new Stopwatch(); // since the first attempt
        while (!_cts.IsCancellationRequested)
        {
            // Captured first, so a wake during an attempt also cuts the pause after it short.
            var signal = _signal.Task;
            TimeSpan pause;
            try
            {
                var device = await GetDeviceAsync();
                if (device?.ConnectionStatus != BluetoothConnectionStatus.Connected)
                {
                    SetStatus(LinkStatus.Searching);
                    await WaitAsync(signal, device is null ? DevicePoll : Timeout.InfiniteTimeSpan);
                    failures = 0;
                    continue;
                }
                if (!_held)
                {
                    SetStatus(LinkStatus.Idle);
                    await WaitAsync(signal, Timeout.InfiniteTimeSpan);
                    failures = 0;
                    continue;
                }

                // Only a new run shows as connecting; retries while in use stay quiet.
                if (failures == 0)
                {
                    quiet = 0;
                    run.Restart();
                    SetStatus(LinkStatus.Connecting);
                }
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
                limit.CancelAfter(ConnectLimit);
                await using var headset = await Headset.ConnectAsync(device, Trace, limit.Token, State.NoiseControl);
                _headset = headset;
                _consecutiveTimeouts = 0;
                // Commands waiting for the link go first: with the headset busy streaming from a
                // phone, reading the settings takes over a second.
                _linked.TrySetResult();
                while (_commands > 0 && headset.IsConnected) await Task.Delay(20, _cts.Token);

                var closed = new TaskCompletionSource();
                headset.Disconnected += () => closed.TrySetResult();
                headset.StateChanged += _ => Changed?.Invoke();

                await headset.RefreshAsync();
                // Refreshing swallows errors; a link closed by now never really opened.
                if (!headset.IsConnected) throw new SonyDisconnectedException("Link closed while reading settings");
                failures = 0;
                SetStatus(LinkStatus.Connected);

                var lastPoll = DateTime.UtcNow;
                while (!closed.Task.IsCompleted && !_cts.IsCancellationRequested)
                {
                    signal = _signal.Task;
                    if (!_held)
                    {
                        // Linger, then hand the channel back unless someone holds it again.
                        await WaitAsync(signal, Linger, closed.Task);
                        if (!_held) break;
                        continue;
                    }
                    await WaitAsync(signal, BatteryPoll, closed.Task);
                    if (closed.Task.IsCompleted) break;
                    if (DateTime.UtcNow - lastPoll >= BatteryPoll)
                    {
                        lastPoll = DateTime.UtcNow;
                        await RunAsync(h => h.GetBatteryAsync());
                    }
                }
                _last = headset.State;
                // Released on purpose, or closed by the headset (powered off, out of range, other host).
                pause = _held ? Reopen : TimeSpan.Zero;
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                Trace?.Invoke($"link: {ex.Message}");
                if (failures++ == 0 && _headset is not null) run.Restart(); // it had opened
                if (!BluetoothConnected)
                {
                    SetStatus(LinkStatus.Searching);
                    pause = Backoff[Math.Min(failures, Backoff.Length) - 1];
                }
                else if (signal.IsCompleted) pause = TimeSpan.Zero; // asked again meanwhile: a new run
                else if (failures < 2 || run.Elapsed < InUseAfter)
                {
                    SetStatus(LinkStatus.Connecting);
                    pause = QuickRetry;
                }
                else
                {
                    SetStatus(LinkStatus.InUse);
                    _linked.TrySetResult(); // commands waiting for the link give up
                    if (quiet == 0) LinkFailed?.Invoke($"in use after {failures} failures in {run.ElapsedMilliseconds} ms: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message.ReplaceLineEndings(" ")}");
                    pause = Backoff[Math.Min(quiet++, Backoff.Length - 1)];
                }
            }
            finally
            {
                if (_headset is not null) _last = _headset.State;
                _headset = null;
                if (_linked.Task.IsCompleted) _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            // Reopening the flyout, a reconnect or Retry goes ahead at once instead of sitting out the pause.
            try { await WaitAsync(signal, pause); } catch (OperationCanceledException) { break; }
            if (signal.IsCompleted) failures = 0;
        }
    }

    bool BluetoothConnected
    {
        get { try { return _device?.ConnectionStatus == BluetoothConnectionStatus.Connected; } catch { return false; } }
    }

    /// <summary>The paired XM6, kept open so its connection events keep arriving.</summary>
    async Task<BluetoothDevice?> GetDeviceAsync()
    {
        if (_device is not null) return _device;
        if (_address == 0)
            _address = (await RfcommTransport.FindPairedAsync(IsXm6)).OrderByDescending(h => h.Connected).FirstOrDefault()?.Address ?? 0;
        if (_address == 0) return null;
        _device = await BluetoothDevice.FromBluetoothAddressAsync(_address);
        if (_device is null) { _address = 0; return null; }
        _device.ConnectionStatusChanged += (_, _) => Wake();
        DeviceName = _device.Name;
        return _device;
    }

    static bool IsXm6(string name) => name.Contains("WH-1000XM6", StringComparison.OrdinalIgnoreCase);

    readonly Lock _statusLock = new(); // Retry sets it from the caller's thread

    void SetStatus(LinkStatus status, LinkStatus? from = null)
    {
        lock (_statusLock)
        {
            if (Status == status || (from is not null && Status != from)) return;
            Status = status;
        }
        Changed?.Invoke();
    }

    /// <summary>Runs a command on the live link. Returns false when there is no link or it failed.</summary>
    public async Task<bool> RunAsync(Func<Headset, Task> action)
    {
        Interlocked.Increment(ref _commands);
        try { return await RunOnLinkAsync(action); }
        finally { Interlocked.Decrement(ref _commands); }
    }

    async Task<bool> RunOnLinkAsync(Func<Headset, Task> action)
    {
        // A command sent while the link is still opening waits for it, unless it's in use.
        var linked = _linked.Task; // before the status, or going in use in between would be missed
        if (_held && _headset is null && Status != LinkStatus.InUse)
            try { await linked.WaitAsync(LinkWait, _cts.Token); } catch { }
        var headset = _headset;
        if (headset is null || !headset.IsConnected) return false;
        try
        {
            await action(headset);
            _consecutiveTimeouts = 0;
            Changed?.Invoke();
            return true;
        }
        catch (SonyTimeoutException ex)
        {
            Trace?.Invoke(ex.Message);
            // A link the headset stopped answering stays open; drop it so the loop reconnects.
            if (++_consecutiveTimeouts >= 3) await headset.DisposeAsync();
            return false;
        }
        catch (SonyException ex)
        {
            Trace?.Invoke(ex.Message);
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_headset is { } h) await h.DisposeAsync();
        if (_loop is not null) { try { await _loop.WaitAsync(TimeSpan.FromSeconds(3)); } catch { } }
        _device?.Dispose();
    }
}
