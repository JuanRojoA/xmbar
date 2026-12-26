using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Xmbar.App.Animation;

namespace Xmbar.App.Controls;

/// <summary>Opens and closes its one child by its height, from the top down.</summary>
public sealed partial class Reveal : Panel
{
    private const double Overhang = 100; // focus rings may stick out at the sides

    private readonly Tween _opening;
    private readonly RectangleGeometry _clip = new();
    private double _shown; // 0 to 1

    public Reveal()
    {
        Clip = _clip;
        Visibility = Visibility.Collapsed;
        _opening = new Tween(TimeSpan.FromMilliseconds(250), Show);
    }

    public bool IsOpen
    {
        get;
        set
        {
            field = value;
            _opening.To(value ? 1 : 0, Motion.IsWantedFor(this));
        }
    }

    public bool IsMoving => _opening.IsRunning;

    protected override Size MeasureOverride(Size availableSize)
    {
        var child = Children[0];
        child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return new Size(child.DesiredSize.Width, child.DesiredSize.Height * _shown);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var child = Children[0];
        child.Arrange(new Rect(0, 0, finalSize.Width, child.DesiredSize.Height));
        _clip.Rect = new Rect(-Overhang, 0, finalSize.Width + 2 * Overhang, finalSize.Height);
        return finalSize;
    }

    private void Show(double shown)
    {
        _shown = shown;
        Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        Opacity = shown;
        InvalidateMeasure();
    }
}
