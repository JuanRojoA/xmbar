using System.Globalization;
using System.Text;
using Xmbar.Core;

namespace Xmbar.ViewModels;

/// <summary>
/// The headset's settings as a short text without spaces. The tray keeps it for the next flyout
/// process, which then opens with them on screen.
/// </summary>
public static class SavedSettings
{
    private const char FieldSeparator = ',';
    private const char DeviceSeparator = '\n';
    private const char DevicePartSeparator = '\t';

    /// <returns>Null when there's nothing worth keeping.</returns>
    public static string? Write(HeadsetState state) =>
        state.NoiseControl is not { } noise
            ? null
            : string.Join(
                FieldSeparator,
                Write((int)noise.Mode),
                Write(noise.AmbientLevel),
                Write(noise.FocusOnVoice),
                Write(state.Equalizer?.Preset),
                Write(state.Dsee),
                Write(state.SpeakToChat),
                Write(state.Devices ?? [])
            );

    /// <returns>Null when the text isn't from <see cref="Write(HeadsetState)"/>.</returns>
    public static HeadsetState? Read(string? text)
    {
        if (
            text?.Split(FieldSeparator)
                is not [var mode, var level, var voice, var preset, var dsee, var speakToChat, var devices]
            || ReadNumber(mode) is not { } modeValue
            || !Enum.IsDefined((NoiseMode)modeValue)
            || ReadNumber(level) is not { } levelValue
        )
        {
            return null;
        }

        return new HeadsetState
        {
            NoiseControl = new NoiseControl((NoiseMode)modeValue, levelValue, ReadFlag(voice) ?? false),
            Equalizer = ReadNumber(preset) is { } id ? new Equalizer(id, []) : null,
            Dsee = ReadFlag(dsee),
            SpeakToChat = ReadFlag(speakToChat),
            Devices = ReadDevices(devices),
        };
    }

    private static string Write(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static string Write(bool? value) =>
        value switch
        {
            true => "1",
            false => "0",
            null => "",
        };

    /// <summary>In hex, as names can hold anything and this goes on a command line.</summary>
    private static string Write(IReadOnlyList<ConnectedDevice> devices) =>
        Convert.ToHexString(
            Encoding.UTF8.GetBytes(
                string.Join(
                    DeviceSeparator,
                    devices.Select(device =>
                        string.Join(DevicePartSeparator, Write(device.IsPlaying), device.Address, device.Name)
                    )
                )
            )
        );

    private static int? ReadNumber(string text) =>
        int.TryParse(text, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static bool? ReadFlag(string text) =>
        text switch
        {
            "1" => true,
            "0" => false,
            _ => null,
        };

    private static List<ConnectedDevice>? ReadDevices(string hex)
    {
        string text;
        try
        {
            text = Encoding.UTF8.GetString(Convert.FromHexString(hex));
        }
        catch (FormatException)
        {
            return null;
        }

        var devices = new List<ConnectedDevice>();
        foreach (var line in text.Split(DeviceSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Split(DevicePartSeparator, 3) is not [var playing, var address, var name])
            {
                return null;
            }

            devices.Add(new ConnectedDevice(address, name, ReadFlag(playing) ?? false));
        }

        return devices;
    }
}
