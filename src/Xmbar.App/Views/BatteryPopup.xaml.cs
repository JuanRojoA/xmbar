using Microsoft.UI.Xaml.Input;

namespace Xmbar.App.Views;

/// <summary>
/// Says the battery is low. Drawn here rather than sent as a Windows notification, so it's seen
/// with Do Not Disturb on. A click dismisses it.
/// </summary>
public sealed partial class BatteryPopup : PopupWindow
{
    public BatteryPopup()
    {
        InitializeComponent();
        // The gap leaves room for the mode popup.
        SetUp(new PopupLayout(Width: 288, Height: 64, GapBelow: 72, TimeSpan.FromSeconds(8)));
    }

    public void Show(string device, int level, bool stays)
    {
        Detail.Text = $"{device}, {level}% left";
        Appear(stays);
    }

    private void Content_Tapped(object sender, TappedRoutedEventArgs e) => Hide();
}
