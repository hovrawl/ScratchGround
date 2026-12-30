namespace ScratchGround.Style;

/// <summary>Where one piece of a nine-slice frame is drawn.</summary>
/// <param name="Piece">Which piece: 0 to 8, left to right then top to bottom (0 top-left, 4 centre, 8 bottom-right).</param>
/// <param name="Bounds">Where it goes, in logical units.</param>
public readonly record struct SlicePlacement(int Piece, DrawRect Bounds);

/// <summary>
/// The pure geometry of nine-slice drawing: given a frame's slices and the rectangle to fill, where each piece goes.
/// </summary>
/// <remarks>
/// <para>A frame is cut into a 3 by 3 grid at its slice insets. The four corners keep their size. The pieces between
/// corners fill the space left: stretched, or repeated at their own size when the frame tiles that way (the last
/// repeat is cut off by a clip). When the rectangle is smaller than the two corners together, the corners shrink in
/// proportion and the middle disappears, so a frame never draws outside its rectangle.</para>
/// <para>Sizes in the picture are device pixels; the rectangle is logical units. Dividing by the frame's scale turns
/// one into the other, so a frame painted for 2x draws its corners at half their pixel size in logical units.</para>
/// </remarks>
public static class NineSlice
{
    /// <summary>The source rectangles of the nine pieces in a picture, in pixels; zero-sized pieces have 0 width or height.</summary>
    /// <param name="width">The picture's width.</param>
    /// <param name="height">The picture's height.</param>
    /// <param name="slices">The slice insets.</param>
    /// <returns>Nine (x, y, width, height) rectangles, left to right then top to bottom.</returns>
    /// <exception cref="ArgumentException">The insets don't fit in the picture.</exception>
    public static (int X, int Y, int Width, int Height)[] SourcePieces(int width, int height, PixelInsets slices)
    {
        if (slices.Left < 0 || slices.Right < 0 || slices.Top < 0 || slices.Bottom < 0 ||
            slices.Left + slices.Right > width || slices.Top + slices.Bottom > height)
        {
            throw new ArgumentException("The slice insets must fit inside the picture.", nameof(slices));
        }

        int[] xs = [0, slices.Left, width - slices.Right, width];
        int[] ys = [0, slices.Top, height - slices.Bottom, height];
        var pieces = new (int, int, int, int)[9];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                pieces[row * 3 + column] = (xs[column], ys[row], xs[column + 1] - xs[column], ys[row + 1] - ys[row]);
            }
        }

        return pieces;
    }

    /// <summary>Where each piece is drawn to fill a rectangle.</summary>
    /// <param name="target">The rectangle to fill, in logical units (already grown by the frame's outset).</param>
    /// <param name="imageWidth">The picture's width in pixels.</param>
    /// <param name="imageHeight">The picture's height in pixels.</param>
    /// <param name="slices">The slice insets in pixels.</param>
    /// <param name="scale">Pixels per logical unit; above 0.</param>
    /// <param name="tileX">Repeat the middle column's pieces across.</param>
    /// <param name="tileY">Repeat the middle row's pieces down.</param>
    /// <param name="clips">Receives, per placement, the rectangle it must be clipped to (or null when it fits).</param>
    /// <returns>The placements, in drawing order; pieces of no size are left out.</returns>
    public static IReadOnlyList<SlicePlacement> Place(DrawRect target, int imageWidth, int imageHeight, PixelInsets slices,
        float scale, bool tileX, bool tileY, out IReadOnlyList<DrawRect?> clips)
    {
        if (!(scale > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale must be above 0.");
        }

        var placements = new List<SlicePlacement>();
        var clipList = new List<DrawRect?>();
        clips = clipList;
        if (!(target.Width > 0) || !(target.Height > 0))
        {
            return placements;
        }

        (float[] xs, float[] tileWidths) = Axis(target.X, target.Width, slices.Left, slices.Right,
            imageWidth - slices.Left - slices.Right, scale);
        (float[] ys, float[] tileHeights) = Axis(target.Y, target.Height, slices.Top, slices.Bottom,
            imageHeight - slices.Top - slices.Bottom, scale);
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                var cell = new DrawRect(xs[column], ys[row], xs[column + 1] - xs[column], ys[row + 1] - ys[row]);
                if (cell.Width <= 0 || cell.Height <= 0)
                {
                    continue;
                }

                bool repeatX = tileX && column == 1 && tileWidths[1] > 0;
                bool repeatY = tileY && row == 1 && tileHeights[1] > 0;
                float stepX = repeatX ? tileWidths[1] : cell.Width;
                float stepY = repeatY ? tileHeights[1] : cell.Height;
                int countX = repeatX ? (int)MathF.Ceiling(cell.Width / stepX - 1e-4f) : 1;
                int countY = repeatY ? (int)MathF.Ceiling(cell.Height / stepY - 1e-4f) : 1;
                bool overflows = countX * stepX > cell.Width + 1e-3f || countY * stepY > cell.Height + 1e-3f;
                for (int j = 0; j < countY; j++)
                {
                    for (int i = 0; i < countX; i++)
                    {
                        placements.Add(new SlicePlacement(row * 3 + column,
                            new DrawRect(cell.X + i * stepX, cell.Y + j * stepY, stepX, stepY)));
                        clipList.Add(overflows ? cell : null);
                    }
                }
            }
        }

        return placements;
    }

    /// <summary>One axis: the four edges of the three columns (or rows), and each piece's natural size.</summary>
    private static (float[] Edges, float[] Natural) Axis(float start, float length, int before, int after, int middle,
        float scale)
    {
        float b = before / scale, a = after / scale;
        if (b + a > length)
        {
            float shrink = length / (b + a);
            b *= shrink;
            a *= shrink;
        }

        return ([start, start + b, start + length - a, start + length], [b, middle / scale, a]);
    }
}

