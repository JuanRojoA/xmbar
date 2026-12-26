using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>
/// Connects a window's controls to the headset: shows its settings in them and sends what
/// people change. The flyout and the main window each have one.
/// </summary>
sealed class HeadsetControls
{
    static readonly NoiseMode[] ModeOrder = [NoiseMode.NoiseCancelling, NoiseMode.Ambient, NoiseMode.Off];

    public required Segmented Modes { get; init; }
    public required Reveal Ambient { get; init; }
    public required Slider Level { get; init; }
    public required TextBlock LevelText { get; init; }
    public required ToggleSwitch Voice { get; init; }
    public required ComboBox Equalizer { get; init; }
    /// <summary>The band editor and the button that flattens it; only the main window has them.</summary>
    public EqualizerView? Bands { get; init; }
    public Button? FlattenButton { get; init; }
    public required ToggleSwitch Dsee { get; init; }
    public required ToggleSwitch SpeakToChat { get; init; }
    // Only the main window has these.
    public ToggleSwitch? PauseOff { get; init; }
    public ToggleSwitch? PowerOff { get; init; }
    public ToggleSwitch? AutoSwitch { get; init; }
    public required Segmented Sources { get; init; }
    /// <summary>What to hide while there's one device: with nothing to choose from.</summary>
    public required UIElement SourcesHost { get; init; }

    readonly HeadsetService _service;
    readonly Action _refresh;
    readonly DispatcherQueueTimer _levelTimer;
    readonly Choice<NoiseMode> _mode;
    readonly Choice<string> _source; // address
    readonly Choice<Core.Equalizer> _equalizer; // without bands: just the preset
    int _preset = -1; // shown
    IReadOnlyList<ConnectedDevice> _devices = [];
    bool _updating;

    /// <param name="refresh">Redraws the window; it should end up calling <see cref="Show"/>.</param>
    public HeadsetControls(HeadsetService service, DispatcherQueue dispatcher, Action refresh)
    {
        (_service, _refresh) = (service, refresh);
        _mode = new(service, (h, mode) => h.SetNoiseModeAsync(mode), refresh);
        _source = new(service, (h, address) => h.PlayFromAsync(address), refresh); // refused: the selection goes back
        _equalizer = new(service, (h, eq) => eq.Bands.Length > 0 ? h.SetEqualizerBandsAsync(eq.Bands, eq.Preset) : h.SetEqualizerPresetAsync(eq.Preset), refresh);
        _levelTimer = dispatcher.CreateTimer();
        _levelTimer.Interval = TimeSpan.FromMilliseconds(180);
        _levelTimer.IsRepeating = false;
    }

    /// <summary>Call once the controls are set.</summary>
    public HeadsetControls Attach()
    {
        Modes.SetItems("ANC", "Ambient", "Off");
        Modes.Picked += i => _mode.Pick(ModeOrder[i]);
        Sources.Picked += i => _source.Pick(_devices[i].Address);
        foreach (var (id, _, label) in EqPresets.Xm6) Equalizer.Items.Add(new ComboBoxItem { Content = label, Tag = id });

        Level.ValueChanged += (_, e) =>
        {
            LevelText.Text = ((int)e.NewValue).ToString();
            if (_updating) return;
            _levelTimer.Stop();
            _levelTimer.Start();
        };
        _levelTimer.Tick += (_, _) =>
        {
            var level = (int)Level.Value;
            Send(h => h.SetNoiseControlAsync((h.State.NoiseControl ?? new NoiseControl(NoiseMode.Ambient, level, false))
                with { Mode = NoiseMode.Ambient, AmbientLevel = level }));
        };
        Voice.Toggled += (_, _) =>
        {
            var on = Voice.IsOn;
            Send(h => h.SetNoiseControlAsync((h.State.NoiseControl ?? new NoiseControl(NoiseMode.Ambient, 10, on)) with { FocusOnVoice = on }));
        };
        Equalizer.SelectionChanged += (_, _) =>
        {
            if (!_updating && Equalizer.SelectedItem is ComboBoxItem { Tag: int preset }) _equalizer.Pick(new Core.Equalizer(preset, []));
        };
        if (Bands is not null) Bands.Changed += SetBands;
        if (FlattenButton is not null) FlattenButton.Click += (_, _) => SetBands([.. Enumerable.Repeat(6, 10)]);
        Dsee.Toggled += (_, _) => { var on = Dsee.IsOn; Send(h => h.SetDseeAsync(on)); };
        SpeakToChat.Toggled += (_, _) => { var on = SpeakToChat.IsOn; Send(h => h.SetSpeakToChatAsync(on)); };
        AttachLate(PauseOff, (h, on) => h.SetPauseWhenTakenOffAsync(on));
        AttachLate(PowerOff, (h, on) => h.SetPowerOffWhenTakenOffAsync(on));
        AttachLate(AutoSwitch, (h, on) => h.SetAutoSwitchAsync(on));
        return this;
    }

