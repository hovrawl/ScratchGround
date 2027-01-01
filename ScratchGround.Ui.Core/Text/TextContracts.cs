namespace ScratchGround;

/// <summary>A font family, size in logical units (DIPs), and weight (400 regular, 700 bold).</summary>
/// <remarks>
/// The family must not be empty, the size must be finite and above 0, and the weight from 1 through 999, or
/// measuring and drawing throw <see cref="ArgumentOutOfRangeException"/> (rule SGUI007 catches constant values).
/// Nothing checks this when the style is built, so a bad style fails later, during layout or drawing.
/// </remarks>
/// <param name="Family">Font family name, for example <see cref="SystemUi"/> or <c>"Inter"</c>.</param>
/// <param name="Size">Font size in logical units (DIPs); finite and above 0.</param>
/// <param name="Weight">Font weight from 1 through 999; 400 is regular and 700 bold.</param>
public readonly record struct TextStyle(string Family, float Size, int Weight = 400)
{
    /// <summary>Platform-resolved system UI font (Segoe UI Variable on Windows, SF Pro on Apple, <c>system-ui</c> on Web).</summary>
    public const string SystemUi = "system-ui";

    /// <summary>Platform-resolved system monospace font (Cascadia Mono / Consolas on Windows, SF Mono on Apple, <c>ui-monospace</c> on Web).</summary>
    public const string SystemMono = "ui-monospace";
}

/// <summary>The size of laid-out text, in logical units.</summary>
/// <param name="Width">Width in logical units (DIPs).</param>
/// <param name="Height">Height in logical units (DIPs).</param>
public readonly record struct TextSize(float Width, float Height);

/// <summary>
/// How a piece of text is laid out: on a single line of any length, or wrapped to a width. Hit-testing, the
/// caret, and selection rectangles all depend on it, so they must use the shape that is drawn.
/// </summary>
/// <param name="MaxWidth">
/// The width to wrap at, in logical units (DIPs). It must be finite and above 0, or measuring throws
/// <see cref="ArgumentOutOfRangeException"/>.
/// </param>
/// <param name="Wrap">True to wrap at <paramref name="MaxWidth"/>; false for one line.</param>
public readonly record struct TextShape(float MaxWidth, bool Wrap)
{
    /// <summary>Larger than any box we draw, so a layout with no real constraint never wraps or trims.</summary>
    public const float Unconstrained = 100_000;

    /// <summary>One line of any length, never wrapped.</summary>
    public static TextShape SingleLine => new(Unconstrained, false);

    /// <summary>Text wrapped to a width.</summary>
    /// <param name="width">The width to wrap at, in logical units (DIPs); finite and above 0.</param>
    /// <returns>A wrapping shape of that width.</returns>
    public static TextShape WrappedTo(float width) => new(width, true);
}

/// <summary>Where a caret is drawn in laid-out text: its x and top y relative to the text's origin, and its height.</summary>
/// <param name="X">Horizontal position in logical units (DIPs), relative to the text's origin.</param>
/// <param name="Y">Top of the caret's row in logical units (DIPs), relative to the text's origin.</param>
/// <param name="Height">Height of the caret's row in logical units (DIPs).</param>
public readonly record struct CaretPosition(float X, float Y, float Height);

/// <summary>A rectangle in laid-out text, relative to the text's origin, in logical units.</summary>
/// <param name="Left">Left edge in logical units (DIPs).</param>
/// <param name="Top">Top edge in logical units (DIPs).</param>
/// <param name="Width">Width in logical units (DIPs).</param>
/// <param name="Height">Height in logical units (DIPs).</param>
public readonly record struct TextRect(float Left, float Top, float Width, float Height);

/// <summary>
/// Measures text without knowing how it is drawn, so layout code does not depend on a renderer. The
/// implementation must measure with the same shaping and fonts that drawing uses, or boxes sized from
/// the measurement will not fit what is drawn. Measurement is of a single unwrapped line.
/// </summary>
/// <remarks>
/// The Windows host supplies one; <see cref="UiLayout"/> uses it to size text elements. The Windows
/// implementation throws <see cref="ArgumentOutOfRangeException"/> for an invalid <see cref="TextStyle"/>.
/// </remarks>
public interface ITextMeasurer
{
    /// <summary>Measures text on a single unwrapped line.</summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="style">Font family, size and weight.</param>
    /// <returns>The text's width and height in logical units (DIPs).</returns>
    TextSize Measure(string text, TextStyle style);

    /// <summary>Measures text with styled runs. The default ignores the runs, for measurers that cannot apply them.</summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="style">Font family, size and weight.</param>
    /// <param name="runs">Styled ranges of the text, or null.</param>
    /// <returns>The text's width and height in logical units (DIPs).</returns>
    TextSize Measure(string text, TextStyle style, TextRuns? runs) => Measure(text, style);
}

/// <summary>Measures whole shaped text at a specified width using the same wrapping rules as drawing.</summary>
public interface ITextLayoutMeasurer : ITextMeasurer
{
    /// <summary>Measures text laid out in a shape: one line, or wrapped to a width.</summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="style">Font family, size and weight.</param>
    /// <param name="shape">One line, or the width to wrap at.</param>
    /// <returns>The laid-out width and height in logical units (DIPs).</returns>
    TextSize Measure(string text, TextStyle style, TextShape shape);

