using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xmbar.Core;

namespace Xmbar.App;

/// <summary>The battery gauge and its percentage. Hidden while the level isn't known.</summary>
public sealed partial class BatteryView : UserControl
{
    readonly Tween _level;

    public BatteryView()
    {
        InitializeComponent();
        _level = new(400, level =>
        {
            Fill.Width = 19 * level / 100;
            Level.Text = $"{Math.Round(level)}%";
        });
    }

    public void Show(Battery? battery, bool animate)
    {
        var shown = Visibility == Visibility.Visible;
        Visibility = battery is null ? Visibility.Collapsed : Visibility.Visible;
        if (battery is null) return;
        _level.To(battery.Level, animate && shown);
        ChargingIcon.Visibility = battery.Charging ? Visibility.Visible : Visibility.Collapsed;
    }
}
