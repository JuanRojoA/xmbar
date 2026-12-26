using System.ComponentModel;
using System.Globalization;
using Xmbar.Core;

namespace Xmbar.ViewModels;

/// <summary>
/// The headset on screen, for the flyout and the app window. Properties show what the headset
/// says; setting one changes it on the headset. Create and use it on the UI thread.
/// </summary>
public sealed class HeadsetViewModel : INotifyPropertyChanged, IDisposable
{
    private static readonly PropertyChangedEventArgs EverythingChanged = new(string.Empty);
    private static readonly TimeSpan SliderSettle = TimeSpan.FromMilliseconds(180);
    private static readonly NoiseMode[] ModeOrder = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];
    private static readonly int[] PresetIds = [.. EqualizerPreset.All.Select(preset => preset.Id)];

    private readonly IHeadsetService _service;
    private readonly SynchronizationContext _uiThread;
    private readonly bool _isAppWindow;

    private readonly Setting<NoiseMode> _mode;
    private readonly Setting<int> _ambientLevel;
    private readonly Setting<bool> _focusOnVoice;
    private readonly Setting<Equalizer?> _equalizer;
    private readonly Setting<bool> _dsee;
    private readonly Setting<bool> _speakToChat;
    private readonly Setting<bool> _pauseWhenTakenOff;
    private readonly Setting<bool> _powerOffWhenTakenOff;
    private readonly Setting<bool> _autoSwitch;
    private readonly Setting<string?> _source;

    private bool _isActive;
    private bool _isRetrying;
    private bool _hasAskedForDetails;
    private bool _isRefreshQueued;

    /// <param name="isAppWindow">
    /// The app window shows a few more settings, and keeps showing them while it isn't active.
    /// </param>
    public HeadsetViewModel(IHeadsetService service, bool isAppWindow = false, TimeProvider? time = null)
    {
        _service = service;
        _isAppWindow = isAppWindow;
        _uiThread = SynchronizationContext.Current ?? new SynchronizationContext();

        _mode = Create(state => state.NoiseControl?.Mode ?? NoiseMode.Unknown, (h, mode) => h.SetNoiseModeAsync(mode));
        _ambientLevel = new Setting<int>(
            service,
            state =>
                Math.Clamp( // or the slider would, and take that for a pick
                    state.NoiseControl?.AmbientLevel ?? NoiseControl.MaxAmbientLevel,
                    NoiseControl.MinAmbientLevel,
                    NoiseControl.MaxAmbientLevel
                ),
            (h, level) => SetNoiseControlAsync(h, nc => nc with { Mode = NoiseMode.Ambient, AmbientLevel = level }),
            Refresh,
            SliderSettle,
            time
        );
        _focusOnVoice = Create(
            state => state.NoiseControl?.FocusOnVoice ?? false,
            (h, on) => SetNoiseControlAsync(h, nc => nc with { FocusOnVoice = on })
        );
        _equalizer = Create(
            state => state.Equalizer,
            (h, eq) =>
                eq is not { Bands.Count: > 0 }
                    ? h.SetEqualizerPresetAsync(eq!.Preset)
                    : h.SetEqualizerBandsAsync(eq.Preset, eq.Bands)
        );
        _dsee = Create(state => state.Dsee ?? false, (h, on) => h.SetDseeAsync(on));
        _speakToChat = Create(state => state.SpeakToChat ?? false, (h, on) => h.SetSpeakToChatAsync(on));
        _pauseWhenTakenOff = Create(
            state => state.PauseWhenTakenOff ?? false,
            (h, on) => h.SetPauseWhenTakenOffAsync(on)
        );
        _powerOffWhenTakenOff = Create(
            state => state.PowerOffWhenTakenOff ?? false,
            (h, on) => h.SetPowerOffWhenTakenOffAsync(on)
        );
        _autoSwitch = Create(state => state.AutoSwitch ?? false, (h, on) => h.SetAutoSwitchAsync(on));
        _source = Create(
            state => state.Devices?.FirstOrDefault(device => device.IsPlaying)?.Address,
            (h, address) => h.PlayFromAsync(address!)
        );

        _service.Changed += OnServiceChanged;
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public static IReadOnlyList<string> ModeNames { get; } = ["ANC", "Ambient", "Off"];

    public static string[] PresetNames { get; } = [.. EqualizerPreset.All.Select(preset => preset.Name)];

    /// <summary>
    /// Whether someone is using the window. It has the headset's control link only then, which
    /// leaves the phone app out.
    /// </summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (value == _isActive)
            {
                return;
            }

            _isActive = value;
            if (value)
            {
                _service.Hold();
            }
            else
            {
                _service.Release();
            }

            Refresh();
        }
    }

    // --- Connection

    public string DeviceName => _service.DeviceName;

    public bool IsConnected => _service.Status == LinkStatus.Connected;

    public bool IsInUse => _service.Status == LinkStatus.InUse;

    /// <summary>Connecting, or about to.</summary>
    public bool IsConnecting =>
        _service.Status == LinkStatus.Connecting || (_service.Status == LinkStatus.Idle && IsActive);

    /// <summary>There's no headset to control.</summary>
    public bool IsAway => IsInUse || _service.Status == LinkStatus.Searching;

    /// <summary>
    /// Whether to show the settings. While connecting they're the last ones seen, and changing one
    /// waits for the link. Not while trying again after a failure, which may well fail too.
    /// </summary>
    public bool HasSettings => IsConnected || (!IsAway && !_isRetrying && _service.State.NoiseControl is not null);

    public string StatusText =>
        IsInUse ? "In use by another app"
        : IsAway ? "Disconnected"
        : IsConnecting ? "Connecting"
        : IsNotWorn ? "Not worn"
        : "";

    /// <summary>What to do about <see cref="IsAway"/>.</summary>
    public string AwayAdvice =>
        IsInUse
            ? "Close Sony Device Center or the other app using it"
            : "Turn on the headset, or connect it in Windows";

    /// <summary>The button next to <see cref="AwayAdvice"/>.</summary>
    public string AwayAction => IsInUse ? "Retry" : "Bluetooth settings";

    // --- Battery and sensor

    public bool HasBattery => !IsConnecting && !IsAway && _service.State.Battery is not null;

    public int BatteryLevel => _service.State.Battery?.Level ?? 0;

    public bool IsCharging => _service.State.Battery?.IsCharging ?? false;

    public bool IsNotWorn => _service.State.IsWorn == false;

    // --- Noise control

    /// <summary>In <see cref="ModeNames"/>; -1 when not known.</summary>
    public int ModeIndex
    {
        get => Array.IndexOf(ModeOrder, _mode.Value);
        set
        {
            if (value >= 0)
            {
                _mode.Pick(ModeOrder[value]);
            }
        }
    }

    public bool IsAmbient => _mode.Value == NoiseMode.Ambient;

    /// <summary>A double for the slider's sake.</summary>
    public double AmbientLevel
    {
        get => _ambientLevel.Value;
        set => _ambientLevel.Pick((int)value);
    }

    public string AmbientLevelText => _ambientLevel.Value.ToString(CultureInfo.CurrentCulture);

    public bool FocusOnVoice
    {
        get => _focusOnVoice.Value;
        set => _focusOnVoice.Pick(value);
    }

    // --- Sound

    /// <summary>In <see cref="PresetNames"/>; -1 when not known.</summary>
    public int PresetIndex
    {
        get => _equalizer.Value is { } equalizer ? Array.IndexOf(PresetIds, equalizer.Preset) : -1;
        set
        {
            if (value >= 0 && value != PresetIndex)
            {
                _equalizer.Pick(new Equalizer(PresetIds[value], []));
            }
        }
    }

    /// <summary>
    /// The equalizer's levels, empty when not known. Setting them on one of Sony's fixed presets
    /// saves them in Manual.
    /// </summary>
    public IReadOnlyList<int> Bands
    {
        get => _equalizer.Value?.Bands ?? [];
        set
        {
            // With a preset just picked and its levels not in yet, these came from the last one's.
            if (_equalizer is { IsPending: true, Value.Bands.Count: 0 } || value.SequenceEqual(Bands))
            {
                return;
            }

            var preset = IsPresetEditable ? _equalizer.Value!.Preset : EqualizerPreset.Manual.Id;
            _equalizer.Pick(new Equalizer(preset, value));
        }
    }

    public bool CanFlatten => IsPresetEditable && Bands.Any(level => level != Equalizer.FlatLevel);

    public bool Dsee
    {
        get => _dsee.Value;
        set => _dsee.Pick(value);
    }

    // --- Behavior. Some are read a moment later than the rest; until then there's nothing to change.

    public bool SpeakToChat
    {
        get => _speakToChat.Value;
        set => _speakToChat.Pick(value);
    }

    public bool PauseWhenTakenOff
    {
        get => _pauseWhenTakenOff.Value;
        set => _pauseWhenTakenOff.Pick(value);
    }

    public bool KnowsPauseWhenTakenOff => _service.State.PauseWhenTakenOff is not null;

    public bool PowerOffWhenTakenOff
    {
        get => _powerOffWhenTakenOff.Value;
        set => _powerOffWhenTakenOff.Pick(value);
    }

    public bool KnowsPowerOffWhenTakenOff => _service.State.PowerOffWhenTakenOff is not null;

    public bool AutoSwitch
    {
        get => _autoSwitch.Value;
        set => _autoSwitch.Pick(value);
    }

    public bool KnowsAutoSwitch => _service.State.AutoSwitch is not null;

    // --- Devices

    /// <summary>Whether there are two connected devices to choose from.</summary>
    public bool HasSources => HasSettings && _service.State.Devices is { Count: > 1 };

    public IReadOnlyList<string> SourceNames => [.. (_service.State.Devices ?? []).Select(device => device.Name)];

    /// <summary>The one it plays from, in <see cref="SourceNames"/>.</summary>
    public int SourceIndex
    {
        get => (_service.State.Devices ?? []).Select(device => device.Address).ToList().IndexOf(_source.Value!);
        set
        {
            if (value >= 0 && _service.State.Devices is { } devices && value < devices.Count)
            {
                _source.Pick(devices[value].Address);
            }
        }
    }

    // --- Details

    public string? Codec => _service.State.Codec;

    public string? Firmware => _service.State.Firmware;

    public bool HasCodec => Codec is not null;

    public bool HasFirmware => Firmware is not null;

    public bool HasDetails => HasSettings && (HasCodec || HasFirmware);

    private bool IsPresetEditable =>
        _equalizer.Value is { } equalizer && EqualizerPreset.FromId(equalizer.Preset).IsEditable;

    /// <summary>Sets every band to 0.</summary>
    public void Flatten() => Bands = [.. Equalizer.Frequencies.Select(_ => Equalizer.FlatLevel)];

    public void Retry() => _service.Retry();

    public void Dispose()
    {
        _service.Changed -= OnServiceChanged;
        IsActive = false;
    }

    private static Task SetNoiseControlAsync(Headset headset, Func<NoiseControl, NoiseControl> change) =>
        headset.SetNoiseControlAsync(change(headset.State.NoiseControl ?? NoiseControl.Default));

    private Setting<T> Create<T>(Func<HeadsetState, T> read, Func<Headset, T, Task> write) =>
        new(_service, read, write, Refresh);

    /// <summary>On any thread. Several changes at once make one refresh; a closed flyout needs none.</summary>
    private void OnServiceChanged()
    {
        if ((IsActive || _isAppWindow) && !Interlocked.Exchange(ref _isRefreshQueued, true))
        {
            _uiThread.Post(
                _ =>
                {
                    _isRefreshQueued = false;
                    Refresh();
                },
                null
            );
        }
    }

    private void Refresh()
    {
        _isRetrying = IsInUse || (_isRetrying && IsConnecting);
        if (!IsConnected)
        {
            _hasAskedForDetails = false;
        }
        else if (_isAppWindow && !_hasAskedForDetails)
        {
            _hasAskedForDetails = true;
            _ = _service.RunAsync(headset => headset.RefreshDetailsAsync());
        }

        PropertyChanged?.Invoke(this, EverythingChanged);
    }
}
