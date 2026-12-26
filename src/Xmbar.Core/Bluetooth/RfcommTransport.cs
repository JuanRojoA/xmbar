using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;
using Xmbar.Core.Protocol;

namespace Xmbar.Core.Bluetooth;

/// <summary>A connection to the headset's Sony control service.</summary>
internal sealed class RfcommTransport : IHeadsetTransport
{
    private const int ReceiveSize = 1024;

    private static readonly RfcommServiceId ControlService = RfcommServiceId.FromUuid(
        new Guid("956C7B26-D49A-4BA8-B03F-B17D393CB6E2")
    );

    private readonly StreamSocket _socket;
    private readonly DataReader _reader;
    private readonly DataWriter _writer;
    private readonly SemaphoreSlim _writeLock = new(1, 1); // acknowledgements go out alongside commands

    private RfcommTransport(StreamSocket socket)
    {
        _socket = socket;
        _reader = new DataReader(socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };
        _writer = new DataWriter(socket.OutputStream);
    }

    public static async Task<RfcommTransport> OpenAsync(BluetoothDevice device, CancellationToken cancellationToken)
    {
        // The service record Windows cached at pairing saves a query over the air (~120 ms).
        // Connecting looks the channel up again anyway, so a cached record can't go stale.
        using var service = await FindServiceAsync(device, BluetoothCacheMode.Cached)
            ?? await FindServiceAsync(device, BluetoothCacheMode.Uncached)
            ?? throw new SonyDisconnectedException("No Sony control service: the headset is off or out of range");

        var socket = new StreamSocket();
        try
        {
            await socket
                .ConnectAsync(
                    service.ConnectionHostName,
                    service.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication
                )
                .AsTask(cancellationToken);
            return new RfcommTransport(socket);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
    {
        var received = new byte[await _reader.LoadAsync(ReceiveSize).AsTask(cancellationToken)];
        _reader.ReadBytes(received);
        return received;
    }

    public async Task SendAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            _writer.WriteBytes(bytes);
            await _writer.StoreAsync().AsTask(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public ValueTask DisposeAsync()
    {
        _reader.Dispose();
        _writer.Dispose();
        _socket.Dispose();
        return ValueTask.CompletedTask;
    }

    private static async Task<RfcommDeviceService?> FindServiceAsync(BluetoothDevice device, BluetoothCacheMode mode)
    {
        var found = await device.GetRfcommServicesForIdAsync(ControlService, mode);
        return found is { Error: BluetoothError.Success, Services: { Count: > 0 } services } ? services[0] : null;
    }
}
