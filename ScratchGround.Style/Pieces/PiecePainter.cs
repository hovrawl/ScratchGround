namespace ScratchGround.Style;

/// <summary>Paints a <see cref="StylePiece"/> for a size.</summary>
/// <remarks>
/// <para>
/// A picture as big as the piece is only needed where something in it changes all the way across or down. Usually the
/// middle is the same from one column to the next, so the painter leaves most of it out and the frame repeats it: see
/// <see cref="Plan"/>. That keeps a wide panel as quick to paint as a narrow one, and lets one picture serve every width.
/// </para>
/// <para>The same piece, theme and size always give the same picture.</para>
/// </remarks>
public static class PiecePainter
{
    // The middle that is kept to repeat: a few pixels of plain colour, or enough dots that it isn't cut into crumbs.
    private const float PlainMiddle = 4, DottedMiddle = 48;
    // Soft edges reach about a pixel past the numbers they come from.
    private const float Spare = 2;

    /// <summary>How a piece is painted for a size: the picture's box, and the parts of it that repeat.</summary>
    /// <param name="Width">The painted box's width in pixels; less than the size asked for when its middle repeats.</param>
    /// <param name="Height">The painted box's height in pixels.</param>
    /// <param name="Left">Pixels at the left that don't repeat; 0 when the width doesn't.</param>
    /// <param name="Right">Pixels at the right that don't repeat.</param>
    /// <param name="Top">Pixels at the top that don't repeat; 0 when the height doesn't.</param>
    /// <param name="Bottom">Pixels at the bottom that don't repeat.</param>
    internal readonly record struct Plan(int Width, int Height, int Left, int Right, int Top, int Bottom)
    {
        internal bool RepeatsX => Left > 0 || Right > 0;
        internal bool RepeatsY => Top > 0 || Bottom > 0;
    }

    /// <summary>Paints a piece for a size.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="theme">The theme its links follow.</param>
    /// <param name="width">The width it will be drawn at, in logical units; above 0.</param>
    /// <param name="height">The height it will be drawn at.</param>
    /// <param name="scale">The pixel density to paint for; above 0.</param>
    /// <returns>The frame. It suits any other width (or height) too when that way repeats, which
    /// <see cref="StylePieces"/> makes use of.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The size or the scale is not above 0.</exception>
    public static SlicedFrame Paint(StylePiece piece, StyleTheme theme, float width, float height, float scale) =>
        Paint(piece, theme, PlanFor(piece, theme, width, height, scale), scale);

    /// <summary>Works out what to paint for a size, without painting.</summary>
    internal static Plan PlanFor(StylePiece piece, StyleTheme theme, float width, float height, float scale)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(theme);
        ThrowUnlessAboveZero(width, nameof(width));
        ThrowUnlessAboveZero(height, nameof(height));
        ThrowUnlessAboveZero(scale, nameof(scale));

        int fullWidth = Math.Max(1, (int)MathF.Round(width * scale)), fullHeight = Math.Max(1, (int)MathF.Round(height * scale));
        var whole = new Plan(fullWidth, fullHeight, 0, 0, 0, 0);
        if (piece.Points.Count < 3)
        {
            return whole;
        }

        PieceLayer[] layers = [.. Shown(piece)];
        DrawPoint[] points = [.. piece.Points.Select(p => p.At(width, height))];
        float[] touch = RoundedPolygonField.Touching(points, [.. piece.Points.Select(p => p.Round?.Resolve(theme) ?? 0)]);
        // How far from a corner any layer still notices it.
        float reach = Spare + layers.Select(l => Reach(l, theme)).DefaultIfEmpty(0).Max();
        int period = layers.FirstOrDefault(l => l.Kind == PieceLayerKind.Dots) is { } dots
            ? StylePainter.DotPeriod(dots.Spacing?.Resolve(theme) ?? 6, scale)
            : 0;
        // Dots of different spacings never join up.
        bool joins = layers.Where(l => l.Kind == PieceLayerKind.Dots)
            .All(l => StylePainter.DotPeriod(l.Spacing?.Resolve(theme) ?? 6, scale) == period);

