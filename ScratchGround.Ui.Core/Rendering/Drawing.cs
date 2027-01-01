namespace ScratchGround;

/// <summary>A colour as red, green, blue and alpha channels, each from 0 to 1.</summary>
/// <remarks>
/// Alpha is straight (not premultiplied): give the plain colour and its opacity, for example
/// <c>new DrawColor(1, 0, 0, 0.5f)</c> for half-transparent red. The renderer passes the channels to Direct2D as
/// they are, so keep each one within 0 to 1.
/// </remarks>
/// <param name="R">Red, from 0 to 1.</param>
/// <param name="G">Green, from 0 to 1.</param>
/// <param name="B">Blue, from 0 to 1.</param>
/// <param name="A">Opacity, from 0 (transparent) to 1 (opaque, the default).</param>
public readonly record struct DrawColor(float R, float G, float B, float A = 1);

/// <summary>A rectangle in logical units (DIPs), with no rounding to physical pixels.</summary>
/// <param name="X">Left edge in logical units (DIPs).</param>
/// <param name="Y">Top edge in logical units (DIPs).</param>
/// <param name="Width">Width in logical units (DIPs).</param>
/// <param name="Height">Height in logical units (DIPs).</param>
public readonly record struct DrawRect(float X, float Y, float Width, float Height)
{
    /// <summary>The right edge: <see cref="X"/> plus <see cref="Width"/>.</summary>
    public float Right => X + Width;
    /// <summary>The bottom edge: <see cref="Y"/> plus <see cref="Height"/>.</summary>
    public float Bottom => Y + Height;
}

/// <summary>A 2D point in logical units (DIPs).</summary>
/// <param name="X">Horizontal position in logical units (DIPs).</param>
/// <param name="Y">Vertical position in logical units (DIPs).</param>
public readonly record struct DrawPoint(float X, float Y);

/// <summary>Independent corner radii for the four corners of a rectangle, in logical units (DIPs).</summary>
/// <param name="TopLeft">Top-left corner radius.</param>
/// <param name="TopRight">Top-right corner radius.</param>
/// <param name="BottomRight">Bottom-right corner radius.</param>
/// <param name="BottomLeft">Bottom-left corner radius.</param>
public readonly record struct CornerRadii(float TopLeft, float TopRight, float BottomRight, float BottomLeft)
{
    /// <summary>Square corners (0 on every corner).</summary>
    public static CornerRadii Zero => default;

    /// <summary>The same corner radius on all four corners.</summary>
    public static CornerRadii All(float radius) => new(radius, radius, radius, radius);

    /// <summary>Rounded top corners and square bottom corners.</summary>
    public static CornerRadii Top(float radius) => new(radius, radius, 0, 0);

    /// <summary>Square top corners and rounded bottom corners.</summary>
    public static CornerRadii Bottom(float radius) => new(0, 0, radius, radius);

    /// <summary>True when all four corners share the same radius.</summary>
    public bool IsUniform => TopLeft == TopRight && TopLeft == BottomRight && TopLeft == BottomLeft;

    /// <summary>True when any corner radius is greater than 0.</summary>
    public bool HasRadius => TopLeft > 0 || TopRight > 0 || BottomRight > 0 || BottomLeft > 0;

    /// <summary>The largest corner radius among the four corners.</summary>
    public float Max => MathF.Max(MathF.Max(TopLeft, TopRight), MathF.Max(BottomRight, BottomLeft));
}

/// <summary>How a <see cref="DrawBrush"/> paints a shape.</summary>
public enum DrawBrushKind : byte
{
    /// <summary>A single uniform colour.</summary>
    Solid,

    /// <summary>A linear colour gradient from <see cref="DrawBrush.StartColor"/> to <see cref="DrawBrush.EndColor"/>.</summary>
    LinearGradient,
}