/// <summary>
/// A painted frame cut into its nine pieces, ready to draw at any size with <see cref="Commands"/>.
/// </summary>
/// <remarks>
/// The pieces are separate <see cref="PixelImage"/>s because an <see cref="ImageCommand"/> always draws a whole image.
/// Keep one instance per frame and reuse it, so the host uploads each piece once.
/// </remarks>
public sealed class SlicedFrame
{
    private readonly PixelImage?[] pieces;

    /// <summary>Cuts a painted frame.</summary>
    /// <param name="frame">The frame.</param>
    public SlicedFrame(PaintedFrame frame)
        : this(frame.Key, frame.Image, frame.Scale, frame.Slicing, frame.Slices, frame.Outset, frame.ContentPadding,
            frame.TileX, frame.TileY)
    {
    }

    /// <summary>Cuts a picture with the given slices.</summary>
    /// <param name="key">What it is.</param>
    /// <param name="image">The picture.</param>
    /// <param name="scale">Pixels per logical unit.</param>
    /// <param name="slicing">How it is cut.</param>
    /// <param name="slices">Slice insets, in pixels.</param>
    /// <param name="outset">How far the picture reaches past the component, in pixels.</param>
    /// <param name="contentPadding">Where content goes inside the component, in pixels.</param>
    /// <param name="tileX">Repeat the middle across.</param>
    /// <param name="tileY">Repeat the middle down.</param>
    public SlicedFrame(StyleFrameKey key, PixelImage image, float scale, StyleSlicing slicing, PixelInsets slices,
        PixelInsets outset, PixelInsets contentPadding, bool tileX, bool tileY)
    {
        ArgumentNullException.ThrowIfNull(image);
        Key = key;
        Scale = scale;
        Slicing = slicing;
        Slices = slices;
        Outset = outset;
        ContentPadding = contentPadding;
        TileX = tileX;
        TileY = tileY;
        Width = image.Width;
        Height = image.Height;
        PixelScale = scale;
        pieces = new PixelImage?[9];
        if (slicing == StyleSlicing.Whole)
        {
            pieces[4] = image;
            return;
        }

        var source = NineSlice.SourcePieces(image.Width, image.Height, slices);
        ReadOnlySpan<byte> pixels = image.Pixels;
        for (int i = 0; i < 9; i++)
        {
            (int x, int y, int w, int h) = source[i];
            if (w <= 0 || h <= 0)
            {
                continue;
            }

            var bytes = new byte[w * h * 4];
            for (int row = 0; row < h; row++)
            {
                pixels.Slice(((y + row) * image.Width + x) * 4, w * 4).CopyTo(bytes.AsSpan(row * w * 4));
            }

            pieces[i] = new PixelImage(w, h, bytes);
        }
    }

    private SlicedFrame(SlicedFrame from, float pixelScale)
    {
        Key = from.Key;
        Scale = from.Scale;
        Slicing = from.Slicing;
        Slices = from.Slices;
        Outset = from.Outset;
        ContentPadding = from.ContentPadding;
        TileX = from.TileX;
        TileY = from.TileY;
        Width = from.Width;
        Height = from.Height;
        PixelScale = pixelScale;
        pieces = from.pieces;
    }

    /// <summary>What it is.</summary>
    public StyleFrameKey Key { get; }
    /// <summary>Pixels per logical unit.</summary>
    public float Scale { get; }
    /// <summary>How it is cut.</summary>
    public StyleSlicing Slicing { get; }
    /// <summary>Slice insets, in pixels.</summary>
    public PixelInsets Slices { get; }
    /// <summary>How far the picture reaches past the component (shadow room), in pixels.</summary>
    public PixelInsets Outset { get; }
    /// <summary>Where content belongs inside the component, in pixels.</summary>
    public PixelInsets ContentPadding { get; }
    /// <summary>
    /// The screen's pixels per logical unit, which <see cref="Commands"/> snaps every piece's edges to. It starts as
    /// <see cref="Scale"/>; <see cref="StyleAtlas.TryGetFrame"/> sets it to the density asked for.
    /// </summary>
    /// <remarks>
    /// Each piece is its own picture, so a piece drawn at a fractional pixel has soft edges, and two soft edges side by
    /// side let the background show through as a faint line between them. Snapping puts every edge on a whole screen
    /// pixel, so neighbouring pieces meet exactly.
    /// </remarks>
    public float PixelScale { get; }

