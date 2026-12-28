namespace TiToolbox.Core.Tweaks;

/// <summary>One change to Windows that belongs to a toggle.</summary>
public abstract class TweakOperation
{
    /// <summary>
    /// Whether this operation alone tells that the feature is off. Supporting values that
    /// Windows or other programs also write do not decide the shown state.
    /// </summary>
    public bool Decides { get; init; } = true;

    /// <summary>
    /// For features that Windows leaves off: anything but the on value means off. Without it,
    /// anything but the off value means on.
    /// </summary>
    public bool OffByDefault { get; init; }

    /// <summary>Whether this operation makes the feature show as off.</summary>
    public bool IsOff => Decides && (OffByDefault ? !Matches(true) : Matches(false));

    public virtual bool RequiresAdmin => true;

    /// <summary>Whether Windows currently has the value this operation writes for the state.</summary>
    public abstract bool Matches(bool on);

    public abstract void Apply(bool on);

    /// <summary>Remembers the current value; the returned action puts it back.</summary>
    public abstract Action Capture();
}
