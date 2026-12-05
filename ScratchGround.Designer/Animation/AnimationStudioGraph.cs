using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Designer.Animation;

public sealed record AnimationStudioPointerResult(
    bool Handled,
    AnimationTrackSpec? UpdatedTrack = null,
    double? NewScrubTimeSeconds = null,
    string? SelectedTrackId = null,
    bool StartedDrag = false);

public sealed class AnimationStudioController
{
    public const float KeyframeHitRadius = 9f;
    private const float GraphPad = 10f;
    private const float TimelineRowHeight = 18f;
    private const float TimelineRulerHeight = 14f;

    public DrawRect LastGraphBounds { get; internal set; }

    public DrawRect LastTimelineBounds { get; internal set; }

    public int SelectedKeyframeIndex { get; set; } = -1;

    public int DraggingKeyframeIndex { get; private set; } = -1;

    public bool IsScrubbing { get; private set; }

    public bool IsDragging => DraggingKeyframeIndex >= 0 || IsScrubbing;

    public AnimationStudioPointerResult BeginPointer(
        SceneDocument document,
        AnimationTrackSpec? selectedTrack,
        SurfaceAnimationSpec? selectedSurface,
        double maxDurationSeconds,
        float xDips,
        float yDips)
    {
        ArgumentNullException.ThrowIfNull(document);
        double maxDuration = Math.Max(0.1, maxDurationSeconds);

        if (Contains(LastGraphBounds, xDips, yDips))
        {
            DrawRect plot = GetPlotRect(LastGraphBounds);
            if (selectedTrack?.Keyframes is { Count: > 0 } keyframes)
            {
                int hitIndex = HitTestKeyframe(plot, keyframes, xDips, yDips);
                if (hitIndex >= 0)
                {
                    SelectedKeyframeIndex = hitIndex;
                    DraggingKeyframeIndex = hitIndex;
                    IsScrubbing = false;
                    return new AnimationStudioPointerResult(Handled: true, StartedDrag: true);
                }
            }

            // Clicking elsewhere in the curve graph scrubs the playhead.
            double trackDuration = selectedTrack is not null && selectedTrack.DurationSeconds > 0
                ? selectedTrack.DurationSeconds
                : (selectedSurface is not null && selectedSurface.DurationSeconds > 0
                    ? selectedSurface.DurationSeconds
                    : maxDuration);
            float t = Math.Clamp((xDips - plot.X) / Math.Max(1f, plot.Width), 0f, 1f);
            IsScrubbing = true;
            DraggingKeyframeIndex = -1;
            return new AnimationStudioPointerResult(
                Handled: true,
                NewScrubTimeSeconds: t * trackDuration,
                StartedDrag: true);
        }

        if (Contains(LastTimelineBounds, xDips, yDips))
        {
            DrawRect plot = GetTimelinePlotRect(LastTimelineBounds);
            float t = Math.Clamp((xDips - plot.X) / Math.Max(1f, plot.Width), 0f, 1f);
            double newScrub = t * maxDuration;
            string? pickedTrackId = null;

            float relY = yDips - (LastTimelineBounds.Y + TimelineRulerHeight);
            if (relY >= 0f && document.Animations.Count > 0)
            {
                int row = (int)(relY / TimelineRowHeight);
                if (row >= 0 && row < document.Animations.Count)
                {
                    pickedTrackId = document.Animations[row].Id;
                    SelectedKeyframeIndex = -1;
                }
            }

            IsScrubbing = true;
            DraggingKeyframeIndex = -1;
            return new AnimationStudioPointerResult(
                Handled: true,
                NewScrubTimeSeconds: newScrub,
                SelectedTrackId: pickedTrackId,
                StartedDrag: true);
        }

        return new AnimationStudioPointerResult(Handled: false);
    }

