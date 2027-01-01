namespace ScratchGround;

/// <summary>
/// Drops the drawing commands of a presented frame that can't show: those wholly outside the viewport, or outside
/// the clips they are drawn inside. It runs on the presented frame, so an element moving into view is drawn as soon
/// as any of it is visible.
/// </summary>
/// <remarks>
/// Clip and transform commands are always kept, so their stacks stay balanced; elements and hit-testing are untouched.
/// A command it can't place (a path, or anything drawn through a transform) is always kept. Nothing is copied when nothing is dropped.
/// </remarks>
internal sealed class FrameCuller
{
    private readonly Stack<DrawRect> clips = new();
    private int transformDepth;

    /// <summary>Returns <paramref name="frame"/> without the commands that can't show, or the frame itself when all can.</summary>
    public ElementFrame Cull(ElementFrame frame)
    {
        IReadOnlyList<DrawCommand> commands = frame.Commands;
        if (!AnyHidden(frame.Viewport, commands))
        {
            return frame;
        }

        bool hasSources = frame.CommandSources.Count == commands.Count;
        var kept = new List<DrawCommand>(commands.Count);
        var keptSources = hasSources ? new List<DrawCommandSource>(commands.Count) : null;
        clips.Clear();
        transformDepth = 0;
        DrawRect visible = frame.Viewport;
        for (int index = 0; index < commands.Count; index++)
        {
            DrawCommand command = commands[index];
            if (!Shows(command, ref visible, frame.Viewport))
            {
                continue;
            }

            kept.Add(command);
            keptSources?.Add(frame.CommandSources[index]);
        }

        return frame with
        {
            Commands = kept.AsReadOnly(),
            CommandSources = keptSources is null ? frame.CommandSources : keptSources.AsReadOnly()
        };
    }

    private bool AnyHidden(DrawRect viewport, IReadOnlyList<DrawCommand> commands)
    {
        clips.Clear();
        transformDepth = 0;
        DrawRect visible = viewport;
        for (int index = 0; index < commands.Count; index++)
        {
            if (!Shows(commands[index], ref visible, viewport))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a command can show, updating the visible area as clips open and close.</summary>
    private bool Shows(DrawCommand command, ref DrawRect visible, DrawRect viewport)
    {
        switch (command)
        {
            case PushClipCommand push:
                clips.Push(visible);
                // Inside a transform a clip's bounds aren't screen coordinates, so it can't narrow what shows.
                if (transformDepth == 0)
                {
                    visible = Intersect(visible, push.Bounds);
                }

                return true;
            case PushRoundedClipCommand pushRounded:
                clips.Push(visible);
                if (transformDepth == 0)
                {
                    visible = Intersect(visible, pushRounded.Bounds);
                }

                return true;
            case PopClipCommand:
                visible = clips.Count > 0 ? clips.Pop() : viewport;
                return true;
            case PushTransformCommand:
                transformDepth++;
                return true;
            case PopTransformCommand:
                transformDepth = Math.Max(0, transformDepth - 1);
                return true;
        }

        if (transformDepth > 0)
        {
            // Drawn through a transform: kept, since its bounds aren't where it lands on screen.
            return true;
        }

        return Bounds(command) is not { } bounds || Overlaps(bounds, visible);
    }

    /// <summary>The area a command can paint, with room for strokes drawn across its edge; null when unknown.</summary>
    private static DrawRect? Bounds(DrawCommand command) => command switch
    {
        RoundedRectangleCommand c => c.Bounds,
        LinearGradientRectCommand c => c.Bounds,
        GradientBorderCommand c => Inflate(c.Bounds, c.Width),
        BoxShadowCommand c => Inflate(new DrawRect(c.Bounds.X + c.OffsetX, c.Bounds.Y + c.OffsetY, c.Bounds.Width, c.Bounds.Height),
            MathF.Max(0, c.Spread) + c.BlurRadius * 2f),
        SurfaceCommand c => c.ComputePaintBounds(),
        ImageCommand c => c.Bounds,
        SharedTextureCommand c => c.Bounds,
        TextBoxCommand c => c.Bounds,
        TextEditorCommand c => c.Bounds,
        RoundedBorderCommand c => Inflate(c.Bounds, c.Width),
        EllipseCommand c => Inflate(c.Bounds, c.StrokeWidth),
        LineSegmentCommand c => Inflate(new DrawRect(Math.Min(c.StartX, c.EndX), Math.Min(c.StartY, c.EndY),
            Math.Abs(c.EndX - c.StartX), Math.Abs(c.EndY - c.StartY)), c.Width),
        _ => null
    };

    private static DrawRect Inflate(DrawRect rect, float by) =>
        new(rect.X - by, rect.Y - by, rect.Width + 2 * by, rect.Height + 2 * by);

    private static DrawRect Intersect(DrawRect a, DrawRect b)
    {
        float left = Math.Max(a.X, b.X);
        float top = Math.Max(a.Y, b.Y);
        float right = Math.Min(a.X + a.Width, b.X + b.Width);
        float bottom = Math.Min(a.Y + a.Height, b.Y + b.Height);
        return new DrawRect(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));
    }

    // A command whose box only touches the visible area's edge paints nothing there; an empty visible area shows
    // nothing.
    private static bool Overlaps(DrawRect bounds, DrawRect visible) =>
        bounds.X < visible.X + visible.Width && bounds.X + bounds.Width > visible.X &&
        bounds.Y < visible.Y + visible.Height && bounds.Y + bounds.Height > visible.Y;
}
