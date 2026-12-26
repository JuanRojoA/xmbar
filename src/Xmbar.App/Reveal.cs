using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Xmbar.App;

/// <summary>Opens and closes an element by its height.</summary>
sealed class Reveal
{
    readonly Tween _tween;

    public Reveal(FrameworkElement host, double height)
    {
        var clip = new RectangleGeometry();
        host.Clip = clip;
        _tween = new(250, shown =>
        {
            host.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
            host.Height = height * shown;
            host.Opacity = shown;
            clip.Rect = new Windows.Foundation.Rect(0, 0, 10000, height * shown);
        });
        _tween.To(0, animate: false);
    }

    public bool Running => _tween.Running;
    public void Show(bool shown, bool animate) => _tween.To(shown ? 1 : 0, animate);
}
