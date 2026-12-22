namespace ScratchGround;

/// <summary>
/// Text measuring and editor layout built on <see cref="TextLineLayout"/>: ScratchGround's own line breaking over a
/// host's single-run measure. It is an <see cref="ITextLayoutMeasurer"/> for describing and an
/// <see cref="ITextEditorLayout"/> for <see cref="TextEditor"/>, and a host draws from <see cref="Layout"/>, so what
/// is measured is what is drawn.
/// </summary>
/// <remarks>
/// Layouts are cached by text, style and shape, because a host's measure can be costly (the browser's is a call
/// into JavaScript). The cache is cleared when it grows past a few thousand layouts, and by <see cref="Clear"/>.
/// </remarks>
internal sealed class TextLineService : ITextEditorLayout
{
    private const int MaxCachedLayouts = 4096;

    private readonly ITextRunMeasure measure;
    private readonly Dictionary<LayoutKey, TextLineLayout> layouts = [];

    internal TextLineService(ITextRunMeasure measure)
    {
        this.measure = measure ?? throw new ArgumentNullException(nameof(measure));
    }

    internal ITextRunMeasure RunMeasure => measure;

    public TextSize Measure(string text, TextStyle style) => Measure(text, style, TextShape.SingleLine);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        TextLineLayout layout = Layout(text, style, shape);
        return new TextSize(layout.Width, layout.Height);
    }

    public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
        Layout(text, style, shape).HitTest(x, y);

    public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) =>
        Layout(text, style, shape).CharacterAt(x, y);

    public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
        Layout(text, style, shape).CaretAt(index, trailing);

    public (int Index, bool Trailing) VerticalCaretIndex(string text, TextStyle style, TextShape shape, int index,
        bool trailing, bool down, float preferredX)
    {
        TextLineLayout layout = Layout(text, style, shape);
        int row = layout.LineOf(index, trailing && index > 0);
        int target = row + (down ? 1 : -1);
        if (target < 0)
        {
            return (0, false);
        }

        if (target >= layout.Lines.Count)
        {
            return (text.Length, false);
        }

        return layout.HitTest(preferredX, (target + 0.5f) * layout.LineHeight);
    }

    public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
        Layout(text, style, shape).RangeRects(start, length);

    public float MaxLineHeight(string text, TextStyle style, TextShape shape) =>
        Layout(text.Length == 0 ? "M" : text, style, shape).LineHeight;

    /// <summary>The text cut to fit <paramref name="maxWidth"/> with a trailing ellipsis, or the text itself.</summary>
    internal string Ellipsize(string text, TextStyle style, float maxWidth) =>
        TextLineLayout.Ellipsize(text, style, maxWidth, measure);

    /// <summary>The layout a host draws for this text, style and shape.</summary>
    internal TextLineLayout Layout(string text, TextStyle style, TextShape shape)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!(shape.MaxWidth > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(shape), "The text's maximum width must be positive.");
        }

        var key = new LayoutKey(text, style, shape.Wrap ? shape.MaxWidth : float.PositiveInfinity, shape.Wrap);
        if (layouts.TryGetValue(key, out TextLineLayout? cached))
        {
            return cached;
        }

        if (layouts.Count >= MaxCachedLayouts)
        {
            layouts.Clear();
        }

        TextLineLayout created = TextLineLayout.Create(text, style, key.MaxWidth, shape.Wrap, measure);
        layouts[key] = created;
        return created;
    }

    /// <summary>Forgets every cached layout, for when the measure's answers change (fonts finished loading).</summary>
    internal void Clear() => layouts.Clear();

    private readonly record struct LayoutKey(string Text, TextStyle Style, float MaxWidth, bool Wrap);
}
