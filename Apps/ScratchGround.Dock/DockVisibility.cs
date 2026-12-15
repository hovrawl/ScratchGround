using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockVisibility
{
    internal const double SummonDurationSeconds = 0.8;
    internal const double DismissDurationSeconds = 0.28;
    internal const double RecoveryDurationSeconds = 0.2;

    private const float SummonTravelDips = -60;
    private const int SamplesPerSecond = 240;
    private const float SummonFadeFraction = 0.3f;
    private static readonly DockPresentation HiddenAfterDismissal = SampleDismiss(DismissDurationSeconds);

    private bool targetVisible;
    private WindowsUiSurfacePresentation settledPresentation;
    private WindowsUiSurfaceAnimation? activeAnimation;
    private WindowsUiSurfaceAnimation? pendingAnimation;

    internal DockVisibility(bool initiallyVisible = true)
    {
        targetVisible = initiallyVisible;
        settledPresentation = initiallyVisible
            ? WindowsUiSurfacePresentation.VisibleRest
            : ToSurface(SampleSummon(0), isVisible: false, acceptsInput: false);
    }

    internal bool IsAnimating => activeAnimation is not null;

    internal bool TargetVisible => targetVisible;

    internal bool IsVisible => targetVisible || activeAnimation?.StartPresentation.IsVisible == true;

    internal bool CanInteract => activeAnimation is null && targetVisible;

    internal WindowsUiSurfacePresentation CurrentPresentation
    {
        get
        {
            if (activeAnimation is not { } animation)
            {
                return settledPresentation;
            }

            WindowsUiSurfacePresentation start = animation.StartPresentation;
            return ToSurface(
                ToPresentation(start),
                isVisible: targetVisible || start.IsVisible,
                acceptsInput: false);
        }
    }

    internal void Toggle(double nowSeconds, Action? positionOnSummon = null)
    {
        SetVisible(!targetVisible, nowSeconds);
        if (targetVisible)
        {
            positionOnSummon?.Invoke();
        }
    }

    internal void SetVisible(bool visible, double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds) || nowSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds));
        }

        if (visible == targetVisible)
        {
            return;
        }

        WindowsUiSurfacePresentation current = SampleCurrent(nowSeconds);
        bool wasAnimating = activeAnimation is not null;
        targetVisible = visible;

        if (visible)
        {
            activeAnimation = wasAnimating
                ? Recover(current, nowSeconds)
                : SummonAnimation(nowSeconds);
        }
        else
        {
            activeAnimation = wasAnimating
                ? ReturnToHidden(current, nowSeconds)
                : DismissAnimation(nowSeconds);
        }

        pendingAnimation = activeAnimation;
    }

    internal void Dismiss(double nowSeconds) => SetVisible(false, nowSeconds);

    internal WindowsUiSurfaceAnimation? TakePendingAnimation()
    {
        WindowsUiSurfaceAnimation? animation = pendingAnimation;
        pendingAnimation = null;
        return animation;
    }

    internal WindowsUiSurfacePresentation CurrentPresentationAt(double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds));
        }

        return activeAnimation?.Evaluate(nowSeconds) ?? settledPresentation;
    }

    internal void CompleteAnimation(double nowSeconds)
    {
        if (!double.IsFinite(nowSeconds))
        {
            throw new ArgumentOutOfRangeException(nameof(nowSeconds));
        }

        if (activeAnimation is not { } animation)
        {
            return;
        }

        if (nowSeconds < animation.EndTimeSeconds)
        {
            throw new InvalidOperationException("A surface animation cannot complete before its endpoint.");
        }

        settledPresentation = animation.EndPresentation;
        activeAnimation = null;
        pendingAnimation = null;
    }

    private WindowsUiSurfacePresentation SampleCurrent(double nowSeconds)
    {
        if (activeAnimation is not { } animation)
        {
            return settledPresentation;
        }

        if (nowSeconds >= animation.EndTimeSeconds)
        {
            CompleteAnimation(nowSeconds);
            return settledPresentation;
        }

        return animation.Evaluate(nowSeconds);
    }

    private WindowsUiSurfaceAnimation SummonAnimation(double nowSeconds)
    {
        DockPresentation initial = SampleSummon(0);
        DockPresentation rest = DockPresentation.Rest;
        WindowsUiSurfacePresentation start = ToSurface(initial, isVisible: false, acceptsInput: false);
        WindowsUiSurfacePresentation end = ToSurface(rest, isVisible: true, acceptsInput: true);
        return CreateAnimation(nowSeconds, start, end, SummonDurationSeconds, SampleSummon);
    }

    private WindowsUiSurfaceAnimation DismissAnimation(double nowSeconds)
    {
        DockPresentation rest = DockPresentation.Rest;
        DockPresentation hidden = HiddenAfterDismissal;
        WindowsUiSurfacePresentation start = ToSurface(rest, isVisible: true, acceptsInput: false);
        WindowsUiSurfacePresentation end = ToSurface(hidden, isVisible: false, acceptsInput: false);
        return CreateAnimation(nowSeconds, start, end, DismissDurationSeconds, SampleDismiss);
    }

    private static WindowsUiSurfaceAnimation Recover(
        WindowsUiSurfacePresentation current, double nowSeconds)
    {
        DockPresentation from = ToPresentation(current);
        return CreateAnimation(
            nowSeconds,
            ToSurface(from, isVisible: true, acceptsInput: false),
            WindowsUiSurfacePresentation.VisibleRest,
            RecoveryDurationSeconds,
            elapsed => DockPresentation.Lerp(from, DockPresentation.Rest,
                Easing.OutCubic((float)(elapsed / RecoveryDurationSeconds))));
    }

    private static WindowsUiSurfaceAnimation ReturnToHidden(
        WindowsUiSurfacePresentation current, double nowSeconds)
    {
        DockPresentation from = ToPresentation(current);
        return CreateAnimation(
            nowSeconds,
            ToSurface(from, isVisible: true, acceptsInput: false),
            ToSurface(HiddenAfterDismissal, isVisible: false, acceptsInput: false),
            RecoveryDurationSeconds,
            elapsed => DockPresentation.Lerp(from, HiddenAfterDismissal,
                Easing.OutCubic((float)(elapsed / RecoveryDurationSeconds))));
    }

    private static WindowsUiSurfaceAnimation CreateAnimation(
        double startTimeSeconds,
        WindowsUiSurfacePresentation start,
        WindowsUiSurfacePresentation end,
        double durationSeconds,
        Func<double, DockPresentation> sample)
    {
        int sampleCount = (int)Math.Ceiling(durationSeconds * SamplesPerSecond);
        WindowsUiAnimationTrack Track(Func<DockPresentation, float> value)
        {
            var keyframes = new WindowsUiAnimationKeyframe[sampleCount + 1];
            DockPresentation first = ToPresentation(start);
            DockPresentation last = ToPresentation(end);
            for (int index = 0; index <= sampleCount; index++)
            {
                double elapsed = index == sampleCount ? durationSeconds : durationSeconds * index / sampleCount;
                DockPresentation presentation = index == 0 ? first : index == sampleCount ? last : sample(elapsed);
                keyframes[index] = new WindowsUiAnimationKeyframe(elapsed, value(presentation));
            }

            return new WindowsUiAnimationTrack(keyframes);
        }

        return new WindowsUiSurfaceAnimation(
            startTimeSeconds,
            start,
            end,
            Track(presentation => presentation.OffsetX),
            Track(presentation => presentation.OffsetY),
            Track(presentation => presentation.ScaleX),
            Track(presentation => presentation.ScaleY),
            Track(presentation => presentation.Opacity));
    }

    private static DockPresentation SampleSummon(double elapsedSeconds)
    {
        float progress = Easing.Clamp01((float)(elapsedSeconds / SummonDurationSeconds));
        float settle = Easing.OutBack(progress);
        return new DockPresentation(
            0,
            -SummonTravelDips * (1 - Easing.OutBounce(progress)),
            Easing.Lerp(0.7f, 1, settle),
            Easing.Lerp(1.35f, 1, settle),
            Easing.OutCubic(progress / SummonFadeFraction));
    }

    private static DockPresentation SampleDismiss(double elapsedSeconds)
    {
        float progress = Easing.Clamp01((float)(elapsedSeconds / DismissDurationSeconds));
        return new DockPresentation(
            0,
            -SummonTravelDips * 0.4f * Easing.InCubic(progress),
            Easing.Lerp(1, 1.15f, Easing.OutCubic(progress)),
            Easing.Lerp(1, 0.25f, Easing.InCubic(progress)),
            1 - Easing.OutCubic(progress));
    }

    private static WindowsUiSurfacePresentation ToSurface(
        DockPresentation presentation, bool isVisible, bool acceptsInput) =>
        new(presentation.OffsetX, presentation.OffsetY, presentation.ScaleX, presentation.ScaleY,
            presentation.Opacity, isVisible, acceptsInput);

    private static DockPresentation ToPresentation(WindowsUiSurfacePresentation presentation) =>
        new(presentation.OffsetXDips, presentation.OffsetYDips, presentation.ScaleX, presentation.ScaleY,
            presentation.Opacity);

    private readonly record struct DockPresentation(
        float OffsetX, float OffsetY, float ScaleX, float ScaleY, float Opacity)
    {
        internal static DockPresentation Rest { get; } = new(0, 0, 1, 1, 1);

        internal static DockPresentation Lerp(DockPresentation from, DockPresentation to, float t) => new(
            Easing.Lerp(from.OffsetX, to.OffsetX, t),
            Easing.Lerp(from.OffsetY, to.OffsetY, t),
            Easing.Lerp(from.ScaleX, to.ScaleX, t),
            Easing.Lerp(from.ScaleY, to.ScaleY, t),
            Easing.Lerp(from.Opacity, to.Opacity, t));
    }
}
