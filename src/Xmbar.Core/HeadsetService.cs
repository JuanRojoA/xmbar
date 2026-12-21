using Windows.Devices.Bluetooth;

namespace Xmbar.Core;

public enum LinkStatus { Searching, Connecting, Connected }

/// <summary>
/// Keeps one control link to the paired XM6 open: connects when Windows reports the
/// headset connected, retries with backoff, and drops a link that stops answering.
/// All events are raised on background threads.
/// </summary>
public sealed class HeadsetService : IAsyncDisposable
{
    static readonly TimeSpan[] Backoff = [.. new[] { 1, 2, 4, 8, 16, 30 }.Select(s => TimeSpan.FromSeconds(s))];
    static readonly TimeSpan BatteryPoll = TimeSpan.FromMinutes(5);

    readonly CancellationTokenSource _cts = new();
    readonly SemaphoreSlim _wake = new(0);
    Task? _loop;
    Headset? _headset;
    BluetoothDevice? _device;
    int _consecutiveTimeouts;

    public LinkStatus Status { get; private set; } = LinkStatus.Searching;
    public string? DeviceName { get; private set; }
    public HeadsetState State => _demo ?? _headset?.State ?? new HeadsetState();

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
                    SetStatus(LinkStatus.Searching);
                    await WatchForConnectionAsync();
                    attempt = 0;
                    continue;
                }

                DeviceName = target.Name;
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

                while (!closed.Task.IsCompleted && !_cts.IsCancellationRequested)
                {
                    await Task.WhenAny(closed.Task, Task.Delay(BatteryPoll, _cts.Token));
                    if (closed.Task.IsCompleted) break;
                    await RunAsync(h => h.GetBatteryAsync());
                }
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
                _headset = null;
            }

            // Link closed by the headset (powered off, out of range, other host took it).
            SetStatus(LinkStatus.Searching);
            try { await Task.Delay(Backoff[0], _cts.Token); } catch (OperationCanceledException) { break; }
        }
    }

    static bool IsXm6(string name) => name.Contains("WH-1000XM6", StringComparison.OrdinalIgnoreCase);

    async Task WatchForConnectionAsync()
    {
        // Wake on a Bluetooth connection change, or re-check every 30 s.
        var paired = (await RfcommTransport.FindPairedAsync(IsXm6)).FirstOrDefault();
        if (paired is not null && _device?.BluetoothAddress != paired.Address)
        {
            _device?.Dispose();
            _device = await BluetoothDevice.FromBluetoothAddressAsync(paired.Address);
            if (_device is not null) _device.ConnectionStatusChanged += (_, _) => _wake.Release();
            DeviceName ??= paired.Name;
        }
        while (_wake.CurrentCount > 0) await _wake.WaitAsync();
        await _wake.WaitAsync(TimeSpan.FromSeconds(30), _cts.Token);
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