    public AnimationStudioPointerResult DragPointer(
        AnimationTrackSpec? selectedTrack,
        SurfaceAnimationSpec? selectedSurface,
        double maxDurationSeconds,
        float xDips,
        float yDips)
    {
        if (DraggingKeyframeIndex >= 0 && selectedTrack?.Keyframes is { Count: > 0 } && DraggingKeyframeIndex < selectedTrack.Keyframes.Count)
        {
            DrawRect plot = GetPlotRect(LastGraphBounds);
            float progress = MathF.Round(Math.Clamp((xDips - plot.X) / Math.Max(1f, plot.Width), 0.02f, 1f) * 100f) / 100f;
            float value = MathF.Round(AnimationStudioGraph.UnmapY(plot, yDips) * 100f) / 100f;
            (AnimationTrackSpec updated, int newIndex) = AnimationStudioGraph.UpdateKeyframe(selectedTrack, DraggingKeyframeIndex, progress, value);
            SelectedKeyframeIndex = newIndex;
            DraggingKeyframeIndex = newIndex;
            return new AnimationStudioPointerResult(Handled: true, UpdatedTrack: updated);
        }

        if (IsScrubbing)
        {
            DrawRect plot = Contains(LastTimelineBounds, xDips, yDips) || LastGraphBounds.Width <= 0
                ? GetTimelinePlotRect(LastTimelineBounds)
                : GetPlotRect(LastGraphBounds);
            double duration = selectedTrack is not null && selectedTrack.DurationSeconds > 0
                ? selectedTrack.DurationSeconds
                : (selectedSurface is not null && selectedSurface.DurationSeconds > 0
                    ? selectedSurface.DurationSeconds
                    : Math.Max(0.1, maxDurationSeconds));
            float t = Math.Clamp((xDips - plot.X) / Math.Max(1f, plot.Width), 0f, 1f);
            return new AnimationStudioPointerResult(Handled: true, NewScrubTimeSeconds: t * duration);
        }

        return new AnimationStudioPointerResult(Handled: false);
    }

    public void EndPointer()
    {
        DraggingKeyframeIndex = -1;
        IsScrubbing = false;
    }

    internal static DrawRect GetPlotRect(DrawRect bounds) => new(
        bounds.X + GraphPad,
        bounds.Y + GraphPad,
        Math.Max(4f, bounds.Width - GraphPad * 2f),
        Math.Max(4f, bounds.Height - GraphPad * 2f));

    internal static DrawRect GetTimelinePlotRect(DrawRect bounds) => new(
        bounds.X + 8f,
        bounds.Y + TimelineRulerHeight,
        Math.Max(4f, bounds.Width - 16f),
        Math.Max(4f, bounds.Height - TimelineRulerHeight - 4f));

    private static int HitTestKeyframe(DrawRect plot, IReadOnlyList<KeyframePointSpec> keyframes, float xDips, float yDips)
    {
        int bestIndex = -1;
        float bestDistSq = KeyframeHitRadius * KeyframeHitRadius;
        for (int i = 0; i < keyframes.Count; i++)
        {
            float kx = plot.X + plot.Width * Math.Clamp(keyframes[i].Progress, 0f, 1f);
            float ky = AnimationStudioGraph.MapY(plot, keyframes[i].Value);
            float dx = xDips - kx;
            float dy = yDips - ky;
            float distSq = dx * dx + dy * dy;
            if (distSq <= bestDistSq)
            {
                bestDistSq = distSq;
                bestIndex = i;
            }
        }

        return bestIndex;
    }

    private static bool Contains(DrawRect rect, float x, float y) =>
        rect.Width > 0f && rect.Height > 0f && x >= rect.X && x <= rect.Right && y >= rect.Y && y <= rect.Bottom;
}

internal static class AnimationStudioGraph
{
    public const string GraphViewportId = "anim-curve-graph";
    public const string TimelineViewportId = "anim-timeline";

    private static readonly DrawColor GridColor = new(0.18f, 0.23f, 0.34f, 0.85f);
    private static readonly DrawColor CurveColor = new(0.36f, 0.78f, 1.00f, 1.00f);
    private static readonly DrawColor PlayheadColor = new(0.98f, 0.72f, 0.28f, 0.95f);
    private static readonly DrawColor KeyframeDotColor = new(0.42f, 0.94f, 0.68f, 1.00f);
    private static readonly DrawColor KeyframeSelectedColor = new(1.00f, 0.82f, 0.32f, 1.00f);
    private static readonly DrawColor TimelineTrackFill = new(0.24f, 0.42f, 0.68f, 0.85f);
    private static readonly DrawColor TimelineTrackSelected = new(0.36f, 0.66f, 0.98f, 0.95f);
    private static readonly DrawColor TimelineCustomFill = new(0.56f, 0.36f, 0.78f, 0.88f);
    private static readonly DrawColor TimelineSurfaceFill = new(0.24f, 0.66f, 0.52f, 0.88f);
    private static readonly DrawColor TimelineLaneBg = new(0.10f, 0.13f, 0.19f, 0.90f);

