using Xmbar.Core;

namespace Xmbar.ViewModels;

/// <summary>
/// A setting on screen: shows a pick at once, sends it, and goes back to what the headset says
/// when that's done, whether it worked or not. Of several quick picks only the last matters.
/// </summary>
/// <param name="read">What the headset says.</param>
/// <param name="write">Sends a pick.</param>
/// <param name="changed">Told when <see cref="Value"/> may have changed.</param>
/// <param name="settle">How long picks must stop for before the last one is sent.</param>
internal sealed class Setting<T>(
    IHeadsetService service,
    Func<HeadsetState, T> read,
    Func<Headset, T, Task> write,
    Action changed,
    TimeSpan settle = default,
    TimeProvider? time = null
)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private T? _pick;
    private int _picks;
    private bool _isSending;

    /// <summary>Whether there's a pick the headset hasn't confirmed yet.</summary>
    public bool IsPending { get; private set; }

    public T Value => IsPending ? _pick! : read(service.State);

    /// <summary>Does nothing if it's the value already: that's a control repeating what it was told to show.</summary>
    public async void Pick(T value)
    {
        if (EqualityComparer<T>.Default.Equals(value, Value))
        {
            return;
        }

        (_pick, IsPending) = (value, true);
        _picks++;
        changed();
        if (_isSending)
        {
            return;
        }

        _isSending = true;
        for (var sent = 0; sent != _picks; )
        {
            await SettleAsync();
            sent = _picks;
            var pick = _pick;
            await service.RunAsync(headset => write(headset, pick));
        }

        IsPending = _isSending = false;
        changed();
    }

    private async Task SettleAsync()
    {
        for (var seen = 0; settle > TimeSpan.Zero && seen != _picks; )
        {
            seen = _picks;
            await Task.Delay(settle, _time);
        }
    }
}
