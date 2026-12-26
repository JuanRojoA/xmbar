using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace Xmbar.App.Controls;

/// <summary>One band: its level, a slider filled from the middle, and its frequency.</summary>
public sealed partial class EqualizerBand : UserControl
{
    private const double SliderHeight = 140;
    private const double ThumbSize = 20;

    public EqualizerBand(int frequency)
    {
        InitializeComponent();
        var inKilohertz = frequency >= 1000;
        NameText.Text = inKilohertz ? $"{frequency / 1000}k" : $"{frequency}";
        AutomationProperties.SetName(LevelSlider, inKilohertz ? $"{frequency / 1000} kilohertz" : $"{frequency} hertz");
    }

    /// <summary>Someone moved it.</summary>
    public event Action? Moved;

    /// <summary>0 is flat.</summary>
    public int Level
    {
        get => (int)LevelSlider.Value;
        set => LevelSlider.Value = value;
    }

    private void LevelSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        var level = (int)e.NewValue;
        LevelText.Text = level switch
        {
            > 0 => $"+{level}",
            < 0 => $"−{-level}",
            _ => "0",
        };

        var step = (SliderHeight - ThumbSize) / (LevelSlider.Maximum - LevelSlider.Minimum);
        Fill.Height = Math.Abs(level) * step;
        FillShift.Y = -level * step / 2; // it's centered, so this puts one end in the middle
        Moved?.Invoke();
    }
}
