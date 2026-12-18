namespace ScratchGround;

/// <summary>One point on a <see cref="WindowsUiAnimationTrack"/>.</summary>
/// <param name="TimeSeconds">Seconds from the start of the animation; finite. The first keyframe of a track must be
/// at 0 and each later one strictly after the one before.</param>
/// <param name="Value">The value at that time; finite. Its unit is the property's: logical units (DIPs) for
/// offsets, a factor for scale (above 0), 0 to 1 for opacity.</param>
public readonly record struct WindowsUiAnimationKeyframe(double TimeSeconds, float Value);

/// <summary>One animated value over time, as keyframes joined by straight lines.</summary>
/// <remarks>
/// For easing, add more keyframes along the curve (for example by sampling a <see cref="ScalarKeyframeCurve"/> or an
/// easing function); the compositor plays the straight segments between them. The track is immutable and copies its
/// keyframes.
/// </remarks>
public sealed class WindowsUiAnimationTrack
{
    private readonly IReadOnlyList<WindowsUiAnimationKeyframe> keyframes;

    /// <summary>Creates a track from keyframes in time order.</summary>
    /// <param name="keyframes">At least two keyframes: the first at time 0, times strictly increasing, all times and
    /// values finite. The last keyframe's time is the track's duration.</param>
    /// <exception cref="ArgumentNullException"><paramref name="keyframes"/> is null.</exception>
    /// <exception cref="ArgumentException">There are fewer than two keyframes, the first is not at time 0, or the
    /// times are not strictly increasing.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A keyframe time or value is not finite.</exception>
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

    /// <summary>The keyframes in time order.</summary>
    public IReadOnlyList<WindowsUiAnimationKeyframe> Keyframes => keyframes;

    /// <summary>The time of the last keyframe, in seconds.</summary>
    public double DurationSeconds { get; }

    /// <summary>Returns the value at a time, interpolating linearly between keyframes.</summary>
    /// <param name="elapsedSeconds">Seconds from the start of the track. Times before 0 give the first value; times
    /// past <see cref="DurationSeconds"/> give the last.</param>
    /// <returns>The value at that time.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="elapsedSeconds"/> is not finite.</exception>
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
/// An animation of the whole window surface (offset, scale and opacity) from one
/// <see cref="WindowsUiSurfacePresentation"/> to another, played by the compositor without redrawing the frame.
/// </summary>
/// <remarks>
/// Return one from <see cref="WindowsUiWindow.RequestSurfaceAnimation"/>; the host plays it on the compositor clock and
/// calls <see cref="WindowsUiWindow.CompleteSurfaceAnimation"/> when it ends. The window takes no input while it
/// plays, and stays visible if either end is visible. To interrupt one smoothly, start the next from
/// <see cref="Evaluate"/> at the current time. Use <see cref="WindowsUiHostOptions.PresentationPaddingDips"/> to keep
/// slides and scale-ups from being clipped at the window's edge.
/// </remarks>
public sealed class WindowsUiSurfaceAnimation
{
    /// <summary>Creates a surface animation. Every track must have the same duration and start and end on the
    /// matching values of <paramref name="startPresentation"/> and <paramref name="endPresentation"/>.</summary>
    /// <param name="startTimeSeconds">When the animation starts, in host seconds (the time passed to
    /// <see cref="WindowsUiWindow.RequestSurfaceAnimation"/>); finite and 0 or more. Pass that time to start
    /// now.</param>
    /// <param name="startPresentation">The presentation at the start.</param>
    /// <param name="endPresentation">The presentation at the end, kept once the animation finishes.</param>
    /// <param name="offsetX">Horizontal offset in logical units (DIPs) over time.</param>
    /// <param name="offsetY">Vertical offset in logical units (DIPs) over time.</param>
    /// <param name="scaleX">Horizontal scale over time.</param>
    /// <param name="scaleY">Vertical scale over time.</param>
    /// <param name="opacity">Opacity over time, 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="startTimeSeconds"/> is negative or not
    /// finite.</exception>
    /// <exception cref="ArgumentNullException">A track is null.</exception>
    /// <exception cref="ArgumentException">The tracks have different durations, or a track's first or last value
    /// doesn't equal the matching value of <paramref name="startPresentation"/> or
    /// <paramref name="endPresentation"/>.</exception>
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

    /// <summary>When the animation starts, in host seconds.</summary>
    public double StartTimeSeconds { get; }

    /// <summary>How long the animation runs, in seconds (the tracks' shared duration).</summary>
    public double DurationSeconds { get; }

    /// <summary>When the animation ends, in host seconds.</summary>
    public double EndTimeSeconds => StartTimeSeconds + DurationSeconds;

    /// <summary>The presentation at the start.</summary>
    public WindowsUiSurfacePresentation StartPresentation { get; }

    /// <summary>The presentation at the end, kept once the animation finishes.</summary>
    public WindowsUiSurfacePresentation EndPresentation { get; }

    /// <summary>Horizontal offset in logical units (DIPs) over time.</summary>
    public WindowsUiAnimationTrack OffsetX { get; }

    /// <summary>Vertical offset in logical units (DIPs) over time.</summary>
    public WindowsUiAnimationTrack OffsetY { get; }

    /// <summary>Horizontal scale over time.</summary>
    public WindowsUiAnimationTrack ScaleX { get; }

    /// <summary>Vertical scale over time.</summary>
    public WindowsUiAnimationTrack ScaleY { get; }

    /// <summary>Opacity over time.</summary>
    public WindowsUiAnimationTrack Opacity { get; }

    /// <summary>Returns the presentation at a host time, for example to start a new animation from where this one
    /// is.</summary>
    /// <param name="timeSeconds">Host seconds. Times before <see cref="StartTimeSeconds"/> give the start values;
    /// times at or past <see cref="EndTimeSeconds"/> give <see cref="EndPresentation"/>.</param>
    /// <returns>The presentation at that time. Before the end it never accepts input, and it is visible if either
    /// end is visible.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeSeconds"/> is not finite.</exception>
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
