using Microsoft.UI.Xaml.Input;

namespace Xmbar.App;

/// <summary>
/// Says the battery is low. Drawn here rather than sent as a Windows notification, so it's seen
/// with Do Not Disturb on. A click dismisses it.
/// </summary>
public sealed partial class BatteryPopup : PopupWindow
{
    public BatteryPopup()
    {
        InitializeComponent();
        Setup(width: 288, height: 64, above: 72 /* clear of the mode popup */, clickThrough: false, seconds: 8);
    }

    public void Show(string device, int level, bool stay = false)
    {
        Detail.Text = $"{device}, {level}% left";
        if (!Appear(stay)) return;
        ShowStoryboard.Begin();
        if (!Tween.Enabled) ShowStoryboard.SkipToFill();
    }

    void Root_Tapped(object sender, TappedRoutedEventArgs e) => Hide();
}