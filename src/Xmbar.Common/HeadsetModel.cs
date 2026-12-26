namespace Xmbar.Common;

/// <summary>The one headset xmbar is for.</summary>
public static class HeadsetModel
{
    public const string Name = "WH-1000XM6";

    /// <summary>Whether a paired device is one, by its Bluetooth name.</summary>
    public static bool Matches(string deviceName) => deviceName.Contains(Name, StringComparison.OrdinalIgnoreCase);
}