/// <summary>
/// Explicit fill or border brush: either a solid colour or a two-stop linear gradient specified in normalized
/// 0..1 coordinates of the drawn shape's bounds. Construct explicitly with <see cref="Solid"/>,
/// <see cref="Vertical"/>, <see cref="Horizontal"/>, or <see cref="Linear"/>.
/// </summary>
public readonly record struct DrawBrush(
    DrawBrushKind Kind,
    DrawColor StartColor,
    DrawColor EndColor,
    float StartX = 0,
    float StartY = 0,
    float EndX = 0,
    float EndY = 1)
{
    /// <summary>Creates a solid-colour brush.</summary>
    public static DrawBrush Solid(DrawColor color) => new(DrawBrushKind.Solid, color, color, 0, 0, 0, 1);

    /// <summary>Creates a top-to-bottom linear gradient brush.</summary>
    public static DrawBrush Vertical(DrawColor top, DrawColor bottom) =>
        new(DrawBrushKind.LinearGradient, top, bottom, 0, 0, 0, 1);

    /// <summary>Creates a left-to-right linear gradient brush.</summary>
    public static DrawBrush Horizontal(DrawColor left, DrawColor right) =>
        new(DrawBrushKind.LinearGradient, left, right, 0, 0, 1, 0);

    /// <summary>Creates a linear gradient between two normalized points in the target shape's bounds (0..1).</summary>
    public static DrawBrush Linear(DrawColor start, DrawColor end, float startX, float startY, float endX, float endY) =>
        new(DrawBrushKind.LinearGradient, start, end, startX, startY, endX, endY);
}

/// <summary>How a filled <see cref="PathCommand"/> decides which areas are inside when figures overlap or cross.</summary>
public enum PathFillRule
{
    /// <summary>
    /// A point is inside when a line from it crosses the outline an odd number of times, so overlapping figures
    /// cut holes in each other. The default.
    /// </summary>
    EvenOdd,
    /// <summary>
    /// A point is inside when the outline winds around it a non-zero number of times, so overlapping figures
    /// drawn in the same direction fill solid.
    /// </summary>
    NonZero
}

/// <summary>
/// One segment of a <see cref="PathFigure"/>, drawn from where the previous segment ended (or from the figure's
/// <see cref="PathFigure.Start"/>). Coordinates are in logical units (DIPs).
/// </summary>
/// <remarks>
/// Use <see cref="LineToSegment"/>, <see cref="QuadraticBezierToSegment"/>, <see cref="CubicBezierToSegment"/> or
/// <see cref="ArcToSegment"/>; the renderer throws <see cref="NotSupportedException"/> for any other subclass.
/// Every coordinate must be finite, or drawing the frame throws <see cref="ArgumentOutOfRangeException"/>.
/// </remarks>
public abstract record PathSegment;

/// <summary>A straight line to a point.</summary>
/// <param name="X">End point's x in logical units (DIPs).</param>
/// <param name="Y">End point's y in logical units (DIPs).</param>
public sealed record LineToSegment(float X, float Y) : PathSegment;

/// <summary>A quadratic Bezier curve with one control point.</summary>
/// <param name="ControlX">Control point's x in logical units (DIPs).</param>
/// <param name="ControlY">Control point's y in logical units (DIPs).</param>
/// <param name="EndX">End point's x in logical units (DIPs).</param>
/// <param name="EndY">End point's y in logical units (DIPs).</param>
public sealed record QuadraticBezierToSegment(float ControlX, float ControlY, float EndX, float EndY) : PathSegment;

/// <summary>A cubic Bezier curve with two control points.</summary>
/// <param name="Control1X">First control point's x in logical units (DIPs).</param>
/// <param name="Control1Y">First control point's y in logical units (DIPs).</param>
/// <param name="Control2X">Second control point's x in logical units (DIPs).</param>
/// <param name="Control2Y">Second control point's y in logical units (DIPs).</param>
/// <param name="EndX">End point's x in logical units (DIPs).</param>
/// <param name="EndY">End point's y in logical units (DIPs).</param>
public sealed record CubicBezierToSegment(
    float Control1X, float Control1Y, float Control2X, float Control2Y, float EndX, float EndY) : PathSegment;