    /// <summary>Measures shaped text with styled runs. The default ignores the runs, for measurers that cannot apply them.</summary>
    /// <param name="text">The text to measure.</param>
    /// <param name="style">Font family, size and weight.</param>
    /// <param name="shape">One line, or the width to wrap at.</param>
    /// <param name="runs">Styled ranges of the text, or null.</param>
    /// <returns>The laid-out width and height in logical units (DIPs).</returns>
    TextSize Measure(string text, TextStyle style, TextShape shape, TextRuns? runs) => Measure(text, style, shape);
}

/// <summary>Shaping queries used by an editor so hit-testing and selection match the text the backend draws.</summary>
/// <remarks>
/// On Windows, the <see cref="ITextLayoutMeasurer"/> passed to <c>WindowsUiWindow.Describe</c> also implements this
/// interface, so cast it. Pass the same text, style and shape that are drawn, or positions will not line up.
/// Indices are UTF-16 positions; coordinates are logical units (DIPs) relative to the text's origin.
/// </remarks>
public interface ITextEditorLayout : ITextLayoutMeasurer
{
    /// <summary>Finds the caret position nearest a point, for placing the caret on a click.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <param name="x">Horizontal position relative to the text's origin.</param>
    /// <param name="y">Vertical position relative to the text's origin.</param>
    /// <returns>
    /// The caret index, and whether the point fell on the trailing half of a character (the index is then just
    /// after that character). Empty text gives (0, false).
    /// </returns>
    (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y);
    /// <summary>Finds the character under a point (not a caret position), for word and line selection.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <param name="x">Horizontal position relative to the text's origin.</param>
    /// <param name="y">Vertical position relative to the text's origin.</param>
    /// <returns>An index from 0 to the text's length minus 1; 0 for empty text.</returns>
    int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y);
    /// <summary>Where to draw the caret at a text index.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <param name="index">The caret index, clamped to the text.</param>
    /// <param name="trailing">
    /// True to put the caret after the character before <paramref name="index"/> (the end of a wrapped row) rather
    /// than before the next one (the start of the following row).
    /// </param>
    /// <returns>The caret's position and height relative to the text's origin.</returns>
    CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false);

    /// <summary>Finds the caret index one displayed row up or down, for the arrow keys in wrapped text.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <param name="index">The current caret index.</param>
    /// <param name="trailing">Whether the current caret is on the trailing side (see <see cref="CaretAt"/>).</param>
    /// <param name="down">True for the row below; false for the row above.</param>
    /// <param name="preferredX">The x to aim for, kept across repeated presses so the caret does not drift.</param>
    /// <returns>The new caret index and side; the start or end of the text from the first or last row.</returns>
    (int Index, bool Trailing) VerticalCaretIndex(
        string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX);

    /// <summary>Finds the rectangles that cover a range of the text, at least one per row, for drawing a selection.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <param name="start">The first UTF-16 index of the range, clamped to the text.</param>
    /// <param name="length">The range's length in UTF-16 chars, clamped to the text.</param>
    /// <returns>The rectangles relative to the text's origin; empty when the range is empty.</returns>
    IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length);
    /// <summary>The height of the tallest row of the laid-out text; for empty text, the height of one row.</summary>
    /// <param name="text">The text, as drawn.</param>
    /// <param name="style">The style the text is drawn with.</param>
    /// <param name="shape">The shape the text is drawn with.</param>
    /// <returns>The height in logical units (DIPs).</returns>
    float MaxLineHeight(string text, TextStyle style, TextShape shape);
}

/// <summary>Clipboard operations supplied to an editor; implementations report failure without losing edits.</summary>
/// <remarks>On Windows, use <c>WindowsTextClipboard</c>. Tests can supply an in-memory one.</remarks>
public interface ITextClipboard
{
    /// <summary>Reads text from the clipboard.</summary>
    /// <returns>The clipboard's text, or null when it holds no text or cannot be read.</returns>
    string? ReadText();
    /// <summary>Puts text on the clipboard.</summary>
    /// <param name="text">The text to copy.</param>
    /// <returns>True when the text was copied; false when the clipboard could not be written.</returns>
    bool TryWriteText(string text);
}
/// <summary>Who decides where wrapped text breaks into rows.</summary>
/// <remarks>
/// The browser host always uses <see cref="ScratchGround"/>, because the canvas has no line layout of its own. The
/// Windows host uses <see cref="Native"/> (DirectWrite) unless its options ask for
/// <see cref="ScratchGround"/>, which makes wrapped text break at the same places it does in the browser.
/// </remarks>
public enum TextLineBreaking
{
    /// <summary>The platform's own text layout breaks rows (DirectWrite on Windows).</summary>
    Native,

    /// <summary>ScratchGround breaks rows itself: at line feeds, after spaces and tabs, and inside a word only when
    /// the word alone is wider than the row.</summary>
    ScratchGround,
}
