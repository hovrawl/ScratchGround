namespace ScratchGround;

/// <summary>A font family, size in logical units (DIPs), and weight (400 regular, 700 bold).</summary>
public readonly record struct TextStyle(string Family, float Size, int Weight = 400);

/// <summary>The size of laid-out text, in logical units.</summary>
public readonly record struct TextSize(float Width, float Height);

/// <summary>
/// How a piece of text is laid out: on a single line of any length, or wrapped to a width. Hit-testing, the
/// caret, and selection rectangles all depend on it, so they must use the shape that is drawn.
/// </summary>
public readonly record struct TextShape(float MaxWidth, bool Wrap)
{
    /// <summary>Larger than any box we draw, so a layout with no real constraint never wraps or trims.</summary>
    public const float Unconstrained = 100_000;

    public static TextShape SingleLine => new(Unconstrained, false);

    public static TextShape WrappedTo(float width) => new(width, true);
}

/// <summary>Where a caret is drawn in laid-out text: its x and top y relative to the text's origin, and its height.</summary>
public readonly record struct CaretPosition(float X, float Y, float Height);

/// <summary>A rectangle in laid-out text, relative to the text's origin, in logical units.</summary>
public readonly record struct TextRect(float Left, float Top, float Width, float Height);

/// <summary>
/// Measures text without knowing how it is drawn, so layout code does not depend on a renderer. The
/// implementation must measure with the same shaping and fonts that drawing uses, or boxes sized from
/// the measurement will not fit what is drawn. Measurement is of a single unwrapped line.
/// </summary>
public interface ITextMeasurer
{
    TextSize Measure(string text, TextStyle style);

    /// <summary>Measures text with styled runs. The default ignores the runs, for measurers that cannot apply them.</summary>
    TextSize Measure(string text, TextStyle style, TextRuns? runs) => Measure(text, style);
}

/// <summary>Measures whole shaped text at a specified width using the same wrapping rules as drawing.</summary>
public interface ITextLayoutMeasurer : ITextMeasurer
{
    TextSize Measure(string text, TextStyle style, TextShape shape);

    /// <summary>Measures shaped text with styled runs. The default ignores the runs, for measurers that cannot apply them.</summary>
    TextSize Measure(string text, TextStyle style, TextShape shape, TextRuns? runs) => Measure(text, style, shape);
}

/// <summary>Shaping queries used by an editor so hit-testing and selection match the text the backend draws.</summary>
public interface ITextEditorLayout : ITextLayoutMeasurer
{
    (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y);
    int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y);
    CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false);

    (int Index, bool Trailing) VerticalCaretIndex(
        string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX);

    IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length);
    float MaxLineHeight(string text, TextStyle style, TextShape shape);
}

/// <summary>Clipboard operations supplied to an editor; implementations report failure without losing edits.</summary>
public interface ITextClipboard
{
    string? ReadText();
    bool TryWriteText(string text);
}