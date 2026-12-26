using Microsoft.UI.Xaml;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>
/// Confirms a noise-mode change made with the shortcut, bottom centre like the volume popup.
/// Never takes focus or clicks.
/// </summary>
public sealed partial class ModePopup : PopupWindow
{
    readonly HeadsetService _service;
    bool _running;
    int _presses;

    public ModePopup(HeadsetService service)
    {
        _service = service;
        InitializeComponent();
        Setup(width: 232, height: 48, above: 12, clickThrough: true, seconds: 1.6);
    }

    /// <summary>Moves to the next of the chosen modes. Presses during a change add up.</summary>
    public async void Cycle(uint modes)
    {
        _presses++;
        if (_running) return;
        _running = true;
        _service.Hold(true);
        _service.Changed += OnServiceChanged;
        if (_service.Status != LinkStatus.Connected) Show(_service.DeviceName ?? "WH-1000XM6", busy: true);
        try
        {
            while (_presses > 0)
            {
                NoiseMode? result = null;
                var ok = await _service.RunAsync(async h =>
                {
                    // The buttons or the phone may have changed the mode since we last looked.
                    var current = (await h.GetNoiseControlAsync()).Mode;
                    var next = current;
                    for (; _presses > 0; _presses--) next = Next(next, modes);
                    if (next != current) await h.SetNoiseModeAsync(next);
                    result = next;
                });
                if (ok && result is { } mode) Show(Describe(mode) + (_service.State.Worn == false ? ", not worn" : ""));
                else
                {
                    _presses = 0;
                    Show(Unavailable ?? "Couldn\u2019t change the mode");
                }
            }
        }
        finally
        {
            _running = false;
            _service.Changed -= OnServiceChanged;
            _service.Hold(false);
        }
    }

    // Say so as soon as it's known, not when the command gives up waiting for the link.
    void OnServiceChanged()
    {
        if (Unavailable is not null)
            DispatcherQueue.TryEnqueue(() => { if (_running && Unavailable is { } reason) Show(reason); });
    }

    string? Unavailable => _service.Status switch
    {
        LinkStatus.Searching => "Disconnected",
        LinkStatus.InUse => "In use by another app",
        _ => null,
    };

    /// <summary>ANC, Ambient, Off, ANC… skipping the modes left out.</summary>
    internal static NoiseMode Next(NoiseMode current, uint modes)
    {
        NoiseMode[] order = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];
        var at = Array.IndexOf(order, current);
        for (var i = 1; i <= order.Length; i++)
        {
            var candidate = order[(at + i) % order.Length];
            if ((modes & 1u << (int)candidate) != 0) return candidate;
        }
        return current;
    }

    static string Describe(NoiseMode mode) => mode switch
    {
        NoiseMode.NoiseCancelling => "ANC",
        NoiseMode.Ambient => "Ambient",
        _ => "Noise control off",
    };

    public void Demo(string text) => Show(text, busy: text == "busy", stay: true);

    void Show(string text, bool busy = false, bool stay = false)
    {
        Label.Text = text;
        Ring.IsActive = busy;
        Ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        Icon.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        if (!Appear(busy || stay)) return;
        ShowStoryboard.Begin();
        if (!Tween.Enabled) ShowStoryboard.SkipToFill();
    }
}
