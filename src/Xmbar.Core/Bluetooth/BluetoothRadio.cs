using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Xmbar.Common;

namespace Xmbar.Core.Bluetooth;

/// <summary>The headsets paired with this PC.</summary>
public sealed class BluetoothRadio : IHeadsetRadio
{
    public async Task<IHeadsetDevice?> FindAsync(ulong address)
    {
        if (address != 0)
        {
            return await BluetoothDevice.FromBluetoothAddressAsync(address) is { } known
                ? new BluetoothHeadset(known)
                : null;
        }

        var paired = await FindPairedAsync(HeadsetModel.Matches);
        var best = paired.FirstOrDefault(headset => headset.IsConnected) ?? (paired is [var first, ..] ? first : null);
        foreach (var other in paired.Where(headset => headset != best))
        {
            other.Dispose();
        }

        return best;
    }

    /// <param name="matches">Picks devices by name.</param>
    public static async Task<IReadOnlyList<BluetoothHeadset>> FindPairedAsync(Predicate<string> matches)
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var found = new List<BluetoothHeadset>();
        foreach (var info in await DeviceInformation.FindAllAsync(selector))
        {
            if (matches(info.Name) && await BluetoothDevice.FromIdAsync(info.Id) is { } device)
            {
                found.Add(new BluetoothHeadset(device));
            }
        }

        return found;
    }
}
