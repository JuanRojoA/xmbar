using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Xmbar.App;

/// <summary>One band: its level, a slider filled from the middle, and its frequency.</summary>
public sealed partial class EqualizerBand : UserControl
{
    const double Step = (140 - 20) / 12.0; // the thumb's travel over the slider's range

    public EqualizerBand(string name, string spoken)
    {
        InitializeComponent();
        NameText.Text = name;
        AutomationProperties.SetName(Level, spoken);
    }

    public event Action? Moved;

    public int Value
    {
        get => (int)Level.Value;
        set => Level.Value = value;
    }

    void Level_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        var value = (int)e.NewValue;
        LevelText.Text = value switch { > 0 => $"+{value}", < 0 => $"\u2212{-value}", _ => "0" };
        Fill.Height = Math.Abs(value) * Step;
        FillShift.Y = -value * Step / 2;
        Moved?.Invoke();
    }
}
