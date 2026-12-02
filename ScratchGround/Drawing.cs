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

/// <summary>A uniform border entirely inside Bounds; Radius is the outer corner radius, all in DIPs.</summary>
public sealed record RoundedBorderCommand(DrawRect Bounds, float Radius, float Width, DrawColor Color) : DrawCommand;

/// <summary>Text clipped to Bounds: wrap over lines, or use one line with end ellipsis.</summary>
public sealed record TextBoxCommand(string Text, TextStyle Style, DrawRect Bounds, bool Wrap, DrawColor Color) : DrawCommand;

/// <summary>Resting drawing commands for the dock's tiles, independent of the drawing backend.</summary>
public static class TileDrawing
{
    public static IReadOnlyList<DrawCommand> Build(
        DrawRect area,
        TextStyle style,
        IReadOnlyList<DrawColor> colors,
        IReadOnlyList<(string Text, bool Wrap)> labels)
    {
        if (colors.Count == 0)
        {
            throw new ArgumentException("The tile color palette must not be empty.", nameof(colors));
        }

        if (labels.Count == 0)
        {
            throw new ArgumentException("The tile label palette must not be empty.", nameof(labels));
        }

        const float tileWidth = 150;
        const float tileHeight = 100;
        const float gap = 16;
        const float inset = 10;

        if (area.Width < tileWidth || area.Height < tileHeight)
        {
            return [];
        }

        List<DrawCommand> commands = [];
        int index = 0;
        for (float y = 0; y + tileHeight <= area.Height; y += tileHeight + gap)
        {
            for (float x = 0; x + tileWidth <= area.Width; x += tileWidth + gap)
            {
                DrawRect bounds = new(area.X + x, area.Y + y, tileWidth, tileHeight);
                commands.Add(new RoundedRectangleCommand(bounds, 12, colors[index % colors.Count]));

                (string text, bool wrap) = labels[index % labels.Count];
                DrawRect textBounds = new(bounds.X + inset, bounds.Y + inset,
                    tileWidth - 2 * inset, tileHeight - 2 * inset);
                commands.Add(new TextBoxCommand(text, style, textBounds, wrap, new DrawColor(.07f, .09f, .12f)));
                index++;
            }
        }

        return commands;
    }
}
