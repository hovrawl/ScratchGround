using ScratchGround;
using ScratchGround.Designer.Style;
using ScratchGround.Kit;
using ScratchGround.Style;

namespace ScratchGround.Designer.Shell;

/// <summary>Marks a button that is drawn from a painted picture (<c>ScratchGround.Style</c>) instead of its flat fill.</summary>
/// <param name="Frame">The painted button, from <see cref="DesignerPaint.Button"/>.</param>
internal sealed record DesignerPaintAspect(SlicedFrame Frame) : IElementPaintAspect;

/// <summary>Draws a slider: a track, the part between zero and the value in the accent colour, and a painted thumb.</summary>
/// <param name="Fraction">Where the thumb is, from 0 at the left to 1.</param>
/// <param name="Zero">Where the coloured part starts: 0, or part way along for a value that goes both ways.</param>
/// <param name="Track">The track's fill.</param>
/// <param name="Edge">The track's border.</param>
/// <param name="Fill">The coloured part's fill.</param>
/// <param name="Thumb">The thumb, painted like a button.</param>
/// <param name="ThumbWidth">The thumb's width.</param>
/// <param name="ThumbHeight">The thumb's height.</param>
internal sealed record DesignerSliderAspect(float Fraction, float Zero, DrawColor Track, DrawColor Edge, DrawColor Fill,
    SlicedFrame Thumb, float ThumbWidth, float ThumbHeight) : IElementPaintAspect
{
    private const float TrackHeight = 6;

    /// <summary>The middle of the thumb for a place along the slider, which keeps the thumb inside its bounds.</summary>
    internal static float ThumbCentre(DrawRect bounds, float fraction, float thumbWidth) =>
        bounds.X + thumbWidth / 2 + fraction * MathF.Max(0, bounds.Width - thumbWidth);

    internal IReadOnlyList<DrawCommand> Commands(DrawRect bounds)
    {
        float middle = bounds.Y + bounds.Height / 2;
        var track = new DrawRect(bounds.X, middle - TrackHeight / 2, bounds.Width, TrackHeight);
        float at = ThumbCentre(bounds, Fraction, ThumbWidth);
        float from = Zero <= 0 ? bounds.X : ThumbCentre(bounds, Zero, ThumbWidth);
        return
        [
            new RoundedRectangleCommand(track, TrackHeight / 2, Track),
            new RoundedRectangleCommand(track with { X = MathF.Min(from, at), Width = MathF.Abs(at - from) }, TrackHeight / 2, Fill),
            new RoundedBorderCommand(track, TrackHeight / 2, 1, Edge),
            .. Thumb.Commands(new DrawRect(at - ThumbWidth / 2, middle - ThumbHeight / 2, ThumbWidth, ThumbHeight))
        ];
    }
}

/// <summary>Draws one of a style's own pieces as large as fits an element, for picking it by how it looks.</summary>
/// <param name="Pieces">The painted pieces.</param>
/// <param name="Piece">Which one.</param>
/// <param name="PixelScale">The screen's pixels per logical unit.</param>
internal sealed record DesignerPieceAspect(StylePieces Pieces, StylePiece Piece, float PixelScale) : IElementPaintAspect
{
    internal IEnumerable<DrawCommand> Commands(DrawRect bounds)
    {
        // Room for the shadow, and small pieces aren't blown up.
        const float Around = 5;
        float k = MathF.Min(1, MathF.Min((bounds.Width - 2 * Around) / Piece.Width, (bounds.Height - 2 * Around) / Piece.Height));
        if (k <= 0)
        {
            return [];
        }

        float screen = MathF.Max(PixelScale, 0.5f);
        float Snap(float v) => MathF.Round(v * screen) / screen;
        return PieceCanvas.Picture(Pieces, Piece, new DrawPoint(Snap(bounds.X + (bounds.Width - Piece.Width * k) / 2),
            Snap(bounds.Y + (bounds.Height - Piece.Height * k) / 2)), k, screen);
    }
}

/// <summary>The Kit's renderer, which also draws painted buttons, sliders and pieces.</summary>
internal sealed class DesignerAspectRenderer : KitAspectRenderer
{
    public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        foreach (IElementPaintAspect aspect in element.Options.PaintAspects)
        {
            if (aspect is DesignerPaintAspect painted)
            {
                return painted.Frame.Commands(element.Bounds);
            }

            if (aspect is DesignerSliderAspect slider)
            {
                return slider.Commands(element.Bounds);
            }

            if (aspect is DesignerPieceAspect piece)
            {
                return [.. base.CreateBackgroundCommands(element), .. piece.Commands(element.Bounds)];
            }
        }

