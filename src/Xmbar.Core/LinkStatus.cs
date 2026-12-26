namespace Xmbar.Core;

public enum LinkStatus
{
    /// <summary>The headset isn't connected to this PC.</summary>
    Searching,

    /// <summary>It is, but nobody here needs the control link, so it's free for the phone app.</summary>
    Idle,

    Connecting,
    Connected,

    /// <summary>
    /// The control link keeps failing: another program on this PC, such as Sony Device Center, has
    /// it. A phone doesn't get in the way, as the headset drops it for us. Retried in the background.
    /// </summary>
    InUse,
}
