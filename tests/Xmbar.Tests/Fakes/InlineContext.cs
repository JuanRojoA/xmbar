namespace Xmbar.Tests.Fakes;

/// <summary>Stands in for the UI thread: runs what's posted to it right there.</summary>
internal sealed class InlineContext : SynchronizationContext
{
    public override void Post(SendOrPostCallback d, object? state) => d(state);

    /// <summary>Creates something that keeps the current context to post to.</summary>
    public static T Create<T>(Func<T> create)
    {
        var before = Current;
        SetSynchronizationContext(new InlineContext());
        try
        {
            return create();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }
}
