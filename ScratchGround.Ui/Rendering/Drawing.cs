namespace ScratchGround;

/// <summary>Straight-alpha RGBA channels in the range 0..1; conversion is the renderer's responsibility.</summary>
public readonly record struct DrawColor(float R, float G, float B, float A = 1);

/// <summary>A rectangle in logical units (DIPs), with no rounding to physical pixels.</summary>
public readonly record struct DrawRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
}

public abstract record DrawCommand;

/// <summary>Stable arranged-element identity associated with a layout-produced draw command.</summary>
public readonly record struct DrawCommandSource(string ElementPath);

public sealed record RoundedRectangleCommand(DrawRect Bounds, float Radius, DrawColor Color) : DrawCommand;

/// <summary>Stretches premultiplied BGRA pixels into logical destination bounds, using linear interpolation.</summary>
public sealed record ImageCommand(DrawRect Bounds, PixelImage Image) : DrawCommand;

/// <summary>A uniform border entirely inside Bounds; Radius is the outer corner radius, all in DIPs.</summary>
public sealed record RoundedBorderCommand(DrawRect Bounds, float Radius, float Width, DrawColor Color) : DrawCommand;

/// <summary>A straight line segment in logical units (DIPs).</summary>
public sealed record LineSegmentCommand(
    float StartX, float StartY, float EndX, float EndY, float Width, DrawColor Color) : DrawCommand;

/// <summary>Begins a scoped axis-aligned drawing clip in logical units (DIPs).</summary>
public sealed record PushClipCommand(DrawRect Bounds) : DrawCommand;

/// <summary>Ends the most recently opened drawing clip.</summary>
public sealed record PopClipCommand : DrawCommand;

/// <summary>Text clipped to Bounds: wrap over lines, or use one line with end ellipsis.</summary>
public sealed record TextBoxCommand(string Text, TextStyle Style, DrawRect Bounds, bool Wrap, DrawColor Color)
    : DrawCommand;

/// <summary>Renders an editor snapshot with clipped text, selection, caret, and optional scroll thumb.</summary>
public sealed record TextEditorCommand(DrawRect Bounds, TextEditorSnapshot Snapshot) : DrawCommand;

internal static class DrawingClipScope
{
    public static void Validate(IReadOnlyList<DrawCommand> commands)
    {
        ArgumentNullException.ThrowIfNull(commands);
        int depth = 0;
        foreach (DrawCommand command in commands)
        {
            switch (command)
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