    /// <summary>The fixed presets can't be changed: from one of those, the bands go to Manual.</summary>
    void SetBands(int[] bands)
    {
        // A preset was just picked and its bands aren't in yet: these are the last one's, don't save them in it.
        if (_equalizer.TryGet(out var pending) && pending.Bands.Length == 0) return;
        _equalizer.Pick(new Core.Equalizer(EqPresets.IsEditable(_preset) ? _preset : EqPresets.Manual, bands));
    }

    void AttachLate(ToggleSwitch? toggle, Func<Headset, bool, Task> set)
    {
        if (toggle is null) return;
        toggle.IsEnabled = false; // until its setting is known
        toggle.Toggled += (_, _) => { var on = toggle.IsOn; Send(h => set(h, on)); };
    }

    /// <summary>For settings read after the link opens: a new link starts without them, so keep showing the last.</summary>
    static void ShowLate(ToggleSwitch? toggle, bool? on)
    {
        if (toggle is null || on is not { } value) return;
        toggle.IsOn = value;
        toggle.IsEnabled = true;
    }

    async void Send(Func<Headset, Task> command)
    {
        if (_updating) return; // Show moved the control
        await _service.RunAsync(command);
        _refresh();
    }

    public void Show(HeadsetState state, bool animate)
    {
        _updating = true;
        try
        {
            var nc = state.NoiseControl;
            var mode = _mode.TryGet(out var picked) ? picked : nc?.Mode;
            Modes.Show(mode is { } m ? Array.IndexOf(ModeOrder, m) : -1, animate);
            Ambient.Show(mode == NoiseMode.Ambient, animate);
            if (nc is not null)
            {
                Level.Value = Math.Clamp(nc.AmbientLevel, 1, 20);
                LevelText.Text = ((int)Level.Value).ToString();
                Voice.IsOn = nc.FocusOnVoice;
            }
            var eq = _equalizer.TryGet(out var wantedEq) ? wantedEq : state.Equalizer;
            _preset = eq?.Preset ?? -1;
            Equalizer.SelectedIndex = EqPresets.IndexOf(_preset);
            Bands?.Show(eq?.Bands ?? []);
            FlattenButton?.Visibility = Bands is { IsFlat: false } && EqPresets.IsEditable(_preset) ? Visibility.Visible : Visibility.Collapsed;
            Dsee.IsOn = state.Dsee == true;
            SpeakToChat.IsOn = state.SpeakToChat == true;
            ShowLate(PauseOff, state.PauseWhenTakenOff);
            ShowLate(PowerOff, state.PowerOffWhenTakenOff);
            ShowLate(AutoSwitch, state.AutoSwitch);

            // The headset takes two at most.
            SourcesHost.Visibility = state.Devices is { Count: 2 } ? Visibility.Visible : Visibility.Collapsed;
            if (state.Devices is not { Count: 2 } devices) return;
            _devices = devices;
            Sources.SetItems(devices[0].Name, devices[1].Name);
            var wanted = _source.TryGet(out var address);
            Sources.Show(Array.FindIndex([.. devices], d => wanted ? d.Address == address : d.Playing), animate);
        }
        finally { _updating = false; }
    }
}

/// <summary>Shows a pick at once and sends it; of several quick picks only the last matters.</summary>
sealed class Choice<T>(HeadsetService service, Func<Headset, T, Task> send, Action refresh) where T : notnull
{
    T _value = default!;
    int _picks;
    bool _waiting, _sending;

    /// <summary>The pick the headset hasn't confirmed yet.</summary>
    public bool TryGet(out T value)
    {
        value = _value;
        return _waiting;
    }

    public async void Pick(T value)
    {
        (_value, _waiting) = (value, true);
        _picks++;
        refresh();
        if (_sending) return;
        _sending = true;
        while (_waiting)
        {
            var (pick, next) = (_picks, _value);
            await service.RunAsync(h => send(h, next));
            if (_picks == pick) _waiting = false;
        }
        _sending = false;
        refresh();
    }
}
