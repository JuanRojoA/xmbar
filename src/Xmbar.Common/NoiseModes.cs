namespace Xmbar.Common;

/// <summary>Which noise-control modes the shortcut goes through.</summary>
[Flags]
public enum NoiseModes
{
    None = 0,
    Off = 1,
    NoiseCancelling = 2,
    Ambient = 4,
}
