using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Xmbar.Core;

/// <summary>
/// Searching: the headset isn't connected to this PC. Idle: it is, but xmbar holds no control
/// link, leaving the headset's single control channel to other devices (the phone app).
/// </summary>
public enum LinkStatus { Searching, Idle, Connecting, Connected }

/// <summary>
/// Opens the control link to the paired XM6 only while someone holds it (the flyout is open),
/// and closes it <see cref="Linger"/> after the last release: the headset accepts one control
/// link at a time, so keeping it open would lock out the phone app. Without a link the battery
/// level comes from Windows (hands-free profile). Retries with backoff and drops a link that
/// stops answering. All events are raised on background threads.
/// </summary>
public sealed class HeadsetService : IAsyncDisposable
{
    static readonly TimeSpan[] Backoff = [.. new[] { 1, 2, 4, 8, 16, 30 }.Select(s => TimeSpan.FromSeconds(s))];
    static readonly TimeSpan BatteryPoll = TimeSpan.FromMinutes(5);
    static readonly TimeSpan IdlePoll = TimeSpan.FromMinutes(1);
    static readonly TimeSpan Linger = TimeSpan.FromSeconds(15);
    static readonly TimeSpan LinkWait = TimeSpan.FromSeconds(6);
    const string BatteryKey = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2"; // DEVPKEY_Bluetooth_Battery

    readonly CancellationTokenSource _cts = new();
    TaskCompletionSource _signal = NewSignal();
    Task? _loop;
    Headset? _headset;
    BluetoothDevice? _device;
    int _consecutiveTimeouts;
    volatile bool _held;
    HeadsetState? _last;          // state of the last link, shown while reconnecting
    Battery? _windowsBattery;
    TaskCompletionSource _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public LinkStatus Status { get; private set; } = LinkStatus.Searching;
    public string? DeviceName { get; private set; }

    public HeadsetState State
    {
        get
        {
            if (_demo is not null) return _demo;
            if (_headset?.State is { } live) return live;
            var state = _last ?? new HeadsetState();
            return _windowsBattery is null ? state : state with { Battery = _windowsBattery };
        }
    }

    /// <summary>True once a link has delivered state, so the controls can show it while reconnecting.</summary>
    public bool HasState => _demo is not null || _last is not null || _headset is not null;

    /// <summary>Asks for the control link (true) or lets it close after <see cref="Linger"/> (false).</summary>
    public void Hold(bool held)
    {
        if (_held == held) return;
        _held = held;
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

    public void Start() => _loop = Task.Run(RunAsync);

    async Task RunAsync()
    {
        var attempt = 0;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var target = (await RfcommTransport.FindPairedAsync(IsXm6)).FirstOrDefault(h => h.Connected);
                if (target is null)
                {
                    _windowsBattery = null;
                    SetStatus(LinkStatus.Searching);
                    await WatchForConnectionAsync(TimeSpan.FromSeconds(30));
                    attempt = 0;
                    continue;
                }

                DeviceName = target.Name;
                if (!_held)
                {
                    attempt = 0;
                    await ReadWindowsBatteryAsync();
                    SetStatus(LinkStatus.Idle);
                    Changed?.Invoke();
                    await WatchForConnectionAsync(IdlePoll, untilHeld: true);
                    continue;
                }

                // Only the first attempt shows as connecting; retries stay quiet behind "Disconnected".
                if (attempt == 0) SetStatus(LinkStatus.Connecting);
                await using var headset = await Headset.ConnectAsync(target.Address, s => Trace?.Invoke(s), _cts.Token);
                _headset = headset;
                _consecutiveTimeouts = 0;
                attempt = 0;

                var closed = new TaskCompletionSource();
                headset.Disconnected += () => closed.TrySetResult();
                headset.StateChanged += _ => Changed?.Invoke();

                await headset.RefreshAsync();
                SetStatus(LinkStatus.Connected);
                _linked.TrySetResult();

                var lastPoll = DateTime.UtcNow;
                while (!closed.Task.IsCompleted && !_cts.IsCancellationRequested)
                {
                    var signal = _signal.Task;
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
            }
            catch (OperationCanceledException) when (_cts.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                Trace?.Invoke($"link: {ex.Message}");
                var delay = Backoff[Math.Min(attempt++, Backoff.Length - 1)];
                SetStatus(LinkStatus.Searching);
                try { await Task.Delay(delay, _cts.Token); } catch (OperationCanceledException) { break; }
                continue;
            }
            finally
            {
                if (_headset is not null) _last = _headset.State;
                _headset = null;
                if (_linked.Task.IsCompleted) _linked = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
            // Released on purpose, or closed by the headset (powered off, out of range, other host).
            if (_held) { try { await Task.Delay(Backoff[0], _cts.Token); } catch (OperationCanceledException) { break; } }
        }
    }

    /// <summary>Battery level Windows reads over the hands-free profile; no charging flag.</summary>
    async Task ReadWindowsBatteryAsync()
    {
        try
        {
            var devices = await DeviceInformation.FindAllAsync(
                "System.ItemNameDisplay:~~\"WH-1000XM6\"", [BatteryKey], DeviceInformationKind.Device);
            var level = devices.Select(d => d.Properties.TryGetValue(BatteryKey, out var v) ? v : null)
                .OfType<byte>().Cast<byte?>().FirstOrDefault();
            _windowsBattery = level is { } l ? new Battery(l, false) : null;
        }
        catch (Exception ex) { Trace?.Invoke($"battery: {ex.Message}"); }
    }

    static bool IsXm6(string name) => name.Contains("WH-1000XM6", StringComparison.OrdinalIgnoreCase);

    async Task WatchForConnectionAsync(TimeSpan timeout, bool untilHeld = false)
    {
        // Wake on a Bluetooth connection change, a hold change, or after the timeout.
        var paired = (await RfcommTransport.FindPairedAsync(IsXm6)).FirstOrDefault();
        if (paired is not null && _device?.BluetoothAddress != paired.Address)
        {
            _device?.Dispose();
            _device = await BluetoothDevice.FromBluetoothAddressAsync(paired.Address);
            if (_device is not null) _device.ConnectionStatusChanged += (_, _) => Wake();
            DeviceName ??= paired.Name;
        }
        var signal = _signal.Task;
        if (untilHeld && _held) return;
        await WaitAsync(signal, timeout);
    }

    void SetStatus(LinkStatus status)
    {
        if (Status == status) return;
        Status = status;
        Changed?.Invoke();
    }

    /// <summary>Runs a command on the live link. Returns false when there is no link or it failed.</summary>
    public async Task<bool> RunAsync(Func<Headset, Task> action)
    {
        // A command sent while the link is still opening waits for it.
        if (_held && _headset is null)
            try { await _linked.Task.WaitAsync(LinkWait, _cts.Token); } catch { }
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
