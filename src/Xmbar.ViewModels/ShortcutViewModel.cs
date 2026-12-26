using System.ComponentModel;
using Xmbar.Common;

namespace Xmbar.ViewModels;

/// <summary>Where the shortcut's keys are registered with Windows: the tray.</summary>
public interface IShortcutOwner
{
    /// <summary>Takes the keys now in <see cref="ShortcutSettings"/>.</summary>
    /// <returns>False when another app already has them.</returns>
    bool Register();

    /// <summary>Lets go of the keys until the next <see cref="Register"/>.</summary>
    void Suspend();
}

/// <summary>The noise-control shortcut's settings. Changes apply at once.</summary>
/// <param name="owner">Null where the keys are only shown.</param>
public sealed class ShortcutViewModel(ShortcutSettings settings, IShortcutOwner? owner = null) : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs EverythingChanged = new(string.Empty);

    private static readonly (NoiseModes Modes, string Name)[] Choices =
    [
        (NoiseModes.NoiseCancelling | NoiseModes.Ambient, "ANC and Ambient"),
        (NoiseModes.NoiseCancelling | NoiseModes.Off, "ANC and Off"),
        (NoiseModes.Ambient | NoiseModes.Off, "Ambient and Off"),
        (NoiseModes.NoiseCancelling | NoiseModes.Ambient | NoiseModes.Off, "ANC, Ambient and Off"),
    ];

    private bool _isTaken = owner?.Register() == false;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>What it can switch between.</summary>
    public static string[] ModesNames { get; } = [.. Choices.Select(choice => choice.Name)];

    /// <summary>In <see cref="ModesNames"/>.</summary>
    public int ModesIndex
    {
        get => Math.Max(0, Array.FindIndex(Choices, choice => choice.Modes == settings.Modes));
        set
        {
            if (value >= 0 && value != ModesIndex)
            {
                settings.Modes = Choices[value].Modes;
                Refresh();
            }
        }
    }

    /// <summary>Whether a middle-click on the tray icon does the same.</summary>
    public bool MiddleClick
    {
        get => settings.MiddleClick;
        set
        {
            if (value != MiddleClick)
            {
                settings.MiddleClick = value;
            }
        }
    }

    public string Summary => $"Switch between {ModesNames[ModesIndex]}";

    /// <summary>Whether the next keys pressed are the new shortcut.</summary>
    public bool IsRecording { get; private set; }

    public string KeysText => IsRecording ? "Press the new shortcut" : settings.Keys.ToString();

    /// <summary>For screen readers.</summary>
    public string KeysDescription => $"Switch noise control with: {KeysText}";

    public bool HasKeys => settings.Keys != KeyChord.None;

    /// <summary>What's wrong with the keys, if anything.</summary>
    public string Problem =>
        IsRecording ? ""
        : _isTaken ? "Another app already uses this shortcut, so it won’t work here."
        : settings.Keys.FindTypedCharacter() is { } typed
            ? $"On one of your keyboard layouts these keys type “{typed}”. The shortcut will replace it."
        : "";

    public bool HasProblem => Problem.Length > 0;

    public void StartRecording()
    {
        owner?.Suspend(); // or the current keys would do their work instead of being recorded
        IsRecording = true;
        Refresh();
    }

    /// <param name="keys">Null to keep the ones there were.</param>
    public void StopRecording(KeyChord? keys = null)
    {
        if (IsRecording)
        {
            IsRecording = false;
            Use(keys ?? settings.Keys);
        }
    }

    public void Clear()
    {
        IsRecording = false;
        Use(KeyChord.None);
    }

    /// <summary>Reads the settings again: another window may have changed them.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, EverythingChanged);

    private void Use(KeyChord keys)
    {
        settings.Keys = keys;
        _isTaken = owner?.Register() == false;
        Refresh();
    }
}
