// The Designer's own copy of the Windows host's surface animation types (WindowsUiSurfaceAnimation and friends), so
// the preview samples surface animations in the platform-neutral engine. Generated code still targets the Windows
// types; the desktop Designer converts a sample back with DesignerWindow when it needs to. Keep the maths in step
// with ScratchGround.Ui/Windows/WindowsUiSurfaceAnimation.cs and WindowsUiPresentation.cs.
﻿namespace ScratchGround.Designer.Runtime;

public readonly record struct PreviewAnimationKeyframe(double TimeSeconds, float Value);

public sealed class PreviewAnimationTrack
{
    private readonly IReadOnlyList<PreviewAnimationKeyframe> keyframes;

    public PreviewAnimationTrack(IEnumerable<PreviewAnimationKeyframe> keyframes)
    {
        ArgumentNullException.ThrowIfNull(keyframes);
        PreviewAnimationKeyframe[] copy = keyframes.ToArray();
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
            PreviewAnimationKeyframe keyframe = copy[index];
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

    public IReadOnlyList<PreviewAnimationKeyframe> Keyframes => keyframes;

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

        PreviewAnimationKeyframe from = keyframes[upper - 1];
        PreviewAnimationKeyframe to = keyframes[upper];
        double progress = (elapsedSeconds - from.TimeSeconds) / (to.TimeSeconds - from.TimeSeconds);
        return (float)(from.Value + (to.Value - from.Value) * progress);
    }
}

public sealed class PreviewSurfaceAnimation
{
    public PreviewSurfaceAnimation(
        double startTimeSeconds,
        PreviewSurfacePresentation startPresentation,
        PreviewSurfacePresentation endPresentation,
        PreviewAnimationTrack offsetX,
        PreviewAnimationTrack offsetY,
        PreviewAnimationTrack scaleX,
        PreviewAnimationTrack scaleY,
        PreviewAnimationTrack opacity)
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

    public PreviewSurfacePresentation StartPresentation { get; }

    public PreviewSurfacePresentation EndPresentation { get; }

    public PreviewAnimationTrack OffsetX { get; }

    public PreviewAnimationTrack OffsetY { get; }

    public PreviewAnimationTrack ScaleX { get; }

    public PreviewAnimationTrack ScaleY { get; }

    public PreviewAnimationTrack Opacity { get; }

    public PreviewSurfacePresentation Evaluate(double timeSeconds)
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
        return new PreviewSurfacePresentation(
            OffsetX.Evaluate(elapsed),
            OffsetY.Evaluate(elapsed),
            ScaleX.Evaluate(elapsed),
            ScaleY.Evaluate(elapsed),
            Opacity.Evaluate(elapsed),
            visible,
            acceptsInput: false);
    }

    private static bool Matches(PreviewAnimationTrack track, float start, float end) =>
        track.Keyframes[0].Value == start && track.Keyframes[^1].Value == end;
}
public sealed record PreviewSurfacePresentation
{
    public PreviewSurfacePresentation(
        float offsetXDips,
        float offsetYDips,
        float scale,
        float opacity,
        bool isVisible,
        bool acceptsInput)
        : this(offsetXDips, offsetYDips, scale, scale, opacity, isVisible, acceptsInput)
    {
    }

    public PreviewSurfacePresentation(
        float offsetXDips,
        float offsetYDips,
        float scaleX,
        float scaleY,
        float opacity,
        bool isVisible,
        bool acceptsInput)
    {
        if (!float.IsFinite(offsetXDips))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetXDips));
        }

        if (!float.IsFinite(offsetYDips))
        {
            throw new ArgumentOutOfRangeException(nameof(offsetYDips));
        }

        if (!float.IsFinite(scaleX) || scaleX <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleX), "Surface scale must be finite and positive.");
        }

        if (!float.IsFinite(scaleY) || scaleY <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scaleY), "Surface scale must be finite and positive.");
        }

        if (!float.IsFinite(opacity) || opacity is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(opacity), "Surface opacity must be between zero and one.");
        }

        if (acceptsInput && !isVisible)
        {
            throw new ArgumentException("A hidden surface cannot accept input.", nameof(acceptsInput));
        }

        OffsetXDips = offsetXDips;
        OffsetYDips = offsetYDips;
        ScaleX = scaleX;
        ScaleY = scaleY;
        Opacity = opacity;
        IsVisible = isVisible;
        AcceptsInput = acceptsInput;
    }

    public float OffsetXDips { get; }

    public float OffsetYDips { get; }

    public float Scale => ScaleX;

    public float ScaleX { get; }

    public float ScaleY { get; }

    public float Opacity { get; }

    public bool IsVisible { get; }

    public bool AcceptsInput { get; }

    public static PreviewSurfacePresentation VisibleRest { get; } = new(0, 0, 1, 1, true, true);
}
