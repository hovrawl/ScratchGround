using ScratchGround.Designer.Shell;
using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

/// <summary>What a press on the piece canvas took hold of.</summary>
internal enum PieceGrip
{
    None,
    /// <summary>A point of the outline.</summary>
    Point,
    /// <summary>The middle of a side, which becomes a new point.</summary>
    Side,
    /// <summary>The corner that resizes the piece's box.</summary>
    Size,
    /// <summary>A piece in the list view.</summary>
    Piece,
}

/// <summary>
/// The canvas for a style's own pieces: all of them side by side, or the one being edited, large, with a handle on
/// each of its points.
/// </summary>
/// <remarks>The piece is painted at the screen's density up to a limit, so a drag keeps up with the finger; past that
/// it is drawn enlarged.</remarks>
internal sealed class PieceCanvas
{
    private const float TitleHeight = 32, Margin = 44, Gap = 28, CaptionHeight = 24;
    private const float SizeGripAway = 18;
    // The most pixels painted for one piece: at rest, and while it is changing under a finger.
    private const float RestPixels = 170_000, DragPixels = 24_000;
    // Shorter sides have no room for their own handle.
    private const float SideRoom = 56;

    private static readonly TextStyle TitleStyle = new("Segoe UI", 13, 600);
    private static readonly TextStyle CaptionStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle NoteStyle = new("Segoe UI", 13, 400);

    private StylePieces? painted;
    private int paintedRevision = -1;
    private DrawRect viewport;
    private readonly List<DrawRect> cells = [];
    private DrawPoint origin;
    private float scale = 1;

    internal const float MinZoom = 0.25f, MaxZoom = 6f;

    /// <summary>How far it is scaled: 1 fits the piece in view.</summary>
    internal float Zoom { get; private set; } = 1;

    /// <summary>How far it is moved from the middle.</summary>
    internal float PanX { get; private set; }

    /// <inheritdoc cref="PanX"/>
    internal float PanY { get; private set; }

    /// <summary>Paint quickly: the piece is changing under a finger.</summary>
    internal bool Draft { get; set; }

    /// <summary>Screen units for one of the piece's, as last drawn.</summary>
    internal float Scale => scale;

    internal void PanBy(float dx, float dy)
    {
        if (float.IsFinite(dx) && float.IsFinite(dy))
        {
            (PanX, PanY) = (PanX + dx, PanY + dy);
        }
    }

    internal void ZoomBy(float factor) => ZoomAt(factor, viewport.X + viewport.Width / 2, viewport.Y + viewport.Height / 2);

