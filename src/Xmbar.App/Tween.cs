using System.Diagnostics;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace Xmbar.App;

/// <summary>Moves a number to its target, frame by frame, for what storyboards can't animate.</summary>
sealed class Tween(double milliseconds, Action<double> apply)
{
    static readonly UISettings Settings = new();

    /// <summary>"Animation effects" in Windows' accessibility settings.</summary>
    public static bool Enabled => Settings.AnimationsEnabled;

    readonly Stopwatch _clock = new();
    double _from, _to, _value;

    public bool Running { get; private set; }

    public void To(double target, bool animate = true)
    {
        if (Running && animate && target == _to) return;
        if (!animate || !Enabled || target == _value)
        {
            Stop();
            _to = _value = target;
            apply(target);
            return;
        }
        (_from, _to) = (_value, target);
        _clock.Restart();
        if (Running) return;
        Running = true;
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? sender, object e)
    {
        var t = _clock.Elapsed.TotalMilliseconds / milliseconds;
        if (t >= 1) Stop();
        // Sine ease-out. The window's content follows a resize a frame late, so no step may be big.
        _value = t >= 1 ? _to : _from + (_to - _from) * Math.Sin(t * Math.PI / 2);
        apply(_value);
    }

    void Stop()
    {
        if (!Running) return;
        Running = false;
        CompositionTarget.Rendering -= OnFrame;
    }
}
