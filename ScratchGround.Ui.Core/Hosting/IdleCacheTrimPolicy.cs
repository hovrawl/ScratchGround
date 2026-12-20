namespace ScratchGround;

/// <summary>Memory-reclaim stage for a hidden or minimized window.</summary>
public enum CacheTrimStage : byte
{
    /// <summary>Window is active or was hidden too recently to trim.</summary>
    Active = 0,

    /// <summary>Release transient GPU/path caches and trim DirectWrite layout cache to a small working set.</summary>
    Shallow = 1,

    /// <summary>Window has remained hidden long enough to drop all retained rendering/text caches.</summary>
    Deep = 2
}

/// <summary>
/// Pure stage machine deciding when a hidden or minimized window should trim retained rendering and text caches.
/// </summary>
public struct IdleCacheTrimPolicy
{
    /// <summary>Default hidden duration in seconds before entering <see cref="CacheTrimStage.Shallow"/>.</summary>
    public const double DefaultShallowDelaySeconds = 2.0;

    /// <summary>Default hidden duration in seconds before entering <see cref="CacheTrimStage.Deep"/>.</summary>
    public const double DefaultDeepDelaySeconds = 300.0;

    private readonly double shallowDelaySeconds;
    private readonly double deepDelaySeconds;
    private bool hidden;
    private double hiddenSinceSeconds;

    /// <summary>Creates a trim policy with the requested hidden delays before shallow and deep cache trims.</summary>
    public IdleCacheTrimPolicy(
        double shallowDelaySeconds = DefaultShallowDelaySeconds,
        double deepDelaySeconds = DefaultDeepDelaySeconds)
    {
        if (!double.IsFinite(shallowDelaySeconds) || shallowDelaySeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(shallowDelaySeconds), "Delay must be finite and non-negative.");
        }

        if (!double.IsFinite(deepDelaySeconds) || deepDelaySeconds < shallowDelaySeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(deepDelaySeconds),
                "Deep delay must be finite and greater than or equal to shallow delay.");
        }

        this.shallowDelaySeconds = shallowDelaySeconds;
        this.deepDelaySeconds = deepDelaySeconds;
    }

    /// <summary>The current trim stage of the policy.</summary>
    public CacheTrimStage Stage { get; private set; }

    /// <summary>
    /// Advances the policy for the current visibility state and monotonic timestamp.
    /// Returns the new stage only when a transition occurred; otherwise returns null.
    /// </summary>
    public CacheTrimStage? Advance(bool isHidden, double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), "Timestamp must be finite.");
        }

        CacheTrimStage previous = Stage;
        if (!isHidden)
        {
            hidden = false;
            Stage = CacheTrimStage.Active;
            return Stage != previous ? Stage : null;
        }

        if (!hidden)
        {
            hidden = true;
            hiddenSinceSeconds = nowSeconds;
        }

        double elapsed = Math.Max(0, nowSeconds - hiddenSinceSeconds);
        CacheTrimStage reached = elapsed >= deepDelaySeconds
            ? CacheTrimStage.Deep
            : elapsed >= shallowDelaySeconds
                ? CacheTrimStage.Shallow
                : CacheTrimStage.Active;

        if (reached > Stage)
        {
            Stage = reached;
            return Stage;
        }

        return null;
    }

    /// <summary>
    /// Returns the remaining seconds until the next hidden trim stage, or null when visible or already at
    /// <see cref="CacheTrimStage.Deep"/>.
    /// </summary>
    public double? NextDelaySeconds(double nowSeconds)
    {
        if (!hidden || Stage == CacheTrimStage.Deep)
        {
            return null;
        }

        double targetSeconds = Stage == CacheTrimStage.Active ? shallowDelaySeconds : deepDelaySeconds;
        double elapsed = Math.Max(0, nowSeconds - hiddenSinceSeconds);
        return Math.Max(0, targetSeconds - elapsed);
    }
}
