using System.Diagnostics;
using Microsoft.Extensions.Time.Testing;

namespace Xmbar.Tests.Fakes;

internal static class FakeTimeExtensions
{
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan LongStep = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long background work must have nothing to do before the clock moves on. Throwing an
    /// exception takes a good part of it.
    /// </summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(1);

    /// <summary>Lets time pass in small steps, with everything reacting in between, until the condition holds.</summary>
    /// <param name="limit">Fails after this long. The steps are bigger if it's more than a few minutes.</param>
    /// <returns>How much time passed on the fake clock.</returns>
    public static async Task<TimeSpan> RunUntilAsync(
        this FakeTimeProvider time,
        Func<bool> condition,
        TimeSpan? limit = null
    )
    {
        var start = time.GetUtcNow();
        var step = limit > DefaultLimit ? LongStep : Step;
        await SettleAsync(condition);
        while (!condition())
        {
            Assert.True(time.GetUtcNow() - start < (limit ?? DefaultLimit), "It never happened");
            time.Advance(step);
            await SettleAsync(condition);
        }

        return time.GetUtcNow() - start;
    }

    /// <summary>Lets this much time pass, whatever happens.</summary>
    public static async Task RunForAsync(this FakeTimeProvider time, TimeSpan duration)
    {
        var end = time.GetUtcNow() + duration;
        await time.RunUntilAsync(() => time.GetUtcNow() >= end, duration + Step);
    }

    /// <summary>Waits until background work has caught up with the clock. Tests don't run in parallel, so it's all ours.</summary>
    private static async Task SettleAsync(Func<bool> condition)
    {
        for (var since = Stopwatch.GetTimestamp(); Stopwatch.GetElapsedTime(since) < Quiet && !condition(); )
        {
            await Task.Run(static () => Thread.Sleep(0));
            if (ThreadPool.PendingWorkItemCount > 0)
            {
                since = Stopwatch.GetTimestamp();
            }
        }
    }
}
