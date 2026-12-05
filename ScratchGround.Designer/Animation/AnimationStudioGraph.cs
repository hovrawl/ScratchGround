using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Designer.Animation;

internal static class AnimationStudioGraph
{
    public const string GraphViewportId = "anim-curve-graph";

    private static readonly DrawColor GridColor = new(0.18f, 0.23f, 0.34f, 0.85f);
    private static readonly DrawColor CurveColor = new(0.36f, 0.78f, 1.00f, 1.00f);
    private static readonly DrawColor PlayheadColor = new(0.98f, 0.72f, 0.28f, 0.95f);
    private static readonly DrawColor KeyframeDotColor = new(0.42f, 0.94f, 0.68f, 1.00f);

    public static IReadOnlyList<DrawCommand> BuildGraphCommands(
        DrawRect bounds,
        AnimationTrackSpec? track,
        SurfaceAnimationSpec? surfaceAnimation,
        double scrubTimeSeconds)
    {
        List<DrawCommand> commands = [];
        if (bounds.Width < 24f || bounds.Height < 24f)
        {
            return commands;
        }

        const float pad = 10f;
        DrawRect plot = new(
            bounds.X + pad,
            bounds.Y + pad,
            Math.Max(4f, bounds.Width - pad * 2f),
            Math.Max(4f, bounds.Height - pad * 2f));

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

        const int segments = 28;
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
            foreach (KeyframePointSpec kp in keyframes)
            {
                float kx = plot.X + plot.Width * Math.Clamp(kp.Progress, 0f, 1f);
                float ky = MapY(plot, kp.Value);
                commands.Add(new RoundedRectangleCommand(new DrawRect(kx - 3.5f, ky - 3.5f, 7f, 7f), 3.5f, KeyframeDotColor));
            }
        }

        // Scrub playhead
        float playheadT = Easing.Clamp01((float)(scrubTimeSeconds / duration));
        float px = plot.X + plot.Width * playheadT;
        commands.Add(new LineSegmentCommand(px, plot.Y, px, plot.Bottom, 1.5f, PlayheadColor));

        commands.Add(new PopClipCommand());
        return commands;
    }

    public static ElementFrame SpliceIntoFrame(
        ElementFrame frame,
        AnimationTrackSpec? track,
        SurfaceAnimationSpec? surfaceAnimation,
        double scrubTimeSeconds)
    {
        ArrangedElement? viewport = frame.Elements.FirstOrDefault(e => e.Id == GraphViewportId);
        if (viewport is null)
        {
            return frame;
        }

        IReadOnlyList<DrawCommand> graphCommands = BuildGraphCommands(viewport.Bounds, track, surfaceAnimation, scrubTimeSeconds);
        if (graphCommands.Count == 0)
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

        var commands = new List<DrawCommand>(frame.Commands.Count + graphCommands.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(graphCommands);
        commands.AddRange(frame.Commands.Skip(insertionIndex));

        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + graphCommands.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), graphCommands.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));

        return frame with
        {
            Commands = Array.AsReadOnly(commands.ToArray()),
            CommandSources = Array.AsReadOnly(sources.ToArray())
        };
    }

    private static float MapY(DrawRect plot, float value)
    {
        float clamped = Math.Clamp(value, -0.25f, 1.25f);
        float normalized = (clamped - (-0.25f)) / 1.5f;
        return plot.Bottom - plot.Height * normalized;
    }
}
