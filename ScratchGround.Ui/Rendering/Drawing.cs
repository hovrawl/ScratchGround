namespace ScratchGround;

/// <summary>Straight-alpha RGBA channels in the range 0..1; conversion is the renderer's responsibility.</summary>
public readonly record struct DrawColor(float R, float G, float B, float A = 1);

/// <summary>A rectangle in logical units (DIPs), with no rounding to physical pixels.</summary>
public readonly record struct DrawRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
}

/// <summary>A 2D point in logical units (DIPs).</summary>
public readonly record struct DrawPoint(float X, float Y);

public enum PathFillRule
{
    EvenOdd,
    NonZero
}

public abstract record PathSegment;

public sealed record LineToSegment(float X, float Y) : PathSegment;

public sealed record QuadraticBezierToSegment(float ControlX, float ControlY, float EndX, float EndY) : PathSegment;

public sealed record CubicBezierToSegment(
    float Control1X, float Control1Y, float Control2X, float Control2Y, float EndX, float EndY) : PathSegment;

public sealed record ArcToSegment(
    float EndX,
    float EndY,
    float RadiusX,
    float RadiusY,
    float RotationDegrees = 0,
    bool IsLargeArc = false,
    bool SweepClockwise = true) : PathSegment;

/// <summary>A single connected figure within a vector path.</summary>
public sealed record PathFigure(DrawPoint Start, IReadOnlyList<PathSegment> Segments, bool IsClosed = true);

public abstract record DrawCommand;

/// <summary>Stable arranged-element identity associated with a layout-produced draw command.</summary>
public readonly record struct DrawCommandSource(string ElementPath);

public sealed record RoundedRectangleCommand(DrawRect Bounds, float Radius, DrawColor Color) : DrawCommand;

/// <summary>Stretches premultiplied BGRA pixels into logical destination bounds, using linear interpolation.</summary>
public sealed record ImageCommand(DrawRect Bounds, PixelImage Image) : DrawCommand;

/// <summary>Draws a zero-copy GPU shared texture into logical destination bounds, using linear interpolation.</summary>
public sealed record SharedTextureCommand(DrawRect Bounds, SharedTextureFrame Texture) : DrawCommand;

/// <summary>A uniform border entirely inside Bounds; Radius is the outer corner radius, all in DIPs.</summary>
public sealed record RoundedBorderCommand(DrawRect Bounds, float Radius, float Width, DrawColor Color) : DrawCommand;

/// <summary>A straight line segment in logical units (DIPs).</summary>
public sealed record LineSegmentCommand(
    float StartX, float StartY, float EndX, float EndY, float Width, DrawColor Color) : DrawCommand;

/// <summary>A filled and/or stroked ellipse inscribed in Bounds in logical units (DIPs).</summary>
public sealed record EllipseCommand(
    DrawRect Bounds, DrawColor? Fill = null, DrawColor? Stroke = null, float StrokeWidth = 0) : DrawCommand;

/// <summary>A filled and/or stroked vector path composed of line, Bezier, and arc segments in logical units (DIPs).</summary>
public sealed record PathCommand(
    IReadOnlyList<PathFigure> Figures,
    DrawColor? Fill = null,
    DrawColor? Stroke = null,
    float StrokeWidth = 0,
    PathFillRule FillRule = PathFillRule.EvenOdd) : DrawCommand;

/// <summary>Begins a scoped axis-aligned drawing clip in logical units (DIPs).</summary>
public sealed record PushClipCommand(DrawRect Bounds) : DrawCommand;

/// <summary>Ends the most recently opened drawing clip.</summary>
public sealed record PopClipCommand : DrawCommand;

/// <summary>Text clipped to Bounds: wrap over lines, or use one line with end ellipsis. Set <paramref name="CacheBitmap"/> to cache rasterized glyphs in the renderer's GPU bitmap atlas. <paramref name="Runs"/> style ranges of the text.</summary>
public sealed record TextBoxCommand(
    string Text,
    TextStyle Style,
    DrawRect Bounds,
    bool Wrap,
    DrawColor Color,
    bool CacheBitmap = false,
    TextRuns? Runs = null)
    : DrawCommand;

/// <summary>The payload of a text box render command whose text has runs (plain text boxes carry the string).</summary>
internal sealed record StyledTextPayload(string Text, TextRuns Runs);

/// <summary>Renders an editor snapshot with clipped text, selection, caret, and optional scroll thumb.</summary>
public sealed record TextEditorCommand(DrawRect Bounds, TextEditorSnapshot Snapshot) : DrawCommand;

internal static class DrawingClipScope
{
    public static void Validate(IReadOnlyList<DrawCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        int depth = 0;
        for (int index = 0; index < commands.Count; index++)
        {
            switch (commands[index])
            {
                case PushClipCommand clip:
                    DrawRect bounds = clip.Bounds;
                    if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
                        !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
                        bounds.Width < 0 || bounds.Height < 0 ||
                        !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
                    {
                        throw new ArgumentOutOfRangeException(nameof(commands),
                            "Clip bounds must be finite with non-negative dimensions and finite edges.");
                    }

                    depth++;
                    break;

                case PopClipCommand:
                    if (depth == 0)
                    {
                        throw new InvalidOperationException("A drawing clip cannot be closed before it is opened.");
                    }

                    depth--;
                    break;
            }
        }

        if (depth != 0)
        {
            throw new InvalidOperationException("Every drawing clip must be closed before the frame ends.");
        }
    }
}