    internal void ZoomAt(float factor, float x, float y)
    {
        if (!float.IsFinite(factor) || factor <= 0 || !float.IsFinite(x) || !float.IsFinite(y))
        {
            return;
        }

        float zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom), k = zoom / Zoom;
        // The content is centred, so the point under the finger is kept by moving it relative to the middle.
        float cx = viewport.X + viewport.Width / 2 + PanX, cy = Middle(viewport) + PanY;
        PanX += (x - cx) * (1 - k);
        PanY += (y - cy) * (1 - k);
        Zoom = zoom;
    }

    internal void ResetView() => (Zoom, PanX, PanY) = (1, 0, 0);

    private static float Middle(DrawRect vp) => vp.Y + TitleHeight + (vp.Height - TitleHeight) / 2;

    /// <summary>Where a point of the piece is on screen.</summary>
    internal DrawPoint OnScreen(DrawPoint p) => new(origin.X + p.X * scale, origin.Y + p.Y * scale);

    /// <summary>What is under a press.</summary>
    /// <param name="studio">The style.</param>
    /// <param name="x">Where, on screen.</param>
    /// <param name="y">Where, on screen.</param>
    /// <param name="reach">How close counts: more for a finger.</param>
    /// <returns>What it is, and which: a point, the point a side follows, or a piece.</returns>
    internal (PieceGrip Grip, int Index) At(StyleStudio studio, float x, float y, float reach)
    {
        if (studio.Piece is not { } piece)
        {
            int cell = cells.FindIndex(c => x >= c.X && x < c.Right && y >= c.Y && y < c.Bottom);
            return cell < 0 ? (PieceGrip.None, -1) : (PieceGrip.Piece, cell);
        }

        (PieceGrip, int) best = (PieceGrip.None, -1);
        float nearest = reach * reach;
        void Try(DrawPoint at, PieceGrip grip, int index, float bias)
        {
            float d = (at.X - x) * (at.X - x) + (at.Y - y) * (at.Y - y) + bias;
            if (d < nearest)
            {
                (nearest, best) = (d, (grip, index));
            }
        }

        DrawPoint[] points = [.. piece.Points.Select(p => OnScreen(p.At(piece.Width, piece.Height)))];
        for (int i = 0; i < points.Length; i++)
        {
            // Of points in one place, the picked one is taken, so it can be pulled off the other.
            Try(points[i], PieceGrip.Point, i, i == studio.PointIndex ? -1 : 0);
        }

        if (best.Item1 == PieceGrip.None)
        {
            Try(SizeHandle(piece), PieceGrip.Size, 0, 0);
            foreach ((int side, DrawPoint middle) in Sides(points))
            {
                Try(middle, PieceGrip.Side, side, 0);
            }
        }

        return best;
    }

    private DrawPoint SizeHandle(StylePiece piece)
    {
        DrawPoint corner = OnScreen(new DrawPoint(piece.Width, piece.Height));
        return new DrawPoint(corner.X + SizeGripAway, corner.Y + SizeGripAway);
    }

    private static IEnumerable<(int Side, DrawPoint Middle)> Sides(DrawPoint[] points)
    {
        for (int i = 0; i < points.Length; i++)
        {
            DrawPoint a = points[i], b = points[(i + 1) % points.Length];
            if (MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y) >= SideRoom)
            {
                yield return (i, new DrawPoint((a.X + b.X) / 2, (a.Y + b.Y) / 2));
            }
        }
    }

    /// <summary>Draws the canvas over a viewport.</summary>
    internal IReadOnlyList<DrawCommand> Commands(DrawRect vp, StyleStudio studio, float pixelScale, DesignerTheme look)
    {
        viewport = vp;
        PaintedFor(studio);
        float screen = MathF.Max(pixelScale, 0.5f);
        var c = new List<DrawCommand> { new PushClipCommand(vp), new RoundedRectangleCommand(vp, 0, look.GalleryBackdrop) };
        string title;
        if (studio.Piece is { } piece)
        {
            title = $"{piece.Name}  •  {piece.Width:0.#} by {piece.Height:0.#}";
            One(c, piece, studio, screen, look);
        }
        else
        {
            title = studio.DisplayName + (studio.IsDirty ? " (changed)" : string.Empty);
            Every(c, studio, screen, look);
        }

        // The title stays put over whatever is moved under it.
        c.Add(new RoundedRectangleCommand(vp with { Height = TitleHeight }, 0, look.GalleryBackdrop with { A = 0.85f }));
        c.Add(new TextBoxCommand(title, TitleStyle, new DrawRect(vp.X + 16, vp.Y + 8, MathF.Max(0, vp.Width - 32), 20), false, look.Kit.Foreground));
        c.Add(new PopClipCommand());
        return c;
    }

    /// <summary>The style's pieces, painted with its theme as it is now.</summary>
    internal StylePieces PaintedFor(StyleStudio studio)
    {
        if (painted is null || paintedRevision != studio.Revision)
        {
            (painted, paintedRevision) = (new StylePieces(studio.Pieces, studio.Document.Theme), studio.Revision);
        }

        return painted;
    }

    private void Paint(List<DrawCommand> c, StylePiece piece, DrawPoint at, float k, float screen) =>
        c.AddRange(Picture(painted!, piece, at, k, screen, Draft ? DragPixels : RestPixels));

    /// <summary>Draws a piece at its own size, scaled.</summary>
    /// <param name="pieces">The painted pieces it is one of.</param>
    /// <param name="piece">Which.</param>
    /// <param name="at">Its top left on screen.</param>
    /// <param name="k">The scale.</param>
    /// <param name="screen">The screen's pixels per unit.</param>
    /// <param name="most">The most pixels to paint; past that it is drawn enlarged.</param>
    internal static IEnumerable<DrawCommand> Picture(StylePieces pieces, StylePiece piece, DrawPoint at, float k, float screen, float most = RestPixels)
    {
        float density = MathF.Max(0.25f, MathF.Min(k * screen, MathF.Sqrt(most / MathF.Max(1, piece.Width * piece.Height))));
        return pieces.Frame(piece.Name, piece.Width, piece.Height, density) is { } frame
            ? frame.ForPixelScale(k * screen).Commands(new DrawRect(0, 0, piece.Width, piece.Height))
                .Select(command => Preview.PreviewComposer.TransformCommand(command, at.X, at.Y, k, k))
            : [];
    }

    private void One(List<DrawCommand> c, StylePiece piece, StyleStudio studio, float screen, DesignerTheme look)
    {
        float roomX = MathF.Max(20, viewport.Width - 2 * Margin), roomY = MathF.Max(20, viewport.Height - TitleHeight - 2 * Margin);
        float fit = Math.Clamp(MathF.Min(roomX / piece.Width, roomY / piece.Height), 0.05f, 4);
        scale = fit * Zoom;
        float Snap(float v) => MathF.Round(v * screen) / screen;
        origin = new DrawPoint(Snap(viewport.X + viewport.Width / 2 + PanX - piece.Width * scale / 2),
            Snap(Middle(viewport) + PanY - piece.Height * scale / 2));
        Paint(c, piece, origin, scale, screen);

        // The box everything is tied to, then the outline as its points draw it, before rounding.
        var box = new DrawRect(origin.X, origin.Y, piece.Width * scale, piece.Height * scale);
        c.Add(new RoundedBorderCommand(box, 0, 1, look.Shape.Guide with { A = 0.5f }));
        DrawPoint[] points = [.. piece.Points.Select(p => OnScreen(p.At(piece.Width, piece.Height)))];
        for (int i = 0; i < points.Length; i++)
        {
            DrawPoint a = points[i], b = points[(i + 1) % points.Length];
            c.Add(new LineSegmentCommand(a.X, a.Y, b.X, b.Y, 1.5f, look.Shape.Selected with { A = 0.7f }));
        }

        foreach ((_, DrawPoint middle) in Sides(points))
        {
            Dot(c, middle, 4, look.Shape.Canvas, look.Shape.Selected);
        }

        if (studio.Point is { } picked)
        {
            // What it is tied to, and the way there.
            DrawPoint tie = OnScreen(new DrawPoint(picked.AnchorX * piece.Width, picked.AnchorY * piece.Height)), at = points[studio.PointIndex];
            c.Add(new LineSegmentCommand(tie.X, tie.Y, at.X, at.Y, 1.5f, look.Shape.Control));
            c.Add(new RoundedRectangleCommand(new DrawRect(tie.X - 5, tie.Y - 5, 10, 10), 2, look.Shape.Control));
        }

        for (int i = 0; i < points.Length; i++)
        {
            Dot(c, points[i], i == studio.PointIndex ? 8 : 6, i == studio.PointIndex ? look.Shape.Selected : look.Shape.Vertex, look.Shape.HandleEdge);
        }

        DrawPoint size = SizeHandle(piece);
        c.Add(new RoundedRectangleCommand(new DrawRect(size.X - 7, size.Y - 7, 14, 14), 3, look.Shape.Control));
        c.Add(new RoundedBorderCommand(new DrawRect(size.X - 7, size.Y - 7, 14, 14), 3, 1.5f, look.Shape.HandleEdge));
    }

    private static void Dot(List<DrawCommand> c, DrawPoint at, float radius, DrawColor fill, DrawColor edge) =>
        c.Add(new EllipseCommand(new DrawRect(at.X - radius, at.Y - radius, radius * 2, radius * 2), Fill: fill, Stroke: edge, StrokeWidth: 1.5f));

    private void Every(List<DrawCommand> c, StyleStudio studio, float screen, DesignerTheme look)
    {
        cells.Clear();
        scale = Zoom;
        float left = viewport.X + 24, x = left, y = viewport.Y + TitleHeight + 12, row = 0, right = viewport.Right - 24;
        if (studio.Pieces.Count == 0)
        {
            c.Add(new TextBoxCommand("No pieces yet. Start one from the panel.", NoteStyle,
                new DrawRect(left, y, MathF.Max(0, right - left), 40), true, look.Kit.Muted));
            return;
        }

        // Laid out at the zoom, then moved, so zooming in makes them bigger and still fits them to the width.
        foreach (StylePiece piece in studio.Pieces)
        {
            float k = MathF.Min(Zoom, MathF.Max(20, right - left) / piece.Width);
            float w = piece.Width * k, h = piece.Height * k;
            if (x > left && x + w > right)
            {
                (x, y, row) = (left, y + row + Gap, 0);
            }

            var at = new DrawPoint(MathF.Round((x + PanX) * screen) / screen, MathF.Round((y + CaptionHeight + PanY) * screen) / screen);
            c.Add(new TextBoxCommand(piece.Name, CaptionStyle, new DrawRect(at.X, at.Y - CaptionHeight, MathF.Max(w, 80), 18), false, look.Kit.Foreground));
            Paint(c, piece, at, k, screen);
            cells.Add(new DrawRect(at.X, at.Y - CaptionHeight, MathF.Max(w, 80), h + CaptionHeight));
            row = MathF.Max(row, h + CaptionHeight);
            x += MathF.Max(w, 80) + Gap;
        }
    }
}
