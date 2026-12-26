using System.Globalization;
using Windows.Win32;
using Windows.Win32.Devices.Bluetooth;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Foundation;
using Xmbar.Common;

namespace Xmbar.Tray;

/// <summary>Whether the headset is connected and its battery, from what Windows already knows.</summary>
internal sealed unsafe class HeadsetWatch
{
    private const string BluetoothEnumerator = "BTHENUM";
    private const string HandsFreeService = "{0000111E";

    // DEVPKEY_Bluetooth_Battery, which the hands-free driver fills in.
    private static readonly DEVPROPKEY BatteryKey = new()
    {
        fmtid = new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),
        pid = 2,
    };

    private readonly int? _demoBattery = ReadDemoBattery();
    private string? _batteryNode;

    /// <summary>--demo-battery makes a level up, to see the icon and the warning.</summary>
    public bool IsDemo => _demoBattery is not null;

    /// <summary>0 when none is paired.</summary>
    public ulong Address { get; private set; }

    public string Name { get; private set; } = HeadsetModel.Name;

    public bool IsConnected { get; private set; }

    /// <summary>Null when not known.</summary>
    public int? Battery { get; private set; }

    public string Description =>
        !IsConnected ? $"{Name}\nDisconnected"
        : Battery is { } level ? $"{Name}\n{level}% battery"
        : Name;

    public void Refresh()
    {
        var before = Address;
        (Address, IsConnected) = (0, false);
        Find();
        if (Address != before)
        {
            _batteryNode = null;
        }

        Battery = IsConnected ? _demoBattery ?? ReadBattery() : null;
    }

    private static int? ReadDemoBattery() =>
        int.TryParse(
            CommandLine.Option(Environment.GetCommandLineArgs(), "--demo-battery"),
            CultureInfo.InvariantCulture,
            out var level
        )
            ? level
            : null;

    /// <summary>Goes through the paired devices for a headset, a connected one if there is.</summary>
    private void Find()
    {
        var search = new BLUETOOTH_DEVICE_SEARCH_PARAMS
        {
            dwSize = (uint)sizeof(BLUETOOTH_DEVICE_SEARCH_PARAMS),
            fReturnAuthenticated = true,
            fReturnRemembered = true,
            fReturnConnected = true,
        };
        var device = new BLUETOOTH_DEVICE_INFO { dwSize = (uint)sizeof(BLUETOOTH_DEVICE_INFO) };
        var find = PInvoke.BluetoothFindFirstDevice(&search, &device);
        if (find.IsNull)
        {
            return;
        }

        do
        {
            var name = device.szName.ToString();
            if (HeadsetModel.Matches(name))
            {
                (Address, Name, IsConnected) = (device.Address.Anonymous.ullLong, name, device.fConnected);
            }
        } while (!IsConnected && PInvoke.BluetoothFindNextDevice(find, &device));

        PInvoke.BluetoothFindDeviceClose(find);
    }

    private int? ReadBattery()
    {
        _batteryNode ??= FindBatteryNode();
        if (_batteryNode is null)
        {
            return null;
        }

        uint node;
        fixed (char* id = _batteryNode)
        {
            if (PInvoke.CM_Locate_DevNode(&node, id, CM_LOCATE_DEVNODE_FLAGS.CM_LOCATE_DEVNODE_NORMAL) != 0)
            {
                _batteryNode = null;
                return null;
            }
        }

        byte level = 0;
        uint size = sizeof(byte);
        var result = PInvoke.CM_Get_DevNode_Property(node, BatteryKey, out _, new Span<byte>(ref level), ref size, 0);
        return result == CONFIGRET.CR_SUCCESS && size == sizeof(byte) && level > 0 ? level : null;
    }

    /// <summary>The headset's hands-free service as a device, which is the one that has the battery.</summary>
    private string? FindBatteryNode()
    {
        const uint filter = PInvoke.CM_GETIDLIST_FILTER_ENUMERATOR | PInvoke.CM_GETIDLIST_FILTER_PRESENT;
        if (PInvoke.CM_Get_Device_ID_List_Size(out var length, BluetoothEnumerator, filter) != CONFIGRET.CR_SUCCESS)
        {
            return null;
        }

        var buffer = new char[length];
        fixed (char* list = buffer)
        {
            if (PInvoke.CM_Get_Device_ID_List(BluetoothEnumerator, list, length, filter) != CONFIGRET.CR_SUCCESS)
            {
                return null;
            }
        }

        var address = Address.ToString("X12", CultureInfo.InvariantCulture);
        return Array.Find(new string(buffer).Split('\0'), id =>
            id.Contains(HandsFreeService, StringComparison.OrdinalIgnoreCase)
            && id.Contains(address, StringComparison.OrdinalIgnoreCase)
        );
    }
}
