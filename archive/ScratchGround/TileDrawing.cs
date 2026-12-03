namespace ScratchGround;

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