        return base.CreateBackgroundCommands(element);
    }

    // A painted button has its border in the picture.
    public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element) =>
        element.Options.PaintAspects.Any(aspect => aspect is DesignerPaintAspect) ? [] : base.CreateBorderCommands(element);
}

/// <summary>
/// Paints the Designer's buttons from their flat colours with <c>ScratchGround.Style</c>'s layers: a soft shadow, the
/// border, a gentle gradient and a light top edge. Every button has the same shape and finish, so only the colour says
/// which one matters. A setting that is on is painted pushed in. Each look is painted once per screen density and kept.
/// </summary>
internal sealed class DesignerPaint
{
    private const int Outset = 3;
    private const int Middle = 4;

    private readonly Dictionary<Key, DesignerPaintAspect> frames = [];

    private readonly record struct Key(DrawColor Fill, DrawColor Border, float Height, float Radius, bool Sunken, float PixelScale);

    /// <summary>The painted button for a flat one.</summary>
    /// <param name="fill">Its fill.</param>
    /// <param name="border">Its border.</param>
    /// <param name="height">Its height.</param>
    /// <param name="radius">Its corner radius.</param>
    /// <param name="sunken">Pushed in, for a setting that is on.</param>
    /// <param name="pixelScale">The screen's pixels per logical unit.</param>
    /// <returns>The aspect that draws it at any width.</returns>
    internal DesignerPaintAspect Button(DrawColor fill, DrawColor border, float height, float radius, bool sunken, float pixelScale)
    {
        var key = new Key(fill, border, height, radius, sunken, pixelScale);
        if (frames.TryGetValue(key, out DesignerPaintAspect? painted))
        {
            return painted;
        }

        // A browser page that is zoomed step by step asks for a new density each time; keep only a few sets.
        if (frames.Count >= 64)
        {
            frames.Clear();
        }

        // Painted at the screen's own density, so its edges are as sharp as everything else's.
        return frames[key] = new DesignerPaintAspect(Paint(key, Math.Clamp(pixelScale, 1, 4)).ForPixelScale(MathF.Max(pixelScale, 0.5f)));
    }

    private static SlicedFrame Paint(Key key, float k)
    {
        int outset = (int)MathF.Ceiling(Outset * k), corner = (int)MathF.Ceiling((key.Radius + 1) * k);
        int width = 2 * corner + Middle, height = Math.Max(4, (int)MathF.Round(key.Height * k));
        var buffer = new PaintBuffer(width + 2 * outset, height + 2 * outset);
        var shape = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox, key.Radius * k), outset, outset, width, height);
        float luminance = 0.2126f * key.Fill.R + 0.7152f * key.Fill.G + 0.0722f * key.Fill.B;
        bool pale = luminance > 0.6f;
        DrawColor white = new(1, 1, 1), black = new(0, 0, 0);
        DrawColor raised = PaintLayers.Lerp(key.Fill, white, pale ? 0.75f : 0.09f);
        DrawColor deep = PaintLayers.Lerp(key.Fill, black, pale ? 0.02f : 0.12f);
        if (!key.Sunken)
        {
            PaintLayers.Shadow(buffer, shape, 0, 1 * k, 1.2f * k, new DrawColor(0, 0, 0, pale ? 0.16f : 0.30f));
        }

        PaintLayers.Fill(buffer, shape, key.Border);
        PaintLayers.VerticalGradient(buffer, shape, key.Sunken ? deep : raised, key.Sunken ? key.Fill : deep,
            outset, outset + (key.Sunken ? height * 0.4f : height), inset: k);
        // Light catches the top edge of a raised button; a pushed-in one has its shade there instead.
        PaintLayers.InnerRim(buffer, shape, k,
            key.Sunken ? new DrawColor(0, 0, 0, 0.22f) : new DrawColor(1, 1, 1, pale ? 0.9f : 0.16f),
            outset + 2 * k, 3 * k, inset: k);
        int side = outset + corner, half = outset + height / 2;
        return new SlicedFrame(new StyleFrameKey(StyleRecipeKind.Button, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium),
            buffer.ToPixelImage(), k, StyleSlicing.Horizontal, new PixelInsets(side, half, side, buffer.Height - half - 1),
            new PixelInsets(outset, outset, outset, outset), default, tileX: false, tileY: false);
    }
}
