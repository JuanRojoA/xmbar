using Microsoft.UI.Xaml;
using Xmbar.ViewModels;

namespace Xmbar.App.Views;

/// <summary>Says what the noise-control shortcut did, where Windows shows the volume. Clicks go through it.</summary>
public sealed partial class ModePopup : PopupWindow
{
    public ModePopup()
    {
        InitializeComponent();
        SetUp(new PopupLayout(Width: 232, Height: 48, GapBelow: 12, TimeSpan.FromSeconds(1.6), IsClickThrough: true));
    }

    public void Show(ModeNotice notice, bool stays = false)
    {
        Label.Text = notice.Text;
        Ring.IsActive = notice.IsBusy;
        Ring.Visibility = notice.IsBusy ? Visibility.Visible : Visibility.Collapsed;
        HeadphonesIcon.Visibility = notice.IsBusy ? Visibility.Collapsed : Visibility.Visible;
        Appear(stays: notice.IsBusy || stays);
    }
}
