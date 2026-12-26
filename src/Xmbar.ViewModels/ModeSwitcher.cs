using Xmbar.Common;
using Xmbar.Core;

namespace Xmbar.ViewModels;

/// <summary>What the mode popup says.</summary>
/// <param name="IsBusy">There's more to come: keep it up.</param>
public readonly record struct ModeNotice(string Text, bool IsBusy = false);

/// <summary>The noise-control shortcut: goes to the next mode and says which. Use it on the UI thread.</summary>
public sealed class ModeSwitcher(IHeadsetService service)
{
    private static readonly NoiseMode[] Order = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];

    private int _presses; // not acted on yet
    private bool _isRunning;

    public event Action<ModeNotice>? Noticed;

    private string? WhyUnavailable =>
        service.Status switch
        {
            LinkStatus.Searching => "Disconnected",
            LinkStatus.InUse => "In use by another app",
            _ => null,
        };

    /// <summary>Moves on by one mode. Presses while it's still switching add up.</summary>
    public async Task SwitchAsync(NoiseModes among)
    {
        _presses++;
        if (_isRunning)
        {
            return;
        }

        _isRunning = true;
        service.Hold();
        if (service.Status is LinkStatus.Idle or LinkStatus.Connecting)
        {
            Noticed?.Invoke(new ModeNotice(service.DeviceName, IsBusy: true));
        }

        while (_presses > 0)
        {
            var result = NoiseMode.Unknown;
            if (await service.RunAsync(async headset => result = await SwitchAsync(headset, among)))
            {
                var worn = service.State.IsWorn == false ? ", not worn" : "";
                Noticed?.Invoke(new ModeNotice(Describe(result) + worn));
            }
            else
            {
                _presses = 0;
                Noticed?.Invoke(new ModeNotice(WhyUnavailable ?? "Couldn’t change the mode"));
            }
        }

        service.Release();
        _isRunning = false;
    }

    /// <summary>The mode after this one, leaving out those not in <paramref name="among"/>.</summary>
    internal static NoiseMode Next(NoiseMode current, NoiseModes among)
    {
        var at = Array.IndexOf(Order, current); // -1 when not known, so the first one is next
        return Enumerable
            .Range(1, Order.Length)
            .Select(step => Order[(at + step) % Order.Length])
            .FirstOrDefault(mode => among.HasFlag(ToFlag(mode)), current);
    }

    private static NoiseModes ToFlag(NoiseMode mode) =>
        mode switch
        {
            NoiseMode.NoiseCancelling => NoiseModes.NoiseCancelling,
            NoiseMode.Ambient => NoiseModes.Ambient,
            _ => NoiseModes.Off,
        };

    private static string Describe(NoiseMode mode) =>
        mode switch
        {
            NoiseMode.NoiseCancelling => "ANC",
            NoiseMode.Ambient => "Ambient",
            _ => "Noise control off",
        };

    private async Task<NoiseMode> SwitchAsync(Headset headset, NoiseModes among)
    {
        // The buttons or the phone may have changed it since we last looked.
        await headset.ReadNoiseControlAsync();
        var current = headset.State.NoiseControl?.Mode ?? NoiseMode.Unknown;
        var next = current;
        for (; _presses > 0; _presses--)
        {
            next = Next(next, among);
        }

        if (next != current)
        {
            await headset.SetNoiseModeAsync(next);
        }

        return next;
    }
}
