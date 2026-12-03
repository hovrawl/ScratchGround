namespace ScratchGround;

/// <summary>A point on a time-based scalar animation track.</summary>
public readonly record struct WindowsUiAnimationKeyframe(double TimeSeconds, float Value);

/// <summary>A copied, piecewise-linear scalar track suitable for managed sampling and native composition playback.</summary>
public sealed class WindowsUiAnimationTrack
{
    private readonly IReadOnlyList<WindowsUiAnimationKeyframe> keyframes;

    public WindowsUiAnimationTrack(IEnumerable<WindowsUiAnimationKeyframe> keyframes)
    {
        ArgumentNullException.ThrowIfNull(keyframes);
        WindowsUiAnimationKeyframe[] copy = keyframes.ToArray();
        if (copy.Length < 2)
        {
            throw new ArgumentException("An animation track requires at least a start and end keyframe.", nameof(keyframes));
        }

        if (copy[0].TimeSeconds != 0)
        {
            throw new ArgumentException("An animation track must begin at time zero.", nameof(keyframes));
        }

        for (int index = 0; index < copy.Length; index++)
        {
            WindowsUiAnimationKeyframe keyframe = copy[index];
            if (!double.IsFinite(keyframe.TimeSeconds) || !float.IsFinite(keyframe.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(keyframes), "Animation keyframes must be finite.");
            }

            if (index > 0 && keyframe.TimeSeconds <= copy[index - 1].TimeSeconds)
            {
                throw new ArgumentException("Animation keyframe times must be strictly increasing.", nameof(keyframes));
            }
        }

        this.keyframes = Array.AsReadOnly(copy);
        DurationSeconds = copy[^1].TimeSeconds;
    }

    public IReadOnlyList<WindowsUiAnimationKeyframe> Keyframes => keyframes;

    public double DurationSeconds { get; }

    public float Evaluate(double elapsedSeconds)
    {
        if (!double.IsFinite(elapsedSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        }

        if (elapsedSeconds <= 0)
        {
            return keyframes[0].Value;
        }

        if (elapsedSeconds >= DurationSeconds)
        {
            return keyframes[^1].Value;
        }

        int upper = 1;
        while (keyframes[upper].TimeSeconds < elapsedSeconds)
        {
            upper++;
        }

        WindowsUiAnimationKeyframe from = keyframes[upper - 1];
        WindowsUiAnimationKeyframe to = keyframes[upper];
        double progress = (elapsedSeconds - from.TimeSeconds) / (to.TimeSeconds - from.TimeSeconds);
        return (float)(from.Value + (to.Value - from.Value) * progress);
    }
}

/// <summary>
/// A synchronized set of surface-property tracks. The same start time and piecewise-linear samples can be
/// evaluated by managed code for interruption and uploaded to DirectComposition for compositor-paced playback.
/// </summary>
public sealed class WindowsUiSurfaceAnimation
{
    public WindowsUiSurfaceAnimation(
        double startTimeSeconds,
        WindowsUiSurfacePresentation startPresentation,
        WindowsUiSurfacePresentation endPresentation,
        WindowsUiAnimationTrack offsetX,
        WindowsUiAnimationTrack offsetY,
        WindowsUiAnimationTrack scaleX,
        WindowsUiAnimationTrack scaleY,
        WindowsUiAnimationTrack opacity)
    {
        if (!double.IsFinite(startTimeSeconds) || startTimeSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(startTimeSeconds));
        }

        ArgumentNullException.ThrowIfNull(offsetX);
        ArgumentNullException.ThrowIfNull(offsetY);
        ArgumentNullException.ThrowIfNull(scaleX);
        ArgumentNullException.ThrowIfNull(scaleY);
        ArgumentNullException.ThrowIfNull(opacity);

        double duration = offsetX.DurationSeconds;
        if (offsetY.DurationSeconds != duration || scaleX.DurationSeconds != duration ||
            scaleY.DurationSeconds != duration || opacity.DurationSeconds != duration)
        {
            throw new ArgumentException("All surface animation tracks must have the same duration.");
        }

        if (!Matches(offsetX, startPresentation.OffsetXDips, endPresentation.OffsetXDips) ||
            !Matches(offsetY, startPresentation.OffsetYDips, endPresentation.OffsetYDips) ||
            !Matches(scaleX, startPresentation.ScaleX, endPresentation.ScaleX) ||
            !Matches(scaleY, startPresentation.ScaleY, endPresentation.ScaleY) ||
            !Matches(opacity, startPresentation.Opacity, endPresentation.Opacity))
        {
            throw new ArgumentException("Surface animation tracks must match their presentation endpoints.");
        }

        StartTimeSeconds = startTimeSeconds;
        StartPresentation = startPresentation;
        EndPresentation = endPresentation;
        OffsetX = offsetX;
        OffsetY = offsetY;
        ScaleX = scaleX;
        ScaleY = scaleY;
        Opacity = opacity;
        DurationSeconds = duration;
    }

    public double StartTimeSeconds { get; }
    public double DurationSeconds { get; }
    public double EndTimeSeconds => StartTimeSeconds + DurationSeconds;
    public WindowsUiSurfacePresentation StartPresentation { get; }
    public WindowsUiSurfacePresentation EndPresentation { get; }
    public WindowsUiAnimationTrack OffsetX { get; }
    public WindowsUiAnimationTrack OffsetY { get; }
    public WindowsUiAnimationTrack ScaleX { get; }
    public WindowsUiAnimationTrack ScaleY { get; }
    public WindowsUiAnimationTrack Opacity { get; }

    public WindowsUiSurfacePresentation Evaluate(double timeSeconds)
    {
        if (!double.IsFinite(timeSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(timeSeconds));
        }

        double elapsed = timeSeconds - StartTimeSeconds;
        if (elapsed >= DurationSeconds)
        {
            return EndPresentation;
        }

        bool visible = StartPresentation.IsVisible || EndPresentation.IsVisible;
        return new WindowsUiSurfacePresentation(
            OffsetX.Evaluate(elapsed),
            OffsetY.Evaluate(elapsed),
            ScaleX.Evaluate(elapsed),
            ScaleY.Evaluate(elapsed),
            Opacity.Evaluate(elapsed),
            visible,
            acceptsInput: false);
    }

    private static bool Matches(WindowsUiAnimationTrack track, float start, float end) =>
        track.Keyframes[0].Value == start && track.Keyframes[^1].Value == end;
}
