using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace Xmbar.Core;

public sealed record PairedHeadset(string Name, ulong Address, bool Connected)
{
    public string AddressText => string.Join(':', BitConverter.GetBytes(Address).Take(6).Reverse().Select(b => b.ToString("X2")));
}

/// <summary>RFCOMM link to the headset's Sony control service.</summary>
public sealed class RfcommTransport : IAsyncDisposable
{
    // V2 (current models) first, then the legacy V1 service.
    static readonly Guid[] ServiceIds =
    [
        new("956C7B26-D49A-4BA8-B03F-B17D393CB6E2"),
        new("96CC203E-5068-46ad-B32D-E316F5E069BA"),
    ];

    StreamSocket? _socket;
    DataReader? _reader;
    DataWriter? _writer;
    readonly SemaphoreSlim _writeLock = new(1, 1);

    public bool IsConnected => _socket is not null;

    public static async Task<IReadOnlyList<PairedHeadset>> FindPairedAsync(Func<string, bool>? nameFilter = null)
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var infos = await DeviceInformation.FindAllAsync(selector);
        var result = new List<PairedHeadset>();
        foreach (var info in infos)
        {
            if (nameFilter is not null && !nameFilter(info.Name)) continue;
            using var dev = await BluetoothDevice.FromIdAsync(info.Id);
            if (dev is null) continue;
            result.Add(new PairedHeadset(dev.Name, dev.BluetoothAddress,
                dev.ConnectionStatus == BluetoothConnectionStatus.Connected));
        }
        return result;
    }

    public async Task ConnectAsync(ulong address, CancellationToken ct = default)
    {
        using var device = await BluetoothDevice.FromBluetoothAddressAsync(address)
            ?? throw new SonyDisconnectedException("Headset not found");
        await ConnectAsync(device, ct);
    }

    public async Task ConnectAsync(BluetoothDevice device, CancellationToken ct = default)
    {
        // The service record Windows cached at pairing saves a query over the air (~120 ms);
        // connecting looks the channel up again anyway, so a cached record can't go stale.
        var service = await FindServiceAsync(device, BluetoothCacheMode.Cached)
            ?? await FindServiceAsync(device, BluetoothCacheMode.Uncached)
            ?? throw new SonyDisconnectedException("Sony control service not available (headset off or out of range)");

        var socket = new StreamSocket();
        try
        {
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
        }
        catch
        {
            socket.Dispose();
            service.Dispose();
            throw;
        }
        service.Dispose();

        _socket = socket;
        _reader = new DataReader(socket.InputStream) { InputStreamOptions = InputStreamOptions.Partial };
        _writer = new DataWriter(socket.OutputStream);
    }

    static async Task<RfcommDeviceService?> FindServiceAsync(BluetoothDevice device, BluetoothCacheMode mode)
    {
        foreach (var id in ServiceIds)
        {
            var found = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(id), mode);
            if (found.Error == BluetoothError.Success && found.Services.Count > 0) return found.Services[0];
        }
        return null;
    }

    /// <summary>Returns the bytes received, or an empty array on EOF.</summary>
    public async Task<byte[]> ReceiveAsync(CancellationToken ct)
    {
        var reader = _reader ?? throw new SonyDisconnectedException("Not connected");
        var n = await reader.LoadAsync(1024).AsTask(ct);
        if (n == 0) return [];
        var buffer = new byte[n];
        reader.ReadBytes(buffer);
        return buffer;
    }

    public async Task SendAsync(byte[] data, CancellationToken ct = default)
    {
        await _writeLock.WaitAsync(ct);
        try
        {
            var writer = _writer ?? throw new SonyDisconnectedException("Not connected");
            writer.WriteBytes(data);
            await writer.StoreAsync().AsTask(ct);
        }
        finally { _writeLock.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        _reader?.Dispose();
        _writer?.Dispose();
        _socket?.Dispose();
        _reader = null;
        _writer = null;
        _socket = null;
        return ValueTask.CompletedTask;
    }
}
