namespace ScratchGround.Emoter.Ui;

internal sealed class EmoterVisibility
{
    internal const double SummonDurationSeconds = 0.13;
    private const float SummonOffsetYDips = 10f;
    private const float SummonStartScale = 0.94f;
    private const float SummonFadeFraction = 0.65f;
    private const int SamplesPerSecond = 240;

    internal static readonly WindowsUiSurfacePresentation HiddenPresentation =
        new(0, SummonOffsetYDips, SummonStartScale, SummonStartScale, 0, isVisible: false, acceptsInput: false);

    private bool targetVisible;
    private bool pendingSummon;
    private WindowsUiSurfacePresentation settledPresentation = HiddenPresentation;
    private WindowsUiSurfaceAnimation? activeAnimation;

    internal bool TargetVisible => targetVisible;

    internal bool IsAnimating => activeAnimation is not null;

    internal bool IsVisible => targetVisible || activeAnimation is not null;

    internal WindowsUiSurfacePresentation CurrentPresentation
    {
        get
        {
            if (activeAnimation is { } animation)
            {
                WindowsUiSurfacePresentation start = animation.StartPresentation;
                return new WindowsUiSurfacePresentation(
                    start.OffsetXDips,
                    start.OffsetYDips,
                    start.ScaleX,
                    start.ScaleY,
                    start.Opacity,
                    isVisible: true,
                    acceptsInput: false);
            }

            return settledPresentation;
        }
    }

    internal void RequestSummon()
    {
        targetVisible = true;
        pendingSummon = true;
        activeAnimation = null;
        settledPresentation = HiddenPresentation;
    }

    internal void DismissImmediate()
    {
        targetVisible = false;
        pendingSummon = false;
        activeAnimation = null;
        settledPresentation = HiddenPresentation;
    }

    internal WindowsUiSurfaceAnimation? TakePendingAnimation(double nowSeconds)
    {
        if (!pendingSummon || !targetVisible)
        {
            return null;
        }

        pendingSummon = false;
        activeAnimation = CreateSummonAnimation(nowSeconds);
        return activeAnimation;
    }

    internal void CompleteAnimation(double nowSeconds)
    {
        if (activeAnimation is not { } animation)
        {
            return;
        }

        if (nowSeconds < animation.EndTimeSeconds)
        {
            return;
        }

        settledPresentation = animation.EndPresentation;
        activeAnimation = null;
    }

    private static WindowsUiSurfaceAnimation CreateSummonAnimation(double startTimeSeconds)
    {
        int sampleCount = Math.Max(2, (int)Math.Ceiling(SummonDurationSeconds * SamplesPerSecond));
        var offsetX = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var offsetY = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var scaleX = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var scaleY = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var opacity = new WindowsUiAnimationKeyframe[sampleCount + 1];

        for (int index = 0; index <= sampleCount; index++)
        {
            double elapsed = index == sampleCount
                ? SummonDurationSeconds
                : SummonDurationSeconds * index / sampleCount;
            float progress = Easing.Clamp01((float)(elapsed / SummonDurationSeconds));
            float eased = Easing.OutCubic(progress);
            float fade = Easing.OutCubic(Easing.Clamp01(progress / SummonFadeFraction));

            float y = Easing.Lerp(SummonOffsetYDips, 0f, eased);
            float scale = Easing.Lerp(SummonStartScale, 1f, eased);
            float alpha = index == 0 ? 0f : index == sampleCount ? 1f : fade;

            offsetX[index] = new WindowsUiAnimationKeyframe(elapsed, 0f);
            offsetY[index] = new WindowsUiAnimationKeyframe(elapsed, y);
            scaleX[index] = new WindowsUiAnimationKeyframe(elapsed, scale);
            scaleY[index] = new WindowsUiAnimationKeyframe(elapsed, scale);
            opacity[index] = new WindowsUiAnimationKeyframe(elapsed, alpha);
        }

        return new WindowsUiSurfaceAnimation(
            startTimeSeconds,
            HiddenPresentation,
            WindowsUiSurfacePresentation.VisibleRest,
            new WindowsUiAnimationTrack(offsetX),
            new WindowsUiAnimationTrack(offsetY),
            new WindowsUiAnimationTrack(scaleX),
            new WindowsUiAnimationTrack(scaleY),
            new WindowsUiAnimationTrack(opacity));
    }
}
