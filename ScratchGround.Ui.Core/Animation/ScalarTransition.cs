namespace ScratchGround;

/// <summary>A time-based scalar transition that can be retargeted without a positional jump.</summary>
/// <remarks>
/// Keep one per animated value across frames. Call <see cref="Retarget"/> when the destination changes and
/// <see cref="Advance"/> each frame, and redraw while it returns true. Times are seconds on any clock that only moves
/// forward, such as the frame time the host gives you.
/// </remarks>
/// <example>
/// <code>
/// readonly ScalarTransition opacity = new(0f, 0.2, Easing.OutCubic);
///
/// opacity.Retarget(1f, now);           // when the panel opens
/// bool more = opacity.Advance(now);    // each frame; draw with opacity.Value
/// </code>
/// </example>
public sealed class ScalarTransition
{
    private readonly double durationSeconds;
    private readonly Func<float, float> easing;
    private float from;
    private double startedAtSeconds;
    private double lastSampledAtSeconds;

    /// <summary>Creates a transition resting at <paramref name="initialValue"/>.</summary>
    /// <param name="initialValue">The starting value; must be finite.</param>
    /// <param name="durationSeconds">How long each retarget takes, in seconds; finite and above 0.</param>
    /// <param name="easing">Maps progress from 0 to 1 onto eased progress, such as <see cref="Easing.OutCubic"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="initialValue"/> is not finite, or <paramref name="durationSeconds"/> is not finite or not above 0.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="easing"/> is null.</exception>
    public ScalarTransition(float initialValue, double durationSeconds, Func<float, float> easing)
    {
        ValidateValue(initialValue, nameof(initialValue));
        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), durationSeconds,
                "Animation duration must be finite and positive.");
        }

        this.easing = easing ?? throw new ArgumentNullException(nameof(easing));
        this.durationSeconds = durationSeconds;
        Value = initialValue;
        Target = initialValue;
        from = initialValue;
    }

    /// <summary>The value at the last <see cref="Advance"/>.</summary>
    public float Value { get; private set; }

    /// <summary>The value the transition is heading for.</summary>
    public float Target { get; private set; }

    /// <summary>Whether <see cref="Value"/> has not yet reached <see cref="Target"/>.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Retargets from the value reached at <paramref name="nowSeconds"/>.</summary>
    /// <remarks>Retargeting to the current target does nothing, so it is safe to call every frame.</remarks>
    /// <param name="target">The new value to head for; must be finite.</param>
    /// <param name="nowSeconds">The current time in seconds; finite, 0 or more, and not earlier than the last sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="target"/> is not finite, or <paramref name="nowSeconds"/> is negative, not finite or earlier
    /// than the last sample while running.
    /// </exception>
    /// <exception cref="InvalidOperationException">The easing function returned a non-finite value.</exception>
    public void Retarget(float target, double nowSeconds)
    {
        ValidateValue(target, nameof(target));
        ValidateTime(nowSeconds);
        Advance(nowSeconds);

        if (target == Target)
        {
            return;
        }

        Target = target;
        from = Value;
        startedAtSeconds = nowSeconds;
        lastSampledAtSeconds = nowSeconds;
        IsRunning = Value != target;
    }

    /// <summary>Samples the transition at an elapsed time; returns true while another frame is needed.</summary>
    /// <param name="nowSeconds">The current time in seconds; finite, 0 or more, and not earlier than the last sample.</param>
    /// <returns>True while the transition is still running.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="nowSeconds"/> is negative or not finite, or earlier than the last sample while running.
    /// </exception>
    /// <exception cref="InvalidOperationException">The easing function returned a non-finite value.</exception>
    public bool Advance(double nowSeconds)
    {
        ValidateTime(nowSeconds);
        if (!IsRunning)
        {
            return false;
        }

        if (nowSeconds < lastSampledAtSeconds)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), nowSeconds,
                "Animation time must not move backwards while a transition is running.");
        }

        double elapsed = nowSeconds - startedAtSeconds;
        if (elapsed < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), nowSeconds,
                "Animation time must not move backwards.");
        }

        if (elapsed >= durationSeconds)
        {
            Value = Target;
            lastSampledAtSeconds = nowSeconds;
            IsRunning = false;
            return false;
        }

        float progress = (float)(elapsed / durationSeconds);
        float easedProgress = easing(progress);
        if (!float.IsFinite(easedProgress))
        {
            throw new InvalidOperationException("The easing function must return a finite value.");
        }

        float value = Easing.Lerp(from, Target, easedProgress);
        if (!float.IsFinite(value))
        {
            throw new InvalidOperationException("The easing function produced a non-finite transition value.");
        }

        Value = value;
        lastSampledAtSeconds = nowSeconds;
        return true;
    }

    /// <summary>Immediately sets both the current value and endpoint, returning whether state changed.</summary>
    /// <param name="value">The value to jump to; must be finite.</param>
    /// <returns>True when the value, target or running state changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite.</exception>
    public bool Snap(float value)
    {
        ValidateValue(value, nameof(value));
        bool changed = IsRunning || Value != value || Target != value;
        Value = value;
        Target = value;
        from = value;
        startedAtSeconds = 0;
        lastSampledAtSeconds = 0;
        IsRunning = false;
        return changed;
    }

    private static void ValidateValue(float value, string parameterName)
    {
        if (!float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(parameterName, value, "Transition values must be finite.");
        }
    }

    private static void ValidateTime(double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds) || nowSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds), nowSeconds,
                "Elapsed animation time must be finite and non-negative.");
        }
    }
}