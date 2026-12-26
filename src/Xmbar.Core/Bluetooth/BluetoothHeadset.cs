using System.Globalization;
using Windows.Devices.Bluetooth;
using Xmbar.Core.Protocol;

namespace Xmbar.Core.Bluetooth;

public sealed class BluetoothHeadset : IHeadsetDevice
{
    private readonly BluetoothDevice _device; // kept open, so its events keep arriving

    internal BluetoothHeadset(BluetoothDevice device)
    {
        _device = device;
        Name = device.Name;
        _device.ConnectionStatusChanged += (_, _) => ConnectionChanged?.Invoke();
    }

    public event Action? ConnectionChanged;

    public string Name { get; }

    public bool IsConnected => _device.ConnectionStatus == BluetoothConnectionStatus.Connected;

    /// <summary>As in "58:18:62:00:00:00".</summary>
    public string Address =>
        string.Join(
            ':',
            _device.BluetoothAddress.ToString("X12", CultureInfo.InvariantCulture).Chunk(2).Select(b => new string(b))
        );

    public async Task<IHeadsetTransport> OpenAsync(CancellationToken cancellationToken) =>
        await RfcommTransport.OpenAsync(_device, cancellationToken);

    public void Dispose() => _device.Dispose();
}