    public static (AnimationTrackSpec Track, int InsertedIndex) AddKeyframe(
        AnimationTrackSpec track,
        float progress,
        float value,
        EasingKind easing = EasingKind.OutCubic)
    {
        ArgumentNullException.ThrowIfNull(track);
        List<KeyframePointSpec> list = track.Keyframes is { Count: > 0 }
            ? [.. track.Keyframes]
            : [new KeyframePointSpec(1.0f, 1.0f, track.Easing)];

        float clampedP = Math.Clamp(progress, 0.02f, 1f);
        float clampedV = Math.Clamp(value, -0.25f, 1.25f);

        // Nudge slightly if colliding with an existing keyframe progress.
        while (list.Any(k => MathF.Abs(k.Progress - clampedP) < 0.015f))
        {
            clampedP = clampedP < 0.95f ? Math.Min(1f, clampedP + 0.05f) : Math.Max(0.02f, clampedP - 0.05f);
            if (list.Count >= 16)
            {
                break;
            }
        }

        var added = new KeyframePointSpec(MathF.Round(clampedP * 100f) / 100f, MathF.Round(clampedV * 100f) / 100f, easing);
        list.Add(added);
        list.Sort((a, b) => a.Progress.CompareTo(b.Progress));
        int insertedIdx = list.IndexOf(added);
        return (track with { Keyframes = list.ToArray() }, insertedIdx);
    }

