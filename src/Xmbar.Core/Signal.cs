namespace Xmbar.Core;

/// <summary>
/// Wakes whoever waits. Take <see cref="Next"/> before checking conditions, then wait for it:
/// a signal in between isn't missed.
/// </summary>
internal sealed class Signal
{
    private TaskCompletionSource _next = Create();

    public Task Next => Volatile.Read(ref _next).Task;

    public void Raise() => Interlocked.Exchange(ref _next, Create()).SetResult();

    private static TaskCompletionSource Create() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
