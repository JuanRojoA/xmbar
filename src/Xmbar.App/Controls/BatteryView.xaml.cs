using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xmbar.App.Animation;

namespace Xmbar.App.Controls;

/// <summary>The battery gauge and its percentage.</summary>
public sealed partial class BatteryView : UserControl
{
    private const double FullWidth = 19;

    private readonly Tween _level;

    public BatteryView()
    {
        InitializeComponent();
        _level = new Tween(TimeSpan.FromMilliseconds(400), ShowLevel);
    }

    /// <summary>In percent.</summary>
    public int Level
    {
        set => _level.To(value, Visibility == Visibility.Visible && Motion.IsWantedFor(this));
    }

    public bool IsCharging
    {
        set => ChargingIcon.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowLevel(double level)
    {
        Fill.Width = FullWidth * level / 100;
        LevelText.Text = $"{Math.Round(level)}%";
    }
}
