namespace Xmbar.Tray;

/// <summary>
/// Decides when to say that the battery is low: once per discharge, and not before a second look
/// confirms it.
/// </summary>
internal sealed class LowBatteryWatch
{
    public const int LowLevel = 20;
    public const int RechargedLevel = 30;

    private bool _isSuspected;
    private bool _hasWarned;

    /// <param name="level">Null when not known.</param>
    /// <returns>Whether to take a second look in a while, with <see cref="Confirm"/>.</returns>
    public bool Update(int? level)
    {
        if (level >= RechargedLevel)
        {
            _hasWarned = false;
        }

        var wasSuspected = _isSuspected;
        _isSuspected = level <= LowLevel && !_hasWarned;
        return _isSuspected && !wasSuspected;
    }

    /// <summary>The second look, after an <see cref="Update"/>.</summary>
    /// <returns>Whether to warn now.</returns>
    public bool Confirm()
    {
        if (!_isSuspected)
        {
            return false;
        }

        (_isSuspected, _hasWarned) = (false, true);
        return true;
    }
}
