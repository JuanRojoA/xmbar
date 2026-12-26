using Xmbar.Common;
using Xmbar.Core;

namespace Xmbar.App.Demo;

/// <summary>A headset that's always in the same state, or in a loop of them, and takes no commands.</summary>
internal sealed class DemoHeadsetService : IHeadsetService
{
    private static readonly TimeSpan LoopStep = TimeSpan.FromMilliseconds(1200);

    private static readonly HeadsetState Anc = new()
    {
        Battery = new Battery(87, IsCharging: false),
        NoiseControl = new NoiseControl(NoiseMode.NoiseCancelling, 12, FocusOnVoice: false),
        Equalizer = Flat(EqualizerPreset.Off.Id),
        Dsee = false,
        SpeakToChat = false,
        PauseWhenTakenOff = true,
        PowerOffWhenTakenOff = true,
        AutoSwitch = true,
    };

    private static readonly HeadsetState Ambient = Anc with
    {
        NoiseControl = new NoiseControl(NoiseMode.Ambient, 12, FocusOnVoice: true),
    };

    private static readonly HeadsetState Off = Anc with
    {
        NoiseControl = Anc.NoiseControl! with { Mode = NoiseMode.Off },
    };

    private static readonly HeadsetState AmbientLater = Ambient with { Battery = new Battery(34, IsCharging: false) };

    /// <param name="name">
    /// disconnected, inuse, connecting, anc, ambient, off, charging, low, notworn, devices,
    /// longnames, eq, or motion, which keeps changing.
    /// </param>
    public DemoHeadsetService(string name)
    {
        (Status, State) = name switch
        {
            "inuse" => (LinkStatus.InUse, new HeadsetState()),
            "connecting" => (LinkStatus.Connecting, new HeadsetState()),
            "anc" or "motion" => (LinkStatus.Connected, Anc),
            "ambient" => (LinkStatus.Connected, Ambient),
            "off" => (LinkStatus.Connected, Off),
            "charging" => (LinkStatus.Connected, Anc with { Battery = new Battery(45, IsCharging: true) }),
            "low" => (
                LinkStatus.Connected,
                Anc with
                {
                    Battery = new Battery(12, IsCharging: false),
                    Equalizer = Flat(EqualizerPreset.Find("Heavy")!.Id),
                }
            ),
            "notworn" => (LinkStatus.Connected, Anc with { IsWorn = false }),
            "devices" => (LinkStatus.Connected, Anc with { Devices = Pair("OFFICE-PC", "Sam’s iPhone", playing: 1) }),
            "longnames" => (
                LinkStatus.Connected,
                Ambient with
                {
                    Devices = Pair("DESKTOP-7QK2M4X-OFFICE", "Living room television", playing: 0),
                }
            ),
            "eq" => (
                LinkStatus.Connected,
                Anc with
                {
                    Equalizer = new Equalizer(EqualizerPreset.Find("Custom 1")!.Id, [9, 10, 8, 6, 5, 5, 6, 7, 9, 8]),
                }
            ),
            _ => (LinkStatus.Searching, new HeadsetState()),
        };

        if (name == "motion")
        {
            _ = LoopAsync([Anc, AmbientLater, Off, AmbientLater]);
        }
    }

    public event Action? Changed;

    public LinkStatus Status { get; }

    public string DeviceName => HeadsetModel.Name;

    public HeadsetState State { get; private set; }

    public void Hold() { }

    public void Release() { }

    public void Retry() { }

    public Task<bool> RunAsync(Func<Headset, Task> command) => Task.FromResult(false);

    private static Equalizer Flat(int preset) =>
        new(preset, [.. Equalizer.Frequencies.Select(_ => Equalizer.FlatLevel)]);

    private static ConnectedDevice[] Pair(string first, string second, int playing) =>
        [new("1", first, IsPlaying: playing == 0), new("2", second, IsPlaying: playing == 1)];

    private async Task LoopAsync(HeadsetState[] states)
    {
        for (var step = 1; ; step++)
        {
            await Task.Delay(LoopStep);
            State = states[step % states.Length];
            Changed?.Invoke();
        }
    }
}