    public static AnimationTrackSpec RemoveKeyframe(AnimationTrackSpec track, int index)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Keyframes is null || index < 0 || index >= track.Keyframes.Count)
        {
            return track;
        }

        var list = track.Keyframes.ToList();
        list.RemoveAt(index);
        return track with { Keyframes = list.Count == 0 ? null : list.ToArray() };
    }

    public static (AnimationTrackSpec Track, int NewIndex) UpdateKeyframe(
        AnimationTrackSpec track,
        int index,
        float progress,
        float value,
        EasingKind? easing = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Keyframes is null || index < 0 || index >= track.Keyframes.Count)
        {
            return (track, -1);
        }

        var list = track.Keyframes.ToList();
        KeyframePointSpec current = list[index];
        float clampedP = Math.Clamp(progress, 0.02f, 1f);
        float clampedV = Math.Clamp(value, -0.25f, 1.25f);
        var updated = new KeyframePointSpec(clampedP, clampedV, easing ?? current.Easing);
        list[index] = updated;
        list.Sort((a, b) => a.Progress.CompareTo(b.Progress));
        int newIdx = list.IndexOf(updated);
        return (track with { Keyframes = list.ToArray() }, newIdx);
    }

    public static AnimationTrackSpec CycleKeyframeEasing(AnimationTrackSpec track, int index)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (track.Keyframes is null || index < 0 || index >= track.Keyframes.Count)
        {
            return track;
        }

        EasingKind[] kinds = Enum.GetValues<EasingKind>();
        KeyframePointSpec current = track.Keyframes[index];
        EasingKind next = kinds[(Array.IndexOf(kinds, current.Easing) + 1) % kinds.Length];
        return UpdateKeyframe(track, index, current.Progress, current.Value, next).Track;
    }

    public static IReadOnlyList<DrawCommand> BuildGraphCommands(
        DrawRect bounds,
        AnimationTrackSpec? track,
        SurfaceAnimationSpec? surfaceAnimation,
        double scrubTimeSeconds,
        int selectedKeyframeIndex = -1)
    {
        List<DrawCommand> commands = [];
        if (bounds.Width < 24f || bounds.Height < 24f)
        {
            return commands;
        }

        DrawRect plot = AnimationStudioController.GetPlotRect(bounds);

        commands.Add(new PushClipCommand(bounds));

        // Grid lines (0, 0.5, 1)
        for (int i = 0; i <= 2; i++)
        {
            float frac = i * 0.5f;
            float gx = plot.X + plot.Width * frac;
            float gy = plot.Y + plot.Height * frac;
            commands.Add(new LineSegmentCommand(gx, plot.Y, gx, plot.Bottom, 1f, GridColor));
            commands.Add(new LineSegmentCommand(plot.X, gy, plot.Right, gy, 1f, GridColor));
        }

        // Sample curve function
        Func<float, float> evaluate;
        double duration;
        IReadOnlyList<KeyframePointSpec>? keyframes = null;

        if (track is not null)
        {
            duration = double.IsFinite(track.DurationSeconds) && track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
            ScalarKeyframeCurve? curve = PreviewAnimationEngine.BuildKeyframeCurve(track);
            evaluate = curve is not null ? curve.Evaluate : PreviewAnimationEngine.ResolveEasing(track.Easing);
            keyframes = track.Keyframes;
        }
        else if (surfaceAnimation is not null)
        {
            duration = double.IsFinite(surfaceAnimation.DurationSeconds) && surfaceAnimation.DurationSeconds > 0
                ? surfaceAnimation.DurationSeconds
                : 0.28;
            evaluate = PreviewAnimationEngine.ResolveEasing(surfaceAnimation.Easing);
        }
        else
        {
            duration = 0.35;
            evaluate = Easing.OutCubic;
        }

        const int segments = 32;
        float prevX = plot.X;
        float prevY = MapY(plot, evaluate(0f));
        for (int i = 1; i <= segments; i++)
        {
            float t = i / (float)segments;
            float x = plot.X + plot.Width * t;
            float y = MapY(plot, evaluate(t));
            commands.Add(new LineSegmentCommand(prevX, prevY, x, y, 2f, CurveColor));
            prevX = x;
            prevY = y;
        }

        // Keyframe dots
        if (keyframes is not null)
        {
            for (int i = 0; i < keyframes.Count; i++)
            {
                KeyframePointSpec kp = keyframes[i];
                float kx = plot.X + plot.Width * Math.Clamp(kp.Progress, 0f, 1f);
                float ky = MapY(plot, kp.Value);
                bool isSelected = i == selectedKeyframeIndex;
                float r = isSelected ? 5f : 3.5f;
                commands.Add(new RoundedRectangleCommand(
                    new DrawRect(kx - r, ky - r, r * 2f, r * 2f),
                    r,
                    isSelected ? KeyframeSelectedColor : KeyframeDotColor));
            }
        }

        // Scrub playhead
        float playheadT = Easing.Clamp01((float)(scrubTimeSeconds / duration));
        float px = plot.X + plot.Width * playheadT;
        commands.Add(new LineSegmentCommand(px, plot.Y, px, plot.Bottom, 1.5f, PlayheadColor));

        commands.Add(new PopClipCommand());
        return commands;
    }

    public static IReadOnlyList<DrawCommand> BuildTimelineCommands(
        DrawRect bounds,
        SceneDocument document,
        string? selectedTrackId,
        double scrubTimeSeconds,
        double maxDurationSeconds)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<DrawCommand> commands = [];
        if (bounds.Width < 30f || bounds.Height < 24f)
        {
            return commands;
        }

        double maxDuration = Math.Max(0.1, maxDurationSeconds);
        DrawRect plot = AnimationStudioController.GetTimelinePlotRect(bounds);
        commands.Add(new PushClipCommand(bounds));

        // Ruler ticks at 0%, 25%, 50%, 75%, 100%
        for (int i = 0; i <= 4; i++)
        {
            float frac = i * 0.25f;
            float tx = plot.X + plot.Width * frac;
            commands.Add(new LineSegmentCommand(tx, bounds.Y + 2f, tx, bounds.Bottom - 2f, 1f, GridColor));
        }

        float rowY = plot.Y;
        const float rowH = 18f;

        foreach (AnimationTrackSpec track in document.Animations)
        {
            if (rowY + rowH > bounds.Bottom)
            {
                break;
            }

            double d = track.DurationSeconds > 0 ? track.DurationSeconds : 0.25;
            float w = Math.Max(8f, plot.Width * (float)Math.Clamp(d / maxDuration, 0.05, 1.0));
            bool selected = string.Equals(track.Id, selectedTrackId, StringComparison.Ordinal);
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, plot.Width, rowH - 4f), 3f, TimelineLaneBg));
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, w, rowH - 4f), 3f, selected ? TimelineTrackSelected : TimelineTrackFill));
            rowY += rowH;
        }

        foreach (CustomAnimationAttachmentSpec custom in document.CustomAnimations)
        {
            if (rowY + rowH > bounds.Bottom)
            {
                break;
            }

            double d = custom.DurationSeconds > 0 ? custom.DurationSeconds : 0.28;
            float w = Math.Max(8f, plot.Width * (float)Math.Clamp(d / maxDuration, 0.05, 1.0));
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, plot.Width, rowH - 4f), 3f, TimelineLaneBg));
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, w, rowH - 4f), 3f, TimelineCustomFill));
            rowY += rowH;
        }

        foreach (SurfaceAnimationSpec surface in document.SurfaceAnimations)
        {
            if (rowY + rowH > bounds.Bottom)
            {
                break;
            }

            double d = surface.DurationSeconds > 0 ? surface.DurationSeconds : 0.28;
            float w = Math.Max(8f, plot.Width * (float)Math.Clamp(d / maxDuration, 0.05, 1.0));
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, plot.Width, rowH - 4f), 3f, TimelineLaneBg));
            commands.Add(new RoundedRectangleCommand(new DrawRect(plot.X, rowY + 2f, w, rowH - 4f), 3f, TimelineSurfaceFill));
            rowY += rowH;
        }

        // Global playhead line
        float playheadT = Easing.Clamp01((float)(scrubTimeSeconds / maxDuration));
        float px = plot.X + plot.Width * playheadT;
        commands.Add(new LineSegmentCommand(px, bounds.Y + 2f, px, bounds.Bottom - 2f, 1.5f, PlayheadColor));
        commands.Add(new PopClipCommand());
        return commands;
    }

    public static ElementFrame SpliceIntoFrame(
        ElementFrame frame,
        AnimationTrackSpec? track,
        SurfaceAnimationSpec? surfaceAnimation,
        double scrubTimeSeconds,
        AnimationStudioController? controller = null,
        SceneDocument? document = null,
        double maxDurationSeconds = 0.35)
    {
        ElementFrame result = frame;

        ArrangedElement? viewport = result.Elements.FirstOrDefault(e => e.Id == GraphViewportId);
        if (viewport is not null)
        {
            if (controller is not null)
            {
                controller.LastGraphBounds = viewport.Bounds;
            }

            IReadOnlyList<DrawCommand> graphCommands = BuildGraphCommands(
                viewport.Bounds,
                track,
                surfaceAnimation,
                scrubTimeSeconds,
                controller?.SelectedKeyframeIndex ?? -1);
            result = SpliceCommandsAfterElement(result, viewport, graphCommands);
        }

        if (document is not null)
        {
            ArrangedElement? timelineViewport = result.Elements.FirstOrDefault(e => e.Id == TimelineViewportId);
            if (timelineViewport is not null)
            {
                if (controller is not null)
                {
                    controller.LastTimelineBounds = timelineViewport.Bounds;
                }

                IReadOnlyList<DrawCommand> timelineCommands = BuildTimelineCommands(
                    timelineViewport.Bounds,
                    document,
                    track?.Id,
                    scrubTimeSeconds,
                    maxDurationSeconds);
                result = SpliceCommandsAfterElement(result, timelineViewport, timelineCommands);
            }
        }

        return result;
    }

    private static ElementFrame SpliceCommandsAfterElement(
        ElementFrame frame,
        ArrangedElement viewport,
        IReadOnlyList<DrawCommand> extraCommands)
    {
        if (extraCommands.Count == 0)
        {
            return frame;
        }

        int insertionIndex = -1;
        for (int i = 0; i < frame.CommandSources.Count; i++)
        {
            if (frame.CommandSources[i].ElementPath == viewport.Path)
            {
                insertionIndex = i + 1;
            }
        }

        if (insertionIndex < 0)
        {
            return frame;
        }

        var commands = new List<DrawCommand>(frame.Commands.Count + extraCommands.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(extraCommands);
        commands.AddRange(frame.Commands.Skip(insertionIndex));

        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + extraCommands.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), extraCommands.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    internal static float MapY(DrawRect plot, float value)
    {
        float clamped = Math.Clamp(value, -0.25f, 1.25f);
        float normalized = (clamped - (-0.25f)) / 1.5f;
        return plot.Bottom - plot.Height * normalized;
    }

    internal static float UnmapY(DrawRect plot, float y)
    {
        float normalized = Math.Clamp((plot.Bottom - y) / Math.Max(1f, plot.Height), 0f, 1f);
        return -0.25f + normalized * 1.5f;
    }
}