/// <summary>An elliptical arc to a point, like the arc command of SVG paths.</summary>
/// <remarks>
/// The radii must be finite and 0 or more and the rotation finite, or drawing the frame throws
/// <see cref="ArgumentOutOfRangeException"/>.
/// </remarks>
/// <param name="EndX">End point's x in logical units (DIPs).</param>
/// <param name="EndY">End point's y in logical units (DIPs).</param>
/// <param name="RadiusX">Horizontal radius of the ellipse in logical units (DIPs); 0 or more.</param>
/// <param name="RadiusY">Vertical radius of the ellipse in logical units (DIPs); 0 or more.</param>
/// <param name="RotationDegrees">How far the ellipse is rotated clockwise, in degrees.</param>
/// <param name="IsLargeArc">True to take the arc longer than 180 degrees; false (the default) for the shorter one.</param>
/// <param name="SweepClockwise">True (the default) to draw the arc clockwise; false for counterclockwise.</param>
public sealed record ArcToSegment(
    float EndX,
    float EndY,
    float RadiusX,
    float RadiusY,
    float RotationDegrees = 0,
    bool IsLargeArc = false,
    bool SweepClockwise = true) : PathSegment;

/// <summary>A single connected figure within a vector path.</summary>
/// <param name="Start">Where the figure begins, in logical units (DIPs); must be finite.</param>
/// <param name="Segments">The segments, each drawn from where the previous one ended.</param>
/// <param name="IsClosed">True (the default) to join the last point back to <paramref name="Start"/>.</param>
public sealed record PathFigure(DrawPoint Start, IReadOnlyList<PathSegment> Segments, bool IsClosed = true);

/// <summary>Base type of the renderer-neutral drawing commands that make up a frame.</summary>
/// <remarks>
/// <para>
/// Commands are drawn in list order, later ones on top, in the frame's logical units (DIPs). Apps normally get
/// commands from layout: <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/>
/// builds them from each element's <see cref="ElementOptions"/>. To draw something layout does not, override an
/// <see cref="ElementAspectRenderer"/> method, or add commands to the frame in
/// <c>WindowsUiWindow.PresentFrame</c>.
/// </para>
/// <para>
/// Only the command types in this library can be drawn: the renderer throws <see cref="NotSupportedException"/>
/// for a subclass of your own. Values are checked when the frame is drawn, not when a command is built, so a
/// non-finite coordinate, a negative size or an unbalanced clip throws on the UI thread while drawing.
/// </para>
/// </remarks>
public abstract record DrawCommand;

/// <summary>Stable arranged-element identity associated with a layout-produced draw command.</summary>
/// <param name="ElementPath">The <see cref="ArrangedElement.Path"/> of the element the command was made for.</param>
public readonly record struct DrawCommandSource(string ElementPath);

/// <summary>Fills a rectangle with rounded corners in one colour. Element backgrounds are drawn with it.</summary>
/// <param name="Bounds">The rectangle in logical units (DIPs).</param>
/// <param name="Radius">Corner radius in logical units (DIPs); 0 for square corners. Keep it finite and 0 or more.</param>
/// <param name="Color">The fill colour.</param>
public sealed record RoundedRectangleCommand(DrawRect Bounds, float Radius, DrawColor Color) : DrawCommand;

/// <summary>Stretches premultiplied BGRA pixels into logical destination bounds, using linear interpolation.</summary>
/// <remarks>
/// The image is stretched to fill <paramref name="Bounds"/> without keeping its aspect ratio. Bounds must be finite
/// with a width and height of 0 or more, or drawing throws <see cref="ArgumentOutOfRangeException"/>; empty bounds
/// draw nothing. The renderer keeps the GPU copy of recently drawn images, so reuse the same
/// <see cref="PixelImage"/> (or a <see cref="PixelSurface"/>) rather than making a new one every frame.
/// </remarks>
/// <param name="Bounds">Destination rectangle in logical units (DIPs).</param>
/// <param name="Image">The pixels to draw.</param>
public sealed record ImageCommand(DrawRect Bounds, PixelImage Image) : DrawCommand;

/// <summary>Draws a zero-copy GPU shared texture into logical destination bounds, using linear interpolation.</summary>
/// <remarks>
/// Draws the top-left <see cref="SharedTextureFrame.Width"/> by <see cref="SharedTextureFrame.Height"/> pixels of the
/// texture, stretched to <paramref name="Bounds"/>. Draws nothing when the surface holds no handle or the texture
/// cannot be opened (see <see cref="SharedTextureSurface.HasOpenFailure"/>). Bounds must be finite with a width
/// and height of 0 or more, or drawing throws <see cref="ArgumentOutOfRangeException"/>.
/// </remarks>
/// <param name="Bounds">Destination rectangle in logical units (DIPs).</param>
/// <param name="Texture">The frame to draw, from <see cref="SharedTextureSurface.Update"/>.</param>
public sealed record SharedTextureCommand(DrawRect Bounds, SharedTextureFrame Texture) : DrawCommand;

