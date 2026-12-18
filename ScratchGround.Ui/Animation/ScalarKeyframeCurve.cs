namespace ScratchGround;

/// <summary>A normalized curve endpoint and the easing used to approach it.</summary>
/// <param name="Progress">Where the keyframe sits, above 0 and up to 1; each keyframe must be later than the one before.</param>
/// <param name="Value">The curve's value at <paramref name="Progress"/>; must be finite.</param>
/// <param name="Easing">Eases the segment from the previous keyframe (or the initial value) to this one.</param>
public readonly record struct ScalarKeyframe(float Progress, float Value, Func<float, float> Easing);

/// <summary>An immutable, stateless piecewise scalar curve.</summary>
/// <remarks>
/// Easing callbacks should be pure and deterministic. Sample it with progress you compute yourself, for example
/// elapsed time divided by duration.
/// </remarks>
public sealed class ScalarKeyframeCurve
{
    private readonly ScalarKeyframe[] keyframes;

    /// <summary>Creates a curve that starts at <paramref name="initialValue"/> and passes through the keyframes.</summary>
    /// <param name="initialValue">The value at progress 0; must be finite.</param>
    /// <param name="keyframes">
    /// At least one keyframe, in increasing progress order, each with a finite value and an easing, the last at
    /// progress 1. The keyframes are copied.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="initialValue"/> or a keyframe value is not finite, or a keyframe's progress is not above 0 and
    /// at most 1.
    /// </exception>
    /// <exception cref="ArgumentNullException"><paramref name="keyframes"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are no keyframes, progress does not increase, a keyframe has no easing, or the last keyframe is not at
    /// progress 1.
    /// </exception>
    public ScalarKeyframeCurve(float initialValue, IReadOnlyList<ScalarKeyframe> keyframes)
    {
        if (!float.IsFinite(initialValue))
        {
            throw new ArgumentOutOfRangeException(nameof(initialValue), initialValue,
                "Curve values must be finite.");
        }

        ArgumentNullException.ThrowIfNull(keyframes);
        if (keyframes.Count == 0)
        {
            throw new ArgumentException("A curve must contain at least one keyframe.", nameof(keyframes));
        }

        InitialValue = initialValue;
        this.keyframes = new ScalarKeyframe[keyframes.Count];
        float previousProgress = 0;
        for (int i = 0; i < keyframes.Count; i++)
        {
            ScalarKeyframe keyframe = keyframes[i];
            if (!float.IsFinite(keyframe.Progress) || keyframe.Progress <= 0 || keyframe.Progress > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(keyframes), keyframe.Progress,
                    "Keyframe progress must be finite and in (0, 1].");
            }

            if (keyframe.Progress <= previousProgress)
            {
                throw new ArgumentException("Keyframe progress values must be strictly increasing.",
                    nameof(keyframes));
            }

            if (!float.IsFinite(keyframe.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(keyframes), keyframe.Value,
                    "Keyframe values must be finite.");
            }

            if (keyframe.Easing is null)
            {
                throw new ArgumentException("Every keyframe must provide an easing function.", nameof(keyframes));
            }

            this.keyframes[i] = keyframe;
            previousProgress = keyframe.Progress;
        }

        if (previousProgress != 1)
        {
            throw new ArgumentException("The final keyframe must end at progress 1.", nameof(keyframes));
        }
    }

    /// <summary>The value at progress 0.</summary>
    public float InitialValue { get; }

    /// <summary>Evaluates the curve; finite progress outside [0, 1] clamps to its endpoint values.</summary>
    /// <param name="progress">Where to sample, usually from 0 to 1.</param>
    /// <returns>The curve's value at <paramref name="progress"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="progress"/> is not finite.</exception>
    /// <exception cref="InvalidOperationException">An easing function returned a non-finite value.</exception>
    public float Evaluate(float progress)
    {
        if (!float.IsFinite(progress))
        {
            throw new ArgumentOutOfRangeException(nameof(progress), progress, "Progress must be finite.");
        }

        if (progress <= 0)
        {
            return InitialValue;
        }

        if (progress >= 1)
        {
            return keyframes[^1].Value;
        }

        float fromProgress = 0;
        float fromValue = InitialValue;
        foreach (ScalarKeyframe keyframe in keyframes)
        {
            if (progress == keyframe.Progress)
            {
                return keyframe.Value;
            }

            if (progress < keyframe.Progress)
            {
                float segmentProgress = (progress - fromProgress) / (keyframe.Progress - fromProgress);
                float easedProgress = keyframe.Easing(segmentProgress);
                if (!float.IsFinite(easedProgress))
                {
                    throw new InvalidOperationException("The easing function must return a finite value.");
                }

                float value = Easing.Lerp(fromValue, keyframe.Value, easedProgress);
                if (!float.IsFinite(value))
                {
                    throw new InvalidOperationException("The easing function produced a non-finite curve value.");
                }

                return value;
            }

            fromProgress = keyframe.Progress;
            fromValue = keyframe.Value;
        }

        return keyframes[^1].Value;
    }
}