    /// <summary>The same frame and pieces, snapped to a screen with <paramref name="pixelScale"/> pixels per logical
    /// unit.</summary>
    /// <param name="pixelScale">The screen's pixels per logical unit; above 0.</param>
    /// <returns>A frame that shares this one's pieces.</returns>
    public SlicedFrame ForPixelScale(float pixelScale)
    {
        if (!(pixelScale > 0) || !float.IsFinite(pixelScale))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelScale), pixelScale, "The pixel scale must be above 0.");
        }

        return pixelScale == PixelScale ? this : new SlicedFrame(this, pixelScale);
    }

    /// <summary>Whether the middle repeats across.</summary>
    public bool TileX { get; }
    /// <summary>Whether the middle repeats down.</summary>
    public bool TileY { get; }
    /// <summary>The whole picture's width in pixels.</summary>
    public int Width { get; }
    /// <summary>The whole picture's height in pixels.</summary>
    public int Height { get; }

    /// <summary>One piece (0 to 8, left to right then top to bottom), or null if it has no size.</summary>
    /// <param name="index">The piece.</param>
    /// <returns>Its picture.</returns>
    public PixelImage? Piece(int index) => pieces[index];

    /// <summary>The component's natural size at this frame's size class, in logical units (without the outset).</summary>
    public (float Width, float Height) NaturalSize =>
        ((Width - Outset.Left - Outset.Right) / Scale, (Height - Outset.Top - Outset.Bottom) / Scale);

    /// <summary>Where content goes inside a component drawn at <paramref name="bounds"/>.</summary>
    /// <param name="bounds">The component's bounds, in logical units.</param>
    /// <returns>The content rectangle.</returns>
    public DrawRect ContentBounds(DrawRect bounds)
    {
        float l = ContentPadding.Left / Scale, t = ContentPadding.Top / Scale;
        float r = ContentPadding.Right / Scale, b = ContentPadding.Bottom / Scale;
        return new DrawRect(bounds.X + l, bounds.Y + t, MathF.Max(0, bounds.Width - l - r), MathF.Max(0, bounds.Height - t - b));
    }

    /// <summary>The draw commands for a component at <paramref name="bounds"/>: the frame, grown by its outset.</summary>
    /// <param name="bounds">The component's bounds, in logical units.</param>
    /// <returns>Image commands, with clips around repeated pieces that would overrun; empty for empty bounds.</returns>
    public IReadOnlyList<DrawCommand> Commands(DrawRect bounds)
    {
        if (!(bounds.Width > 0) || !(bounds.Height > 0) || !float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y))
        {
            return [];
        }

        var target = new DrawRect(bounds.X - Outset.Left / Scale, bounds.Y - Outset.Top / Scale,
            bounds.Width + (Outset.Left + Outset.Right) / Scale, bounds.Height + (Outset.Top + Outset.Bottom) / Scale);
        target = Snap(target);
        if (Slicing == StyleSlicing.Whole)
        {
            return [new ImageCommand(target, pieces[4]!)];
        }

        IReadOnlyList<SlicePlacement> placements =
            NineSlice.Place(target, Width, Height, Slices, Scale, TileX, TileY, out IReadOnlyList<DrawRect?> clips);
        var commands = new List<DrawCommand>(placements.Count + 4);
        DrawRect? open = null;
        for (int i = 0; i < placements.Count; i++)
        {
            if (pieces[placements[i].Piece] is not { } piece)
            {
                continue;
            }

            if (clips[i] != open)
            {
                if (open is not null)
                {
                    commands.Add(new PopClipCommand());
                }

                if (clips[i] is { } clip)
                {
                    commands.Add(new PushClipCommand(Snap(clip)));
                }

                open = clips[i];
            }

            commands.Add(new ImageCommand(Snap(placements[i].Bounds), piece));
        }

        if (open is not null)
        {
            commands.Add(new PopClipCommand());
        }

        return commands;
    }

    /// <summary>Moves each edge to the nearest whole screen pixel. Two pieces that share an edge get the same one.</summary>
    private DrawRect Snap(DrawRect r)
    {
        float k = PixelScale;
        float x0 = MathF.Round(r.X * k) / k, y0 = MathF.Round(r.Y * k) / k;
        float x1 = MathF.Round(r.Right * k) / k, y1 = MathF.Round(r.Bottom * k) / k;
        return new DrawRect(x0, y0, x1 - x0, y1 - y0);
    }
}