/// <summary>Draws a border of even width just inside a rectangle, with rounded corners. Element borders use it.</summary>
/// <remarks>
/// Bounds must be finite, and the radius and width finite and 0 or more, or drawing throws
/// <see cref="ArgumentOutOfRangeException"/> (rule SGUI007 catches constant <see cref="ElementBorder"/> values).
/// A width of half the shorter side or more fills the whole rectangle; a width of 0 draws nothing.
/// </remarks>
/// <param name="Bounds">The outer edge of the border in logical units (DIPs).</param>
/// <param name="Radius">Outer corner radius in logical units (DIPs); the inner corners follow it.</param>
/// <param name="Width">Border thickness in logical units (DIPs), measured inwards from <paramref name="Bounds"/>.</param>
/// <param name="Color">The border colour.</param>
public sealed record RoundedBorderCommand(DrawRect Bounds, float Radius, float Width, DrawColor Color) : DrawCommand;

/// <summary>A straight line segment in logical units (DIPs).</summary>
/// <remarks>
/// The end points must be finite and the width finite and above 0, or drawing throws
/// <see cref="ArgumentOutOfRangeException"/>. A width of 0 is not allowed here: leave the command out instead.
/// </remarks>
/// <param name="StartX">Start point's x in logical units (DIPs).</param>
/// <param name="StartY">Start point's y in logical units (DIPs).</param>
/// <param name="EndX">End point's x in logical units (DIPs).</param>
/// <param name="EndY">End point's y in logical units (DIPs).</param>
/// <param name="Width">Stroke width in logical units (DIPs); must be above 0.</param>
/// <param name="Color">The line colour.</param>
public sealed record LineSegmentCommand(
    float StartX, float StartY, float EndX, float EndY, float Width, DrawColor Color) : DrawCommand;

/// <summary>A filled and/or stroked ellipse inscribed in Bounds in logical units (DIPs).</summary>
/// <remarks>
/// Bounds must be finite with a width and height of 0 or more, and the stroke width finite and 0 or more when
/// <paramref name="Stroke"/> is set, or drawing throws <see cref="ArgumentOutOfRangeException"/>. Empty bounds
/// draw nothing.
/// </remarks>
/// <param name="Bounds">The rectangle the ellipse fits inside, in logical units (DIPs).</param>
/// <param name="Fill">The fill colour, or null for no fill.</param>
/// <param name="Stroke">The outline colour, or null for no outline.</param>
/// <param name="StrokeWidth">
/// Outline width in logical units (DIPs). The outline is centred on the ellipse's edge, so half of it falls outside
/// <paramref name="Bounds"/>. 0 draws no outline.
/// </param>
public sealed record EllipseCommand(
    DrawRect Bounds, DrawColor? Fill = null, DrawColor? Stroke = null, float StrokeWidth = 0) : DrawCommand;

/// <summary>A filled and/or stroked vector path composed of line, Bezier, and arc segments in logical units (DIPs).</summary>
/// <remarks>
/// <para>
/// Every coordinate must be finite, arc radii 0 or more, and the stroke width finite and 0 or more when
/// <paramref name="Stroke"/> is set, or drawing throws <see cref="ArgumentOutOfRangeException"/>.
/// </para>
/// <para>
/// Treat the <see cref="PathFigure"/> and segment lists as immutable once a command is drawn, and build new lists
/// for a changed shape. When deciding what to repaint, the renderer treats the same list instance as unchanged, so
/// editing a list in place can leave stale pixels on screen.
/// </para>
/// </remarks>
/// <param name="Figures">The figures that make up the path. An empty list draws nothing.</param>
/// <param name="Fill">The fill colour, or null for no fill.</param>
/// <param name="Stroke">The outline colour, or null for no outline.</param>
/// <param name="StrokeWidth">Outline width in logical units (DIPs), centred on the outline; 0 draws no outline.</param>
/// <param name="FillRule">How overlapping figures are filled; <see cref="PathFillRule.EvenOdd"/> by default.</param>
public sealed record PathCommand(
    IReadOnlyList<PathFigure> Figures,
    DrawColor? Fill = null,
    DrawColor? Stroke = null,
    float StrokeWidth = 0,
    PathFillRule FillRule = PathFillRule.EvenOdd) : DrawCommand;

