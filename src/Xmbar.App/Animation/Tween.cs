using System.Diagnostics;
using Microsoft.UI.Xaml.Media;

namespace Xmbar.App.Animation;

/// <summary>Moves a number to its target frame by frame, for what storyboards can't animate.</summary>
/// <param name="apply">Gets every value on the way, and the target.</param>
internal sealed class Tween(TimeSpan duration, Action<double> apply)
{
    private readonly Stopwatch _clock = new();
    private double _from;
    private double _to;
    private double _value;

    public bool IsRunning { get; private set; }

    public void To(double target, bool animate)
    {
        if (!animate || !Motion.IsEnabled || target == _value)
        {
            Stop();
            _to = _value = target;
            apply(target);
        }
        else if (!IsRunning || target != _to)
        {
            (_from, _to) = (_value, target);
            _clock.Restart();
            Start();
        }
    }

    private void Start()
    {
        if (!IsRunning)
        {
            IsRunning = true;
            CompositionTarget.Rendering += OnFrame;
        }
    }

    private void Stop()
    {
        if (IsRunning)
        {
            IsRunning = false;
            CompositionTarget.Rendering -= OnFrame;
        }
    }

    private void OnFrame(object? sender, object e)
    {
        var progress = _clock.Elapsed / duration;
        if (progress >= 1)
        {
            Stop();
            _value = _to;
        }
        else
        {
            // Sine ease-out. A window's content follows a resize a frame late, so no step may be big.
            _value = _from + (_to - _from) * Math.Sin(progress * Math.PI / 2);
        }

        apply(_value);
    }
}
