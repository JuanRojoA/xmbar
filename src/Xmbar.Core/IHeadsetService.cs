namespace Xmbar.Core;

/// <summary>The headset as the UI sees it. Call it from one thread.</summary>
public interface IHeadsetService
{
    /// <summary>Raised on any thread when the status or the state may have changed.</summary>
    event Action? Changed;

    LinkStatus Status { get; }

    string DeviceName { get; }

    /// <summary>What the headset says, or said last.</summary>
    HeadsetState State { get; }

    /// <summary>Asks for the control link. It stays open while anyone holds it, and a while longer.</summary>
    void Hold();

    /// <summary>Undoes one <see cref="Hold"/>.</summary>
    void Release();

    /// <summary>Tries the link again now, as if for the first time. Does nothing unless it's held.</summary>
    void Retry();

    /// <summary>
    /// Runs a command, waiting for a link that's still opening.
    /// </summary>
    /// <returns>Whether it worked. It doesn't when there's no link.</returns>
    Task<bool> RunAsync(Func<Headset, Task> command);
}
