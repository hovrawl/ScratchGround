namespace ScratchGround.Kit;

/// <summary>Where a window's surface is and how it looks at one moment of an animation, in DIPs.</summary>
/// <param name="OffsetX">Horizontal offset from rest.</param>
/// <param name="OffsetY">Vertical offset from rest; negative is up.</param>
/// <param name="ScaleX">Horizontal scale; 1 at rest.</param>
/// <param name="ScaleY">Vertical scale; 1 at rest.</param>
/// <param name="Opacity">Opacity from 0 to 1.</param>
public readonly record struct KitSurfacePose(float OffsetX, float OffsetY, float ScaleX, float ScaleY, float Opacity)
{
    /// <summary>At rest: no offset, full size, opaque.</summary>
    public static KitSurfacePose Rest => new(0, 0, 1, 1, 1);

    /// <summary>The pose <paramref name="amount"/> of the way from <paramref name="from"/> to <paramref name="to"/>.</summary>
    public static KitSurfacePose Lerp(KitSurfacePose from, KitSurfacePose to, float amount) => new(
        Easing.Lerp(from.OffsetX, to.OffsetX, amount),
        Easing.Lerp(from.OffsetY, to.OffsetY, amount),
        Easing.Lerp(from.ScaleX, to.ScaleX, amount),
        Easing.Lerp(from.ScaleY, to.ScaleY, amount),
        Easing.Lerp(from.Opacity, to.Opacity, amount));

    /// <summary>This pose as the host's surface presentation.</summary>
    public WindowsUiSurfacePresentation ToSurface(bool isVisible, bool acceptsInput) =>
        new(OffsetX, OffsetY, ScaleX, ScaleY, Opacity, isVisible, acceptsInput);

    /// <summary>The pose of a surface presentation.</summary>
    public static KitSurfacePose From(WindowsUiSurfacePresentation surface) =>
        new(surface.OffsetXDips, surface.OffsetYDips, surface.ScaleX, surface.ScaleY, surface.Opacity);
}

/// <summary>
/// The summon and dismiss animations the Dock, the Bar and the Emoter each built by hand: a pose function sampled into
/// the host's surface animation tracks.
/// </summary>
/// <remarks>Return these from <c>WindowsUiWindow.RequestSurfaceAnimation</c>.</remarks>
public static class KitSurfaceAnimations
{
    /// <summary>How many keyframes a second the sampled tracks get.</summary>
    public const int SamplesPerSecond = 240;

    /// <summary>How long <see cref="Summon"/> takes by default, in seconds.</summary>
    public const double SummonSeconds = 0.45;

    /// <summary>How long <see cref="Dismiss"/> takes by default, in seconds.</summary>
    public const double DismissSeconds = 0.22;

    /// <summary>A surface animation from a pose for each moment of it.</summary>
    /// <param name="startSeconds">When it starts, in host seconds (the time the host passed in).</param>
    /// <param name="durationSeconds">How long it lasts; above 0.</param>
    /// <param name="pose">The pose at a number of seconds into the animation.</param>
    /// <param name="startVisible">Whether the surface shows at the start.</param>
    /// <param name="endVisible">Whether it shows at the end.</param>
    /// <param name="endAcceptsInput">Whether it takes input once the animation ends.</param>
    public static WindowsUiSurfaceAnimation Sample(double startSeconds, double durationSeconds, Func<double, KitSurfacePose> pose,
        bool startVisible, bool endVisible, bool endAcceptsInput)
    {
        ArgumentNullException.ThrowIfNull(pose);
        if (!double.IsFinite(durationSeconds) || durationSeconds <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(durationSeconds), durationSeconds, "The duration must be finite and above 0.");
        }

        int count = Math.Max(2, (int)Math.Ceiling(durationSeconds * SamplesPerSecond));
        var poses = new KitSurfacePose[count + 1];
        var times = new double[count + 1];
        for (int index = 0; index <= count; index++)
        {
            times[index] = index == count ? durationSeconds : durationSeconds * index / count;
            poses[index] = pose(times[index]);
        }

        WindowsUiAnimationTrack Track(Func<KitSurfacePose, float> value)
        {
            var keyframes = new WindowsUiAnimationKeyframe[count + 1];
            for (int index = 0; index <= count; index++)
            {
                keyframes[index] = new WindowsUiAnimationKeyframe(times[index], value(poses[index]));
            }

            return new WindowsUiAnimationTrack(keyframes);
        }

        return new WindowsUiSurfaceAnimation(
            startSeconds,
            poses[0].ToSurface(startVisible, acceptsInput: false),
            poses[count].ToSurface(endVisible, endAcceptsInput),
            Track(p => p.OffsetX),
            Track(p => p.OffsetY),
            Track(p => p.ScaleX),
            Track(p => p.ScaleY),
            Track(p => p.Opacity));
    }

    /// <summary>Drops the surface into place and fades it in, as the Dock's summon does: it starts
    /// <paramref name="travelDips"/> above rest at 94 by 96 percent and settles with an out-cubic ease, fading in over
    /// the first third.</summary>
    public static WindowsUiSurfaceAnimation Summon(double startSeconds, float travelDips = 48, double durationSeconds = SummonSeconds) =>
        Sample(startSeconds, durationSeconds, elapsed =>
        {
            float progress = Easing.Clamp01((float)(elapsed / durationSeconds));
            float settle = Easing.OutCubic(progress);
            return new KitSurfacePose(0, -travelDips * (1 - settle), Easing.Lerp(0.94f, 1, settle), Easing.Lerp(0.96f, 1, settle),
                Easing.OutCubic(Easing.Clamp01(progress / 0.35f)));
        }, startVisible: false, endVisible: true, endAcceptsInput: true);

    /// <summary>Lifts the surface a little, shrinks it and fades it out, ending hidden.</summary>
    public static WindowsUiSurfaceAnimation Dismiss(double startSeconds, float travelDips = 48, double durationSeconds = DismissSeconds) =>
        Sample(startSeconds, durationSeconds, elapsed =>
        {
            float progress = Easing.Clamp01((float)(elapsed / durationSeconds));
            return new KitSurfacePose(0, -travelDips * 0.4f * Easing.InCubic(progress), Easing.Lerp(1, 0.96f, Easing.OutCubic(progress)),
                Easing.Lerp(1, 0.94f, Easing.InCubic(progress)), 1 - Easing.OutCubic(progress));
        }, startVisible: true, endVisible: false, endAcceptsInput: false);

    /// <summary>Eases from wherever an interrupted animation left the surface back to rest.</summary>
    public static WindowsUiSurfaceAnimation Recover(double startSeconds, WindowsUiSurfacePresentation current, double durationSeconds = 0.18)
    {
        KitSurfacePose from = KitSurfacePose.From(current);
        return Sample(startSeconds, durationSeconds,
            elapsed => KitSurfacePose.Lerp(from, KitSurfacePose.Rest, Easing.OutCubic(Easing.Clamp01((float)(elapsed / durationSeconds)))),
            startVisible: true, endVisible: true, endAcceptsInput: true);
    }
}
