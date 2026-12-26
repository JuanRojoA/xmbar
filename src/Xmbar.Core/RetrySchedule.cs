namespace Xmbar.Core;

/// <summary>
/// When to try a failing link again, and when to call it in use. That takes two failures and a
/// moment since the first attempt, as one alone can be the headset still starting up. Refusals
/// get there in 2-3 seconds, unanswered handshakes in 5.
/// </summary>
internal sealed class RetrySchedule(TimeProvider time)
{
    private static readonly TimeSpan InUseAfter = TimeSpan.FromSeconds(1.75);
    private static readonly TimeSpan QuickRetry = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan[] Backoff =
    [
        TimeSpan.FromSeconds(4),
        TimeSpan.FromSeconds(8),
        TimeSpan.FromSeconds(16),
        TimeSpan.FromSeconds(30),
    ];

    private long _start = time.GetTimestamp();
    private bool _opened;
    private int _backoffs;

    /// <summary>In a row.</summary>
    public int Failures { get; private set; }

    public TimeSpan Elapsed => time.GetElapsedTime(_start);

    public bool IsInUse => Failures >= 2 && Elapsed >= InUseAfter;

    /// <summary>Call before the first attempt of a run.</summary>
    public void Start()
    {
        _start = time.GetTimestamp();
        (_opened, _backoffs) = (false, 0);
    }

    /// <summary>The link opened. It may still fail before it's of any use.</summary>
    public void Opened() => _opened = true;

    public void Failed()
    {
        if (Failures++ == 0 && _opened)
        {
            Start(); // the time it was open doesn't count
        }
    }

    /// <summary>The next attempt starts a new run.</summary>
    public void Reset() => Failures = 0;

    /// <summary>How long to wait before the next attempt, longer each time once in use.</summary>
    public TimeSpan NextPause() => IsInUse ? NextBackoff() : QuickRetry;

    public TimeSpan NextBackoff() => Backoff[Math.Min(_backoffs++, Backoff.Length - 1)];
}
