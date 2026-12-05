using ScratchGround;
using ScratchGround.Designer.Model;

namespace ScratchGround.Designer.Runtime;

public sealed class PreviewAnimationEngine
{
    private readonly Dictionary<string, LiveTrackState> liveTracks = new(StringComparer.Ordinal);
    private double lastElapsedSeconds;
    private bool useScrubSampling;

    public bool IsPlaying { get; private set; }

    public bool Loop { get; set; }

    public double ScrubTimeSeconds { get; private set; }

    public bool HasActiveAnimations =>
        IsPlaying || liveTracks.Values.Any(track => track.IsRunning);

    public static Func<float, float> ResolveEasing(EasingKind kind) => kind switch
    {
        EasingKind.Linear => Easing.Clamp01,
        EasingKind.OutCubic => Easing.OutCubic,
        EasingKind.InCubic => Easing.InCubic,
        EasingKind.OutBack => static t => Easing.OutBack(t),
        EasingKind.OutBounce => Easing.OutBounce,
        _ => Easing.OutCubic
    };

    public static ScalarKeyframeCurve? BuildKeyframeCurve(AnimationTrackSpec track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Keyframes is null || track.Keyframes.Count == 0)
        {
            return null;
        }

        List<ScalarKeyframe> ordered = [];
        float prevProgress = 0f;
        foreach (KeyframePointSpec kp in track.Keyframes.OrderBy(k => k.Progress))
        {
            if (!float.IsFinite(kp.Progress) || !float.IsFinite(kp.Value))
            {
                continue;
            }

            float p = Math.Clamp(kp.Progress, 0.001f, 1f);
            if (p <= prevProgress)
            {
                continue;
            }

            ordered.Add(new ScalarKeyframe(p, kp.Value, ResolveEasing(kp.Easing)));
            prevProgress = p;
        }

        if (ordered.Count == 0)
        {
            return null;
        }

        if (ordered[^1].Progress < 1f)
        {
            ordered.Add(new ScalarKeyframe(1f, 1f, ResolveEasing(track.Easing)));
        }

