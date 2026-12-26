using static Xmbar.Tray.Native;

namespace Xmbar.Tray;

/// <summary>
/// Presence and battery of the paired XM6 from what Windows already knows. Nothing polls:
/// <see cref="AudioEvents"/> says when a headset may have come or gone, hovering reads the battery.
/// </summary>
sealed unsafe class BluetoothWatch
{
    // DEVPKEY_Bluetooth_Battery, filled in by the hands-free driver.
    static readonly DEVPROPKEY BatteryKey = new() { fmtid = new("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), pid = 2 };

    string? _batteryNode;

    /// <summary>--demo-battery: a made-up level, to see the icon and the notification.</summary>
    static readonly int? DemoBattery = Environment.GetCommandLineArgs() is [.., "--demo-battery", var text] && int.TryParse(text, out var level) ? level : null;

    public static bool IsDemo => DemoBattery is not null;

    public ulong Address { get; private set; }
    public string Name { get; private set; } = "WH-1000XM6";
    public bool Connected { get; private set; }
    public int? Battery { get; private set; }

    public void Refresh()
    {
        var search = new BLUETOOTH_DEVICE_SEARCH_PARAMS { dwSize = sizeof(BLUETOOTH_DEVICE_SEARCH_PARAMS), Authenticated = 1, Remembered = 1, Connected = 1 };
        var info = new BLUETOOTH_DEVICE_INFO { dwSize = sizeof(BLUETOOTH_DEVICE_INFO) };
        ulong address = 0;
        var connected = false;
        var find = BluetoothFindFirstDevice(search, ref info);
        if (find != 0)
        {
            do
            {
                var name = new string(info.Name);
                if (!name.Contains("WH-1000XM6", StringComparison.OrdinalIgnoreCase) || connected) continue;
                (address, connected, Name) = (info.Address, info.Connected != 0, name);
            }
            while (BluetoothFindNextDevice(find, ref info) != 0);
            BluetoothFindDeviceClose(find);
        }
        if (address != Address) _batteryNode = null;
        Address = address;
        Connected = connected;
        Battery = connected ? DemoBattery ?? ReadBattery() : null;
    }

    int? ReadBattery()
    {
        _batteryNode ??= FindHandsFreeNode();
        if (_batteryNode is null) return null;
        if (CM_Locate_DevNode(out var node, _batteryNode, 0) != 0) { _batteryNode = null; return null; }
        byte level;
        var size = 1;
        return CM_Get_DevNode_Property(node, BatteryKey, out _, &level, ref size, 0) == 0 && size == 1 ? level : null;
    }

    /// <summary>The headset's hands-free (0x111E) device node, which carries the battery property.</summary>
    string? FindHandsFreeNode()
    {
        const uint EnumeratorPresent = 0x1 | 0x100;
        if (CM_Get_Device_ID_List_Size(out var len, "BTHENUM", EnumeratorPresent) != 0 || len <= 1) return null;
        var buffer = new char[len];
        fixed (char* p = buffer)
            if (CM_Get_Device_ID_List("BTHENUM", p, len, EnumeratorPresent) != 0) return null;
        var address = Address.ToString("X12");
        foreach (var id in new string(buffer).Split('\0'))
            if (id.Contains("{0000111E", StringComparison.OrdinalIgnoreCase) && id.Contains(address, StringComparison.OrdinalIgnoreCase)) return id;
        return null;
    }
}
