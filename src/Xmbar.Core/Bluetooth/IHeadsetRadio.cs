using Xmbar.Core.Protocol;

namespace Xmbar.Core.Bluetooth;

/// <summary>Where headsets come from. Bluetooth, or a pretend one in tests.</summary>
public interface IHeadsetRadio
{
    /// <param name="address">Its Bluetooth address if known; 0 looks through the paired devices.</param>
    /// <returns>Null when none is paired.</returns>
    Task<IHeadsetDevice?> FindAsync(ulong address);
}

/// <summary>A paired headset, connected to this PC or not.</summary>
public interface IHeadsetDevice : IDisposable
{
    string Name { get; }
    bool IsConnected { get; }

    /// <summary>Raised on any thread.</summary>
    event Action? ConnectionChanged;

    /// <summary>Opens the control link. The headset accepts one at a time.</summary>
    Task<IHeadsetTransport> OpenAsync(CancellationToken cancellationToken);
}