/// <summary>Begins a scoped axis-aligned drawing clip in logical units (DIPs).</summary>
/// <remarks>
/// Commands after it are cut off at <paramref name="Bounds"/> until the matching <see cref="PopClipCommand"/>.
/// Clips nest. Every push needs a pop later in the same frame: a frame that ends with a clip open, or pops one that
/// was never pushed, throws <see cref="InvalidOperationException"/>. Bounds must be finite with a width and height
/// of 0 or more, or it throws <see cref="ArgumentOutOfRangeException"/>. Layout adds these for elements with
/// <see cref="ElementOptions.Clip"/>.
/// </remarks>
/// <param name="Bounds">The clip rectangle in logical units (DIPs).</param>
public sealed record PushClipCommand(DrawRect Bounds) : DrawCommand;

/// <summary>Ends the most recently opened drawing clip.</summary>
/// <remarks>Must follow a <see cref="PushClipCommand"/> in the same frame, or drawing throws <see cref="InvalidOperationException"/>.</remarks>
public sealed record PopClipCommand : DrawCommand;

/// <summary>Draws text inside a box: wrapped over lines, or on one line that ends with an ellipsis when it is too long.</summary>
/// <remarks>
/// <paramref name="Style"/> needs a family, a finite size above 0 and a weight from 1 through 999, or drawing
/// throws <see cref="ArgumentOutOfRangeException"/> (rule SGUI007). Layout builds these from
/// <see cref="ElementOptions.Text"/>, inset by the element's padding.
/// </remarks>
/// <param name="Text">The text to draw.</param>
/// <param name="Style">Font family, size and weight.</param>
/// <param name="Bounds">The box in logical units (DIPs); text outside it is clipped.</param>
/// <param name="Wrap">True to wrap over lines; false for one line ending with an ellipsis.</param>
/// <param name="Color">The text colour.</param>
/// <param name="CacheBitmap">
/// True to draw from a GPU cache of rasterized glyphs, which suits short labels drawn every frame. Has no effect
/// when <paramref name="Runs"/> is set. Newly cached text can be missing for a frame or two while the cache fills.
/// </param>
/// <param name="Runs">Styled ranges of the text (colour, weight, italic, underline, strikethrough, background), or null.</param>
public sealed record TextBoxCommand(
    string Text,
    TextStyle Style,
    DrawRect Bounds,
    bool Wrap,
    DrawColor Color,
    bool CacheBitmap = false,
    TextRuns? Runs = null)
    : DrawCommand;

/// <summary>Renders an editor snapshot with clipped text, selection, caret, and optional scroll thumb.</summary>
/// <remarks>Layout builds these from <see cref="ElementOptions.EditableText"/>; the snapshot's appearance sets the background and border.</remarks>
/// <param name="Bounds">The editor's outer box in logical units (DIPs), background and border included.</param>
/// <param name="Snapshot">The editor state to draw, from <see cref="TextEditor.Snapshot(bool)"/>.</param>
public sealed record TextEditorCommand(DrawRect Bounds, TextEditorSnapshot Snapshot) : DrawCommand;

/// <summary>Fills a rectangle with independent corner radii using a solid or linear-gradient <see cref="DrawBrush"/>.</summary>
/// <param name="Bounds">The rectangle in logical units (DIPs).</param>
/// <param name="Corners">The corner radii in logical units (DIPs).</param>
/// <param name="Brush">The fill brush.</param>
public sealed record LinearGradientRectCommand(DrawRect Bounds, CornerRadii Corners, DrawBrush Brush) : DrawCommand;

