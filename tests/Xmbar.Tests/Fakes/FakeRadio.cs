using Xmbar.Core.Bluetooth;
using Xmbar.Core.Protocol;

namespace Xmbar.Tests.Fakes;

/// <summary>One paired headset, connected, unless told otherwise. Each link gets a new <see cref="FakeHeadset"/>.</summary>
internal sealed class FakeRadio : IHeadsetRadio, IHeadsetDevice
{
    public event Action? ConnectionChanged;

    public bool IsPaired { get; set; } = true;

    public bool IsConnected { get; private set; } = true;

    public string Name => "My XM6";

    /// <summary>Another program has the link.</summary>
    public bool Refuses { get; set; }

    /// <summary>Applied to each headset before its link opens.</summary>
    public Action<FakeHeadset>? Prepare { get; set; }

    /// <summary>One per link that opened, oldest first.</summary>
    public List<FakeHeadset> Links { get; } = [];

    public int Attempts { get; private set; }

    public int Searches { get; private set; }

    public void SetConnected(bool connected)
    {
        IsConnected = connected;
        ConnectionChanged?.Invoke();
    }

    public Task<IHeadsetDevice?> FindAsync(ulong address)
    {
        Searches++;
        return Task.FromResult<IHeadsetDevice?>(IsPaired ? this : null);
    }

    public Task<IHeadsetTransport> OpenAsync(CancellationToken cancellationToken)
    {
        Attempts++;
        if (Refuses)
        {
            throw new InvalidOperationException("Refused");
        }

        var headset = new FakeHeadset();
        Prepare?.Invoke(headset);
        Links.Add(headset);
        return Task.FromResult<IHeadsetTransport>(headset);
    }

    public void Dispose() { }
}
