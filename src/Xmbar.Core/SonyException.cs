namespace Xmbar.Core;

/// <summary>The headset, or the link to it, didn't do what was asked.</summary>
public class SonyException(string message) : Exception(message);

public sealed class SonyTimeoutException(string message) : SonyException(message);

public sealed class SonyDisconnectedException(string message) : SonyException(message);