        (int left, int right, int across) = joins
            ? Axis(piece.Points, touch, p => (p.AnchorX, p.X, p.AnchorY, p.Y), reach, 0, period, fullWidth, scale)
            : (0, 0, fullWidth);
        (int top, int bottom, int down) = joins && Settled(layers, theme) is { } settled
            ? Axis(piece.Points, touch, p => (p.AnchorY, p.Y, p.AnchorX, p.X), reach, settled, period, fullHeight, scale)
            : (0, 0, fullHeight);
        return new Plan(across, down, left, right, top, bottom);
    }

    internal static SlicedFrame Paint(StylePiece piece, StyleTheme theme, Plan plan, float k)
    {
        int outset = 1 + (int)MathF.Ceiling(k * Shown(piece).Where(l => l.Kind == PieceLayerKind.Shadow)
            .Select(l => Reach(l, theme)).DefaultIfEmpty(0).Max());
        var buffer = new PaintBuffer(plan.Width + 2 * outset, plan.Height + 2 * outset);
        if (piece.Points.Count >= 3)
        {
            var points = piece.Points.Select(p => p.At(plan.Width / k, plan.Height / k))
                .Select(p => new DrawPoint(outset + p.X * k, outset + p.Y * k)).ToArray();
            var shape = new PixelCentreField(
                new RoundedPolygonField(points, [.. piece.Points.Select(p => (p.Round?.Resolve(theme) ?? 0) * k)]),
                buffer.Width, buffer.Height);
            foreach (PieceLayer layer in Shown(piece))
            {
                PaintLayer(buffer, layer, theme, shape, plan, outset, k);
            }
        }

        var room = new PixelInsets(outset, outset, outset, outset);
        bool dots = Shown(piece).Any(l => l.Kind == PieceLayerKind.Dots);
        if (!plan.RepeatsX && !plan.RepeatsY)
        {
            return new SlicedFrame(default, buffer.ToPixelImage(), k, StyleSlicing.Whole, default, room, default, false, false);
        }

        // A way that doesn't repeat is cut at one row (or column) in its middle, which is drawn at its own size.
        PixelInsets slices = new(
            outset + (plan.RepeatsX ? plan.Left : plan.Width / 2),
            outset + (plan.RepeatsY ? plan.Top : plan.Height / 2),
            outset + (plan.RepeatsX ? plan.Right : plan.Width - plan.Width / 2 - 1),
            outset + (plan.RepeatsY ? plan.Bottom : plan.Height - plan.Height / 2 - 1));
        return new SlicedFrame(default, buffer.ToPixelImage(), k, StyleSlicing.Both, slices, room, default,
            dots && plan.RepeatsX, dots && plan.RepeatsY);
    }

    private static IEnumerable<PieceLayer> Shown(StylePiece piece) => piece.Layers.Where(layer => layer.Hidden != true);

    private static void ThrowUnlessAboveZero(float value, string name)
    {
        if (!(value > 0) || !float.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "It must be above 0.");
        }
    }

    // How far from the outline a layer reaches, in or out.
    private static float Reach(PieceLayer layer, StyleTheme theme)
    {
        float Of(PieceNumber? number) => MathF.Abs(number?.Resolve(theme) ?? 0);
        return layer.Kind switch
        {
            PieceLayerKind.Shadow => Of(layer.Soft) + MathF.Max(Of(layer.X), Of(layer.Y)),
            PieceLayerKind.Outline or PieceLayerKind.EdgeLight => Of(layer.Inset) + (layer.Width?.Resolve(theme) ?? 1),
            _ => Of(layer.Inset),
        };
    }

    // How far down every layer has stopped changing, or null when one changes all the way down.
    private static float? Settled(PieceLayer[] layers, StyleTheme theme)
    {
        float settled = 0;
        foreach (PieceLayer layer in layers)
        {
            float from = layer.From?.Resolve(theme) ?? 0;
            float? to = layer.To?.Resolve(theme);
            switch (layer.Kind)
            {
                case PieceLayerKind.Gradient when to is null:
                case PieceLayerKind.Dots when to is null:
                    return null;
                case PieceLayerKind.Gradient or PieceLayerKind.Dots or PieceLayerKind.Shine or PieceLayerKind.EdgeLight:
                    settled = MathF.Max(settled, MathF.Max(from, to ?? 0));
                    break;
            }
        }

        return settled;
    }

    // Cuts the repeated middle out of one way across the piece. (0, 0, full) when nothing repeats: a point is tied
    // somewhere other than the two ends, a side joining the ends leans, or the size is too small to have a middle.
    private static (int Before, int After, int Size) Axis(IReadOnlyList<PiecePoint> points, float[] touch,
        Func<PiecePoint, (float Anchor, float Along, float OtherAnchor, float Across)> read, float reach, float settled,
        int period, int full, float scale)
    {
        float before = 0, after = 0, needed = 0;
        for (int i = 0; i < points.Count; i++)
        {
            int next = (i + 1) % points.Count;
            (float anchor, float along, float otherAnchor, float across) = read(points[i]);
            (float nextAnchor, float nextAlong, float nextOther, float nextAcross) = read(points[next]);
            if (anchor is not (0 or 1))
            {
                return (0, 0, full);
            }

            bool joins = anchor != nextAnchor;
            if (joins && (otherAnchor != nextOther || across != nextAcross))
            {
                return (0, 0, full);
            }

            if (joins)
            {
                // Both ends' rounding has to fit on half of the side that joins them.
                (float start, float end) = anchor == 0 ? (along, nextAlong) : (nextAlong, along);
                needed = MathF.Max(needed, 2 * MathF.Max(touch[i], touch[next]) + start - end);
            }

            if (anchor == 0)
            {
                before = MathF.Max(before, along + touch[i]);
            }
            else
            {
                after = MathF.Max(after, touch[i] - along);
            }
        }

        int first = (int)MathF.Ceiling(MathF.Max(MathF.Max(before, 0) + reach, settled + Spare) * scale), last = (int)MathF.Ceiling((MathF.Max(after, 0) + reach) * scale);
        int middle = period > 0
            ? period * (int)MathF.Ceiling(MathF.Max(1, DottedMiddle * scale / period))
            : (int)MathF.Ceiling(PlainMiddle * scale);
        while (first + middle + last < needed * scale)
        {
            middle += Math.Max(1, period);
        }

        int size = first + middle + last;
        return size < full ? (first, last, size) : (0, 0, full);
    }

    private static void PaintLayer(PaintBuffer buffer, PieceLayer layer, StyleTheme theme, DistanceField shape, Plan plan,
        int outset, float k)
    {
        float Of(PieceNumber? number, float otherwise = 0) => (number?.Resolve(theme) ?? otherwise) * k;
        float opacity = Math.Clamp(layer.Opacity?.Resolve(theme) ?? 1, 0, 1);
        DrawColor color = layer.Color.Resolve(theme);
        color = color with { A = color.A * opacity };
        float inset = Of(layer.Inset), bottom = outset + plan.Height;
        float from = outset + Of(layer.From), to = layer.To is null ? bottom : outset + Of(layer.To);
        switch (layer.Kind)
        {
            case PieceLayerKind.Shadow:
                PaintLayers.Shadow(buffer, shape, Of(layer.X), Of(layer.Y), Of(layer.Soft), color);
                break;
            case PieceLayerKind.Fill:
                PaintLayers.Fill(buffer, shape, color, inset);
                break;
            case PieceLayerKind.Gradient:
                DrawColor end = (layer.Color2 ?? layer.Color).Resolve(theme);
                PaintLayers.VerticalGradient(buffer, shape, color, end with { A = end.A * opacity }, from, to, inset);
                break;
            case PieceLayerKind.Outline:
                PaintLayers.Outline(buffer, shape, Of(layer.Width, 1), color, inset);
                break;
            case PieceLayerKind.EdgeLight:
                // Without an end it goes all the way round.
                PaintLayers.InnerRim(buffer, shape, Of(layer.Width, 1), color, layer.To is null ? buffer.Height + 10 : to,
                    layer.To is null ? 1 : MathF.Max(1, (to - outset) / 2), inset);
                break;
            case PieceLayerKind.Shine:
                PaintLayers.Fill(buffer, new BandField(shape, inset, from, layer.To is null ? float.MaxValue : to, 4 * k), color);
                break;
            case PieceLayerKind.Dots:
                int period = StylePainter.DotPeriod(layer.Spacing?.Resolve(theme) ?? 6, k);
                PaintLayers.Dots(buffer, shape, new DotGrid(period / MathF.Sqrt(2), Of(layer.Width, 1), 45, from,
                    layer.To is { } until && until.Resolve(theme) <= (layer.From?.Resolve(theme) ?? 0) ? from : to,
                    outset + plan.Left, outset + plan.Top), color, inset);
                break;
            default:
                throw new NotSupportedException($"The painter has no rule for {layer.Kind}.");
        }
    }

    // A shape cut to the rows between two, with the corners that makes softened.
    private sealed class BandField(DistanceField shape, float inset, float from, float to, float round) : DistanceField
    {
        public override float Distance(float x, float y)
        {
            float a = shape.Distance(x, y) + inset + round, b = MathF.Max(from - y, y - to) + round;
            float outA = MathF.Max(a, 0), outB = MathF.Max(b, 0);
            return MathF.Sqrt(outA * outA + outB * outB) + MathF.Min(MathF.Max(a, b), 0) - round;
        }
    }
}
