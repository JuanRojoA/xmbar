namespace Xmbar.Tests.Fakes;

internal static class Eventually
{
    /// <summary>Waits for work on other threads.</summary>
    public static async Task TrueAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            Assert.False(limit.IsCancellationRequested, "It never happened");
            await Task.Delay(1);
        }
    }
}
