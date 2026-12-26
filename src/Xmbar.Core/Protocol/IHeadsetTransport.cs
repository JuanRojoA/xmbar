namespace Xmbar.Core.Protocol;

/// <summary>An open two-way byte stream to the headset.</summary>
public interface IHeadsetTransport : IAsyncDisposable
{
    /// <summary>Waits for some bytes; none means the headset closed the link.</summary>
    Task<byte[]> ReceiveAsync(CancellationToken cancellationToken);

    Task SendAsync(byte[] bytes, CancellationToken cancellationToken);
}
