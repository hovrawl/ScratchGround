namespace ScratchGround.Style;

/// <summary>
/// A style's pieces ready to draw: finds them by name, paints each for the sizes it is drawn at, and keeps the pictures.
/// </summary>
/// <remarks>
/// <para>
/// Make one per style and keep it: a picture is painted the first time a piece is drawn at a size it doesn't already
/// have one for, which takes a moment in a browser. A piece whose middle repeats needs one picture for every width.
/// </para>
/// <para>Use it from the UI thread.</para>
/// </remarks>
public sealed class StylePieces
{
    private const int Kept = 128;

    private readonly Dictionary<string, StylePiece> pieces = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Name, float Scale, PiecePainter.Plan Plan), SlicedFrame> frames = [];

    /// <summary>Takes the pieces from a style.</summary>
    /// <param name="document">The style.</param>
    public StylePieces(StyleDocument document)
        : this((document ?? throw new ArgumentNullException(nameof(document))).Pieces ?? [], document.Theme)
    {
    }

    /// <summary>Takes pieces and the theme their links follow. Of two with one name, the last is used.</summary>
    /// <param name="pieces">The pieces.</param>
    /// <param name="theme">The theme.</param>
    public StylePieces(IEnumerable<StylePiece> pieces, StyleTheme theme)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(theme);
        Theme = theme;
        foreach (StylePiece piece in pieces)
        {
            this.pieces[piece.Name] = piece;
        }
    }

    /// <summary>The theme the pieces' links follow.</summary>
    public StyleTheme Theme { get; }

    /// <summary>The pieces' names.</summary>
    public IReadOnlyCollection<string> Names => pieces.Keys;

    /// <summary>How many pictures have been painted.</summary>
    public int PicturesPainted { get; private set; }

    /// <summary>Finds a piece.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The piece, or null when the style has none called that.</returns>
    public StylePiece? Find(string name) => pieces.GetValueOrDefault(name);

    /// <summary>A piece painted to be drawn at a size.</summary>
    /// <param name="name">The piece's name.</param>
    /// <param name="width">The width it will be drawn at, in logical units.</param>
    /// <param name="height">The height it will be drawn at.</param>
    /// <param name="pixelScale">The screen's pixels per logical unit.</param>
    /// <returns>The frame, or null when there is no such piece or the size is empty.</returns>
    public SlicedFrame? Frame(string name, float width, float height, float pixelScale)
    {
        if (!pieces.TryGetValue(name, out StylePiece? piece) || !(width > 0) || !(height > 0) || !(pixelScale > 0) ||
            !float.IsFinite(width) || !float.IsFinite(height) || !float.IsFinite(pixelScale))
        {
            return null;
        }

        PiecePainter.Plan plan = PiecePainter.PlanFor(piece, Theme, width, height, pixelScale);
        var key = (name, pixelScale, plan);
        if (!frames.TryGetValue(key, out SlicedFrame? frame))
        {
            // A piece that is resized or a page that is zoomed step by step leaves pictures behind.
            if (frames.Count >= Kept)
            {
                frames.Clear();
            }

            frame = frames[key] = PiecePainter.Paint(piece, Theme, plan, pixelScale);
            PicturesPainted++;
        }

        return frame;
    }
}

/// <summary>Draws a <see cref="StylePiece"/> at an element's size, over its background and under its text and
/// children. <see cref="StyleAspectRenderer"/> draws it.</summary>
/// <param name="Pieces">The style's pieces.</param>
/// <param name="Name">Which one; nothing is drawn when there is none called that.</param>
/// <param name="PixelScale">The screen's pixels per logical unit, so it is painted as sharp as the screen.</param>
public sealed record StylePieceAspect(StylePieces Pieces, string Name, float PixelScale = 1) : IElementPaintAspect;