/// <summary>Draws an inner border with independent corner radii using a solid or linear-gradient <see cref="DrawBrush"/>
/// (for example, an overhead top-edge specular rim fading to a quiet bottom edge).</summary>
/// <param name="Bounds">The outer edge of the border in logical units (DIPs).</param>
/// <param name="Corners">The outer corner radii in logical units (DIPs).</param>
/// <param name="Width">Border thickness in logical units (DIPs), measured inwards.</param>
/// <param name="Brush">The stroke brush.</param>
public sealed record GradientBorderCommand(DrawRect Bounds, CornerRadii Corners, float Width, DrawBrush Brush) : DrawCommand;

/// <summary>Draws a soft elevation drop shadow behind a rounded rectangle.</summary>
/// <param name="Bounds">The caster rectangle in logical units (DIPs).</param>
/// <param name="Corners">The caster corner radii in logical units (DIPs).</param>
/// <param name="OffsetX">Horizontal shadow offset in logical units (DIPs).</param>
/// <param name="OffsetY">Vertical shadow offset in logical units (DIPs).</param>
/// <param name="BlurRadius">Softness blur radius in logical units (DIPs); 0 or more.</param>
/// <param name="Spread">Expands (positive) or contracts (negative) the shadow box before blurring, in DIPs.</param>
/// <param name="Color">The shadow colour and opacity.</param>
public sealed record BoxShadowCommand(
    DrawRect Bounds,
    CornerRadii Corners,
    float OffsetX,
    float OffsetY,
    float BlurRadius,
    float Spread,
    DrawColor Color) : DrawCommand;

/// <summary>Begins a scoped rounded-rectangle drawing clip in logical units (DIPs), closed by <see cref="PopClipCommand"/>.</summary>
/// <param name="Bounds">The clip rectangle in logical units (DIPs).</param>
/// <param name="Corners">The clip corner radii in logical units (DIPs).</param>
public sealed record PushRoundedClipCommand(DrawRect Bounds, CornerRadii Corners) : DrawCommand;

internal static class DrawingClipScope
{
    [ThreadStatic]
    private static List<bool>? scopes;

    /// <summary>
    /// Checks that clip and transform scopes are balanced and nest inside each other, and that their values are
    /// finite.
    /// </summary>
    public static void Validate(IReadOnlyList<DrawCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        List<bool> open = scopes ??= [];
        open.Clear();
        for (int index = 0; index < commands.Count; index++)
        {
            switch (commands[index])
            {
                case PushClipCommand clip:
                    ValidateClipBounds(clip.Bounds);
                    open.Add(false);
                    break;

                case PushRoundedClipCommand roundedClip:
                    ValidateClipBounds(roundedClip.Bounds);
                    open.Add(false);
                    break;

                case PopClipCommand:
                    if (open.Count == 0)
                    {
                        throw new InvalidOperationException("A drawing clip cannot be closed before it is opened.");
                    }

                    if (open[^1])
                    {
                        throw new InvalidOperationException(
                            "A drawing clip was closed while a transform opened inside it was still open.");
                    }

                    open.RemoveAt(open.Count - 1);
                    break;

                case PushTransformCommand transform:
                    if (!TransformMath.IsFinite(transform.Matrix) || !float.IsFinite(transform.Origin.X) ||
                        !float.IsFinite(transform.Origin.Y) || !TransformMath.IsFinite(transform.Effective))
                    {
                        throw new ArgumentOutOfRangeException(nameof(commands),
                            "A transform's matrix and origin must be finite.");
                    }

                    open.Add(true);
                    break;

                case PopTransformCommand:
                    if (open.Count == 0)
                    {
                        throw new InvalidOperationException("A transform cannot be closed before it is opened.");
                    }

                    if (!open[^1])
                    {
                        throw new InvalidOperationException(
                            "A transform was closed while a drawing clip opened inside it was still open.");
                    }

                    open.RemoveAt(open.Count - 1);
                    break;
            }
        }

        if (open.Count != 0)
        {
            bool transformOpen = open.Contains(true);
            open.Clear();
            throw new InvalidOperationException(transformOpen
                ? "Every transform must be closed before the frame ends."
                : "Every drawing clip must be closed before the frame ends.");
        }
    }

    private static void ValidateClipBounds(DrawRect bounds)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds),
                "Clip bounds must be finite with non-negative dimensions and finite edges.");
        }
    }
}
