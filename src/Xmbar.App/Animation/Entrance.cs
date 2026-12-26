using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;

namespace Xmbar.App.Animation;

/// <summary>A window's content fading in as it slides up into place.</summary>
internal sealed class Entrance
{
    private readonly Storyboard _storyboard = new();

    /// <param name="distance">How far below its place it starts.</param>
    public Entrance(UIElement content, double distance, TimeSpan slide, TimeSpan fade)
    {
        var shift = new TranslateTransform();
        content.RenderTransform = shift;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 6 };
        Add(shift, "Y", from: distance, to: 0, slide, ease);
        Add(content, "Opacity", from: 0, to: 1, fade);
    }

    public void Play()
    {
        _storyboard.Begin();
        if (!Motion.IsEnabled)
        {
            _storyboard.SkipToFill();
        }
    }

    private void Add(
        DependencyObject target,
        string property,
        double from,
        double to,
        TimeSpan duration,
        EasingFunctionBase? ease = null
    )
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = duration,
            EasingFunction = ease,
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        _storyboard.Children.Add(animation);
    }
}