        return new ScalarKeyframeCurve(0f, ordered);
    }

    public static WindowsUiSurfaceAnimation BuildSurfaceAnimation(
        SurfaceAnimationSpec spec,
        double startTimeSeconds = 0.0,
        int sampleCount = 16)
    {
        ArgumentNullException.ThrowIfNull(spec);
        double duration = double.IsFinite(spec.DurationSeconds) && spec.DurationSeconds > 0.0
            ? spec.DurationSeconds
            : 0.28;
        int steps = Math.Clamp(sampleCount, 2, 64);
        Func<float, float> easing = ResolveEasing(spec.Easing);

        var startPres = new WindowsUiSurfacePresentation(
            spec.FromOffsetX,
            spec.FromOffsetY,
            Math.Max(0.05f, spec.FromScaleX),
            Math.Max(0.05f, spec.FromScaleY),
            Math.Clamp(spec.FromOpacity, 0f, 1f),
            isVisible: true,
            acceptsInput: false);

        var endPres = new WindowsUiSurfacePresentation(
            spec.ToOffsetX,
            spec.ToOffsetY,
            Math.Max(0.05f, spec.ToScaleX),
            Math.Max(0.05f, spec.ToScaleY),
            Math.Clamp(spec.ToOpacity, 0f, 1f),
            isVisible: true,
            acceptsInput: true);

        WindowsUiAnimationKeyframe[] ox = new WindowsUiAnimationKeyframe[steps + 1];
        WindowsUiAnimationKeyframe[] oy = new WindowsUiAnimationKeyframe[steps + 1];
        WindowsUiAnimationKeyframe[] sx = new WindowsUiAnimationKeyframe[steps + 1];
        WindowsUiAnimationKeyframe[] sy = new WindowsUiAnimationKeyframe[steps + 1];
        WindowsUiAnimationKeyframe[] op = new WindowsUiAnimationKeyframe[steps + 1];

        for (int i = 0; i <= steps; i++)
        {
            float rawT = i / (float)steps;
            double time = i == steps ? duration : duration * rawT;
            float eased = i == 0 ? 0f : (i == steps ? 1f : easing(rawT));
            ox[i] = new WindowsUiAnimationKeyframe(time, Easing.Lerp(startPres.OffsetXDips, endPres.OffsetXDips, eased));
            oy[i] = new WindowsUiAnimationKeyframe(time, Easing.Lerp(startPres.OffsetYDips, endPres.OffsetYDips, eased));
            sx[i] = new WindowsUiAnimationKeyframe(time, Math.Max(0.05f, Easing.Lerp(startPres.ScaleX, endPres.ScaleX, eased)));
            sy[i] = new WindowsUiAnimationKeyframe(time, Math.Max(0.05f, Easing.Lerp(startPres.ScaleY, endPres.ScaleY, eased)));
            op[i] = new WindowsUiAnimationKeyframe(time, Math.Clamp(Easing.Lerp(startPres.Opacity, endPres.Opacity, eased), 0f, 1f));
        }

        return new WindowsUiSurfaceAnimation(
            Math.Max(0.0, startTimeSeconds),
            startPres,
            endPres,
            new WindowsUiAnimationTrack(ox),
            new WindowsUiAnimationTrack(oy),
            new WindowsUiAnimationTrack(sx),
            new WindowsUiAnimationTrack(sy),
            new WindowsUiAnimationTrack(op));
    }

    public WindowsUiSurfacePresentation? SampleSurfaceAnimation(SurfaceAnimationSpec? spec)
    {
        if (spec is null || !useScrubSampling)
        {
            return null;
        }

        WindowsUiSurfaceAnimation animation = BuildSurfaceAnimation(spec, startTimeSeconds: 0.0);
        return animation.Evaluate(ScrubTimeSeconds);
    }

    public static double GetMaxDurationSeconds(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        double max = 0.0;
        foreach (AnimationTrackSpec track in document.Animations)
        {
            if (double.IsFinite(track.DurationSeconds) && track.DurationSeconds > max)
            {
                max = track.DurationSeconds;
            }
        }

        foreach (SurfaceAnimationSpec surface in document.SurfaceAnimations)
        {
            if (double.IsFinite(surface.DurationSeconds) && surface.DurationSeconds > max)
            {
                max = surface.DurationSeconds;
            }
        }

        foreach (CustomAnimationAttachmentSpec custom in document.CustomAnimations)
        {
            if (double.IsFinite(custom.DurationSeconds) && custom.DurationSeconds > max)
            {
                max = custom.DurationSeconds;
            }
        }

        return max > 0.0 ? max : 0.35;
    }

    public void Play(SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        double maxDuration = GetMaxDurationSeconds(document);
        if (ScrubTimeSeconds >= maxDuration)
        {
            ScrubTimeSeconds = 0.0;
        }

        useScrubSampling = true;
        IsPlaying = true;
    }

    public void Pause()
    {
        IsPlaying = false;
    }

    public void TogglePlayPause(SceneDocument document)
    {
        if (IsPlaying)
        {
            Pause();
        }
        else
        {
            Play(document);
        }
    }

    public void SetScrubTime(double seconds, SceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        double maxDuration = GetMaxDurationSeconds(document);
        ScrubTimeSeconds = Math.Clamp(double.IsFinite(seconds) ? seconds : 0.0, 0.0, maxDuration);
        useScrubSampling = true;
        IsPlaying = false;
    }

    public void Reset(SceneDocument document, PreviewRuntimeState runtimeState)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(runtimeState);
        IsPlaying = false;
        useScrubSampling = false;
        ScrubTimeSeconds = 0.0;
        liveTracks.Clear();
        SyncWithState(document, runtimeState, lastElapsedSeconds, snap: true);
    }

    public void SyncWithState(
        SceneDocument document,
        PreviewRuntimeState runtimeState,
        double nowSeconds,
        bool snap = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(runtimeState);
        if (double.IsFinite(nowSeconds) && nowSeconds >= lastElapsedSeconds)
        {
            lastElapsedSeconds = nowSeconds;
        }

        HashSet<string> activeIds = new(StringComparer.Ordinal);
        foreach (AnimationTrackSpec track in document.Animations)
        {
            activeIds.Add(track.Id);
            double duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0.0
                ? track.DurationSeconds
                : 0.25;
            Func<float, float> easing = ResolveEasing(track.Easing);
            bool active = track.ActiveWhen is null || runtimeState.EvaluateCondition(track.ActiveWhen);

            if (!liveTracks.TryGetValue(track.Id, out LiveTrackState? state) ||
                state.DurationSeconds != duration ||
                state.EasingKind != track.Easing)
            {
                float initialProgress = active ? 1f : 0f;
                state = new LiveTrackState(
                    duration,
                    track.Easing,
                    new ScalarTransition(initialProgress, duration, easing),
                    new ScalarTransition(Easing.Lerp(track.FromX, track.ToX, initialProgress), duration, easing),
                    new ScalarTransition(Easing.Lerp(track.FromY, track.ToY, initialProgress), duration, easing));
                liveTracks[track.Id] = state;
                continue;
            }

            float targetProgress = active ? 1f : 0f;
            float targetX = active ? track.ToX : track.FromX;
            float targetY = active ? track.ToY : track.FromY;

            if (snap)
            {
                state.Progress.Snap(targetProgress);
                state.OffsetX.Snap(targetX);
                state.OffsetY.Snap(targetY);
            }
            else if (targetProgress != state.Progress.Target)
            {
                useScrubSampling = false;
                state.Progress.Retarget(targetProgress, lastElapsedSeconds);
                state.OffsetX.Retarget(targetX, lastElapsedSeconds);
                state.OffsetY.Retarget(targetY, lastElapsedSeconds);
            }
        }

        List<string> stale = liveTracks.Keys.Where(id => !activeIds.Contains(id)).ToList();
        foreach (string id in stale)
        {
            liveTracks.Remove(id);
        }
    }

    public void Advance(SceneDocument document, double elapsedSeconds, double deltaSeconds)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (double.IsFinite(elapsedSeconds) && elapsedSeconds >= lastElapsedSeconds)
        {
            lastElapsedSeconds = elapsedSeconds;
        }

        foreach (LiveTrackState track in liveTracks.Values)
        {
            track.Advance(lastElapsedSeconds);
        }

        if (IsPlaying && double.IsFinite(deltaSeconds) && deltaSeconds > 0.0)
        {
            double maxDuration = GetMaxDurationSeconds(document);
            double next = ScrubTimeSeconds + deltaSeconds;
            if (next >= maxDuration)
            {
                if (Loop)
                {
                    ScrubTimeSeconds = next % maxDuration;
                }
                else
                {
                    ScrubTimeSeconds = maxDuration;
                    IsPlaying = false;
                }
            }
            else
            {
                ScrubTimeSeconds = next;
            }
        }
    }

    public (float OffsetX, float OffsetY, float ScaleX, float ScaleY) SampleTrack(
        AnimationTrackSpec track,
        PreviewRuntimeState? runtimeState = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        double duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0.0
            ? track.DurationSeconds
            : 0.25;

        if (useScrubSampling)
        {
            float rawT = Easing.Clamp01((float)(ScrubTimeSeconds / duration));
            ScalarKeyframeCurve? curve = BuildKeyframeCurve(track);
            float eased = curve is not null ? curve.Evaluate(rawT) : ResolveEasing(track.Easing)(rawT);
            float ox = Easing.Lerp(track.FromX, track.ToX, eased);
            float oy = Easing.Lerp(track.FromY, track.ToY, eased);
            float sx = Math.Max(0.05f, Easing.Lerp(track.FromScaleX, 1f, eased));
            float sy = Math.Max(0.05f, Easing.Lerp(track.FromScaleY, 1f, eased));
            return (ox, oy, sx, sy);
        }

        if (liveTracks.TryGetValue(track.Id, out LiveTrackState? state))
        {
            float p = state.Progress.Value;
            ScalarKeyframeCurve? curve = BuildKeyframeCurve(track);
            float effectiveP = curve is not null ? curve.Evaluate(Easing.Clamp01(p)) : p;
            float ox = curve is not null ? Easing.Lerp(track.FromX, track.ToX, effectiveP) : state.OffsetX.Value;
            float oy = curve is not null ? Easing.Lerp(track.FromY, track.ToY, effectiveP) : state.OffsetY.Value;
            float sx = Math.Max(0.05f, Easing.Lerp(track.FromScaleX, 1f, effectiveP));
            float sy = Math.Max(0.05f, Easing.Lerp(track.FromScaleY, 1f, effectiveP));
            return (ox, oy, sx, sy);
        }

        bool active = track.ActiveWhen is null || (runtimeState?.EvaluateCondition(track.ActiveWhen) ?? true);
        return active
            ? (track.ToX, track.ToY, 1f, 1f)
            : (track.FromX, track.FromY, Math.Max(0.05f, track.FromScaleX), Math.Max(0.05f, track.FromScaleY));
    }

    public ElementFrame ApplyToBaseFrame(
        ElementFrame frame,
        SceneDocument document,
        IReadOnlyDictionary<string, string> logicalToClayPath,
        PreviewRuntimeState? runtimeState = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(logicalToClayPath);

        ElementFrame current = frame;
        foreach (AnimationTrackSpec track in document.Animations)
        {
            if (!logicalToClayPath.TryGetValue(track.TargetPath, out string? clayPath))
            {
                continue;
            }

            current = ApplyTrack(current, clayPath, track, runtimeState);
        }

        foreach (CustomAnimationAttachmentSpec custom in document.CustomAnimations)
        {
            if (string.Equals(custom.TargetPath, "$window", StringComparison.Ordinal) ||
                !logicalToClayPath.TryGetValue(custom.TargetPath, out string? clayPath))
            {
                continue;
            }

            current = ApplyCustomAttachment(current, clayPath, custom, runtimeState);
        }

        return current;
    }

    public ElementFrame ApplyToOverlayFrame(
        ElementFrame overlayFrame,
        string overlayId,
        SceneDocument document,
        PreviewRuntimeState? runtimeState = null)
    {
        ArgumentNullException.ThrowIfNull(overlayFrame);
        ArgumentNullException.ThrowIfNull(document);

        if (overlayFrame.Elements.Count == 0)
        {
            return overlayFrame;
        }

        string rootClayPath = overlayFrame.Elements[0].Path;
        ElementFrame current = overlayFrame;
        foreach (AnimationTrackSpec track in document.Animations)
        {
            if (!string.Equals(track.TargetPath, overlayId, StringComparison.Ordinal))
            {
                continue;
            }

            current = ApplyTrack(current, rootClayPath, track, runtimeState);
        }

        foreach (CustomAnimationAttachmentSpec custom in document.CustomAnimations)
        {
            if (!string.Equals(custom.TargetPath, overlayId, StringComparison.Ordinal))
            {
                continue;
            }

            current = ApplyCustomAttachment(current, rootClayPath, custom, runtimeState);
        }

        return current;
    }

    private ElementFrame ApplyTrack(
        ElementFrame frame,
        string clayPath,
        AnimationTrackSpec track,
        PreviewRuntimeState? runtimeState)
    {
        ArrangedElement? target = frame.Elements.FirstOrDefault(e =>
            string.Equals(e.Path, clayPath, StringComparison.Ordinal));
        if (target is null)
        {
            return frame;
        }

        (float ox, float oy, float sx, float sy) = SampleTrack(track, runtimeState);

        if (track.Kind == AnimationKind.Translate)
        {
            if (ox == 0f && oy == 0f)
            {
                return frame;
            }

            return ElementPresentation.TranslateSubtree(frame, clayPath, ox, oy);
        }

        DrawRect source = target.Bounds;
        if (source.Width <= 0f || source.Height <= 0f)
        {
            return frame;
        }

        float mappedW = Math.Max(1f, source.Width * sx);
        float mappedH = Math.Max(1f, source.Height * sy);
        float mappedX = source.X + (source.Width - mappedW) / 2f + ox;
        float mappedY = source.Y + (source.Height - mappedH) / 2f + oy;
        DrawRect targetBounds = new(mappedX, mappedY, mappedW, mappedH);

        if (targetBounds == source)
        {
            return frame;
        }

        return ElementPresentation.MapSubtreeToBounds(frame, clayPath, targetBounds);
    }

    private ElementFrame ApplyCustomAttachment(
        ElementFrame frame,
        string clayPath,
        CustomAnimationAttachmentSpec custom,
        PreviewRuntimeState? runtimeState)
    {
        if (frame.Elements.All(e => !string.Equals(e.Path, clayPath, StringComparison.Ordinal)))
        {
            return frame;
        }

        double duration = double.IsFinite(custom.DurationSeconds) && custom.DurationSeconds > 0.0
            ? custom.DurationSeconds
            : 0.28;
        float eased;
        if (useScrubSampling)
        {
            float rawT = Easing.Clamp01((float)(ScrubTimeSeconds / duration));
            eased = Easing.OutCubic(rawT);
        }
        else
        {
            bool active = custom.ActiveWhen is null || (runtimeState?.EvaluateCondition(custom.ActiveWhen) ?? true);
            eased = active ? 1f : 0f;
        }

        float ox = Easing.Lerp(custom.FromX, custom.ToX, eased);
        float oy = Easing.Lerp(custom.FromY, custom.ToY, eased);
        if (ox == 0f && oy == 0f)
        {
            return frame;
        }

        return ElementPresentation.TranslateSubtree(frame, clayPath, ox, oy);
    }

    private sealed class LiveTrackState(
        double durationSeconds,
        EasingKind easingKind,
        ScalarTransition progress,
        ScalarTransition offsetX,
        ScalarTransition offsetY)
    {
        public double DurationSeconds { get; } = durationSeconds;
        public EasingKind EasingKind { get; } = easingKind;
        public ScalarTransition Progress { get; } = progress;
        public ScalarTransition OffsetX { get; } = offsetX;
        public ScalarTransition OffsetY { get; } = offsetY;

        public bool IsRunning => Progress.IsRunning || OffsetX.IsRunning || OffsetY.IsRunning;

        public void Advance(double nowSeconds)
        {
            Progress.Advance(nowSeconds);
            OffsetX.Advance(nowSeconds);
            OffsetY.Advance(nowSeconds);
        }
    }
}
