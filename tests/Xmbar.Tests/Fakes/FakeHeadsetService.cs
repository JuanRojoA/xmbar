using Xmbar.Core;

namespace Xmbar.Tests.Fakes;

/// <summary>
/// Says what a test wants. Commands run on a link to <see cref="Device"/>, one at a time and only
/// when let through.
/// </summary>
internal sealed class FakeHeadsetService : IHeadsetService
{
    private readonly SemaphoreSlim _letThrough = new(0);
    private HeadsetState _state = new();
    private Headset? _headset;

    public event Action? Changed;

    public FakeHeadset Device { get; } = new();

    public LinkStatus Status { get; private set; } = LinkStatus.Connected;

    public string DeviceName => "My XM6";

    public HeadsetState State => _headset?.State ?? _state;

    public int Holds { get; private set; }

    public int Retries { get; private set; }

    /// <summary>Commands asked for, finished or not.</summary>
    public int Commands { get; private set; }

    /// <summary>Opens a link, so that commands work and the state is the device's.</summary>
    public async Task ConnectAsync()
    {
        _headset = await Headset.ConnectAsync(Device);
        _headset.StateChanged += () => Changed?.Invoke();
        await _headset.RefreshAsync();
        Device.Received.Clear();
        Show(LinkStatus.Connected);
    }

    public void Show(LinkStatus status, HeadsetState? state = null)
    {
        (Status, _state) = (status, state ?? _state);
        Changed?.Invoke();
    }

    /// <summary>Lets the next command run, or fail if there's no link.</summary>
    public void LetThrough(int commands = 1) => _letThrough.Release(commands);

    public void Hold() => Holds++;

    public void Release() => Holds--;

    public void Retry() => Retries++;

    public async Task<bool> RunAsync(Func<Headset, Task> command)
    {
        Commands++;
        await _letThrough.WaitAsync();
        if (_headset is null)
        {
            return false;
        }

        try
        {
            await command(_headset);
            return true;
        }
        catch (SonyException)
        {
            return false;
        }
    }
}
