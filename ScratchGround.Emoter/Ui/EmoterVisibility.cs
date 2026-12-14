namespace ScratchGround.Emoter.Ui;

internal sealed class EmoterVisibility
{
    private enum PendingTransition
    {
        None,
        Summon,
        Dismiss
    }

    internal const double SummonDurationSeconds = 0.13;
    internal const double DismissDurationSeconds = 0.11;
    private const float SummonOffsetYDips = 10f;
    private const float SummonStartScale = 0.94f;
    private const float SummonFadeFraction = 0.65f;
    private const int SamplesPerSecond = 240;

    internal static readonly WindowsUiSurfacePresentation HiddenPresentation =
        new(0, SummonOffsetYDips, SummonStartScale, SummonStartScale, 0, isVisible: false, acceptsInput: false);

    private bool targetVisible;
    private PendingTransition pendingTransition;
    private WindowsUiSurfacePresentation settledPresentation = HiddenPresentation;
    private WindowsUiSurfaceAnimation? activeAnimation;

    internal bool TargetVisible => targetVisible;

    internal bool IsAnimating => activeAnimation is not null;

    internal bool IsVisible => targetVisible || activeAnimation is not null || pendingTransition != PendingTransition.None;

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

            if (pendingTransition == PendingTransition.Dismiss)
            {
                return new WindowsUiSurfacePresentation(
                    settledPresentation.OffsetXDips,
                    settledPresentation.OffsetYDips,
                    settledPresentation.ScaleX,
                    settledPresentation.ScaleY,
                    settledPresentation.Opacity,
                    isVisible: true,
                    acceptsInput: false);
            }

            return settledPresentation;
        }
    }

    internal void RequestSummon()
    {
        targetVisible = true;
        pendingTransition = PendingTransition.Summon;
        if (activeAnimation is null)
        {
            settledPresentation = HiddenPresentation;
        }
    }

    internal void RequestDismiss()
    {
        if (!IsVisible)
        {
            return;
        }

        if (!targetVisible && (activeAnimation is not null || pendingTransition == PendingTransition.Dismiss))
        {
            return;
        }

        targetVisible = false;
        pendingTransition = PendingTransition.Dismiss;
    }

    internal void DismissImmediate()
    {
        targetVisible = false;
        pendingTransition = PendingTransition.None;
        activeAnimation = null;
        settledPresentation = HiddenPresentation;
    }

    internal WindowsUiSurfaceAnimation? TakePendingAnimation(double nowSeconds)
    {
        PendingTransition transition = pendingTransition;
        if (transition == PendingTransition.None)
        {
            return null;
        }

        pendingTransition = PendingTransition.None;

        if (transition == PendingTransition.Summon)
        {
            WindowsUiSurfacePresentation start = activeAnimation is { } previous && nowSeconds < previous.EndTimeSeconds
                ? WithVisibleNonInteractive(previous.Evaluate(nowSeconds))
                : HiddenPresentation;
            activeAnimation = CreateSummonAnimation(nowSeconds, start);
            return activeAnimation;
        }

        WindowsUiSurfacePresentation dismissStart = activeAnimation is { } active && nowSeconds < active.EndTimeSeconds
            ? WithVisibleNonInteractive(active.Evaluate(nowSeconds))
            : WithVisibleNonInteractive(settledPresentation);
        activeAnimation = CreateDismissAnimation(nowSeconds, dismissStart);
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

    private static WindowsUiSurfacePresentation WithVisibleNonInteractive(WindowsUiSurfacePresentation presentation) =>
        new(
            presentation.OffsetXDips,
            presentation.OffsetYDips,
            presentation.ScaleX,
            presentation.ScaleY,
            presentation.Opacity,
            isVisible: true,
            acceptsInput: false);

    private static WindowsUiSurfaceAnimation CreateSummonAnimation(
        double startTimeSeconds,
        WindowsUiSurfacePresentation start)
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

            float x = Easing.Lerp(start.OffsetXDips, 0f, eased);
            float y = Easing.Lerp(start.OffsetYDips, 0f, eased);
            float sx = Easing.Lerp(start.ScaleX, 1f, eased);
            float sy = Easing.Lerp(start.ScaleY, 1f, eased);
            float alpha = index == 0
                ? start.Opacity
                : index == sampleCount
                    ? 1f
                    : Easing.Lerp(start.Opacity, 1f, fade);

            offsetX[index] = new WindowsUiAnimationKeyframe(elapsed, x);
            offsetY[index] = new WindowsUiAnimationKeyframe(elapsed, y);
            scaleX[index] = new WindowsUiAnimationKeyframe(elapsed, sx);
            scaleY[index] = new WindowsUiAnimationKeyframe(elapsed, sy);
            opacity[index] = new WindowsUiAnimationKeyframe(elapsed, alpha);
        }

        return new WindowsUiSurfaceAnimation(
            startTimeSeconds,
            start,
            WindowsUiSurfacePresentation.VisibleRest,
            new WindowsUiAnimationTrack(offsetX),
            new WindowsUiAnimationTrack(offsetY),
            new WindowsUiAnimationTrack(scaleX),
            new WindowsUiAnimationTrack(scaleY),
            new WindowsUiAnimationTrack(opacity));
    }

    private static WindowsUiSurfaceAnimation CreateDismissAnimation(
        double startTimeSeconds,
        WindowsUiSurfacePresentation start)
    {
        int sampleCount = Math.Max(2, (int)Math.Ceiling(DismissDurationSeconds * SamplesPerSecond));
        var offsetX = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var offsetY = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var scaleX = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var scaleY = new WindowsUiAnimationKeyframe[sampleCount + 1];
        var opacity = new WindowsUiAnimationKeyframe[sampleCount + 1];

        for (int index = 0; index <= sampleCount; index++)
        {
            double elapsed = index == sampleCount
                ? DismissDurationSeconds
                : DismissDurationSeconds * index / sampleCount;
            float progress = Easing.Clamp01((float)(elapsed / DismissDurationSeconds));
            float eased = Easing.OutCubic(progress);

            float x = Easing.Lerp(start.OffsetXDips, HiddenPresentation.OffsetXDips, eased);
            float y = Easing.Lerp(start.OffsetYDips, HiddenPresentation.OffsetYDips, eased);
            float sx = Easing.Lerp(start.ScaleX, HiddenPresentation.ScaleX, eased);
            float sy = Easing.Lerp(start.ScaleY, HiddenPresentation.ScaleY, eased);
            float alpha = index == 0
                ? start.Opacity
                : index == sampleCount
                    ? 0f
                    : Easing.Lerp(start.Opacity, 0f, eased);

            offsetX[index] = new WindowsUiAnimationKeyframe(elapsed, x);
            offsetY[index] = new WindowsUiAnimationKeyframe(elapsed, y);
            scaleX[index] = new WindowsUiAnimationKeyframe(elapsed, sx);
            scaleY[index] = new WindowsUiAnimationKeyframe(elapsed, sy);
            opacity[index] = new WindowsUiAnimationKeyframe(elapsed, alpha);
        }

        return new WindowsUiSurfaceAnimation(
            startTimeSeconds,
            start,
            HiddenPresentation,
            new WindowsUiAnimationTrack(offsetX),
            new WindowsUiAnimationTrack(offsetY),
            new WindowsUiAnimationTrack(scaleX),
            new WindowsUiAnimationTrack(scaleY),
            new WindowsUiAnimationTrack(opacity));
    }
}
