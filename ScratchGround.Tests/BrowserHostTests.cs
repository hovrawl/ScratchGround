namespace ScratchGround.Tests;

/// <summary>
/// The browser host's pure parts: text rows, caret and hit testing over measured widths, key mapping, the draw op
/// buffer and image conversion. Drawing and input in a real browser are checked by hand (see
/// Apps/ScratchGround.Web.Client/README.md).
/// </summary>
public sealed class BrowserHostTests
{
    private const string Font = "400 10px \"Test\"";

    /// <summary>Every character is 10 wide; ascent 8 and descent 2 make 10-high rows.</summary>
    private sealed class FixedWidthMeasure : IBrowserFontMeasure
    {
        public int Calls { get; private set; }

        public float Width(string font, string text)
        {
            Calls++;
            return text.Length * 10;
        }

        public (float Ascent, float Descent) Metrics(string font) => (8, 2);
    }

    private static BrowserTextLayout Layout(string text, float maxWidth = float.PositiveInfinity, bool wrap = false) =>
        BrowserTextLayout.Create(text, Font, maxWidth, wrap, new FixedWidthMeasure());

    [Fact]
    public void SingleLineMeasuresWholeText()
    {
        BrowserTextLayout layout = Layout("hello");
        Assert.Single(layout.Lines);
        Assert.Equal(50, layout.Width);
        Assert.Equal(10, layout.Height);
        Assert.Equal(8, layout.Ascent);
    }

    [Fact]
    public void LineFeedsBreakRowsAndEmptyTextHasOneRow()
    {
        BrowserTextLayout layout = Layout("ab\r\ncd\n");
        Assert.Equal(3, layout.Lines.Count);
        Assert.Equal(new BrowserTextLine(0, 4, 2, 2, 20), layout.Lines[0]);
        Assert.Equal(new BrowserTextLine(4, 3, 2, 2, 20), layout.Lines[1]);
        Assert.Equal(new BrowserTextLine(7, 0, 0, 0, 0), layout.Lines[2]);
        Assert.Single(Layout("").Lines);
        Assert.Equal(10, Layout("").Height);
    }

    [Fact]
    public void WrapsAfterSpacesAndHangsTrailingSpaces()
    {
        // "aaa bbb ccc" at 75 wide: "aaa bbb" is 70, so rows are "aaa bbb " and "ccc".
        BrowserTextLayout layout = Layout("aaa bbb ccc", 75, wrap: true);
        Assert.Equal(2, layout.Lines.Count);
        Assert.Equal(new BrowserTextLine(0, 8, 8, 7, 70), layout.Lines[0]);
        Assert.Equal(new BrowserTextLine(8, 3, 3, 3, 30), layout.Lines[1]);
        Assert.Equal(70, layout.Width);
    }

    [Fact]
    public void BreaksInsideAWordWiderThanTheRow()
    {
        BrowserTextLayout layout = Layout("abcdefgh", 35, wrap: true);
        Assert.Equal(["abc", "def", "gh"], layout.Lines.Select(line => layout.Text.Substring(line.Start, line.Length)));
    }

    [Fact]
    public void NeverSplitsASurrogatePair()
    {
        string text = "a\U0001F600b";
        BrowserTextLayout layout = Layout(text, 25, wrap: true);
        Assert.All(layout.Lines, line => Assert.False(char.IsLowSurrogate(text[line.Start])));
    }

    [Fact]
    public void CaretSitsAtMeasuredPrefixAndFollowsTrailingAtRowEnds()
    {
        BrowserTextLayout layout = Layout("aaa bbb ccc", 75, wrap: true);
        Assert.Equal(new CaretPosition(30, 0, 10), layout.CaretAt(3, false));
        // Index 8 starts the second row, or ends the first when trailing.
        Assert.Equal(new CaretPosition(0, 10, 10), layout.CaretAt(8, false));
        Assert.Equal(new CaretPosition(80, 0, 10), layout.CaretAt(8, true));
        Assert.Equal(new CaretPosition(30, 10, 10), layout.CaretAt(11, false));
    }

    [Fact]
    public void HitTestPicksTheNearerSideOfACharacter()
    {
        BrowserTextLayout layout = Layout("abcd");
        Assert.Equal((1, false), layout.HitTest(12, 5));
        Assert.Equal((2, true), layout.HitTest(17, 5));
        Assert.Equal((4, true), layout.HitTest(200, 5));
        Assert.Equal((0, false), layout.HitTest(-5, 5));
        Assert.Equal(2, layout.CharacterAt(25, 5));
        Assert.Equal(3, layout.CharacterAt(200, 5));
    }

    [Fact]
    public void HitTestUsesTheRowUnderThePoint()
    {
        BrowserTextLayout layout = Layout("ab\ncd");
        Assert.Equal((4, false), layout.HitTest(12, 15));
        Assert.Equal((2, true), layout.HitTest(50, 5));
    }

    [Fact]
    public void RangeRectsCoverEachRowAndShowSelectedLineBreaks()
    {
        BrowserTextLayout layout = Layout("ab\ncd");
        IReadOnlyList<TextRect> rects = layout.RangeRects(1, 3);
        Assert.Equal(2, rects.Count);
        Assert.Equal(new TextRect(10, 0, 12.5f, 10), rects[0]);
        Assert.Equal(new TextRect(0, 10, 10, 10), rects[1]);
        Assert.Empty(layout.RangeRects(2, 0));
    }

    [Fact]
    public void EllipsizeCutsToFitWithAnEllipsis()
    {
        var measure = new FixedWidthMeasure();
        Assert.Equal("hello", BrowserTextLayout.Ellipsize("hello", Font, 50, measure));
        Assert.Equal("hel\u2026", BrowserTextLayout.Ellipsize("hello world", Font, 40, measure));
        Assert.Equal("\u2026", BrowserTextLayout.Ellipsize("hello", Font, 5, measure));
    }

    [Fact]
    public void TextServiceCachesLayoutsAndAnswersEditorQueries()
    {
        var measure = new FixedWidthMeasure();
        var service = new BrowserTextService(measure);
        var style = new TextStyle("Segoe UI", 14);
        Assert.Equal(new TextSize(110, 10), service.Measure("hello world", style));
        int calls = measure.Calls;
        service.Measure("hello world", style);
        Assert.Equal(calls, measure.Calls);
        Assert.Equal(10, service.MaxLineHeight("", style, TextShape.SingleLine));
        Assert.Equal((0, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 1, false,
            down: false, preferredX: 10));
        Assert.Equal((4, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 1, false,
            down: true, preferredX: 10));
        Assert.Equal((5, false), service.VerticalCaretIndex("ab\ncd", style, TextShape.SingleLine, 4, false,
            down: true, preferredX: 10));
    }

    [Theory]
    [InlineData("Segoe UI", "400 14px \"Segoe UI\", system-ui")]
    [InlineData("Cascadia Mono", "400 14px \"Cascadia Mono\", ui-monospace")]
    [InlineData("Segoe UI Emoji", "400 14px \"Segoe UI Emoji\", \"Apple Color Emoji\"")]
    public void CssFontNamesTheFamilyThenAFallback(string family, string expectedStart)
    {
        Assert.StartsWith(expectedStart, BrowserTextService.CssFont(new TextStyle(family, 14)));
    }

    [Theory]
    [InlineData("KeyA", UiKey.A)]
    [InlineData("KeyZ", UiKey.Z)]
    [InlineData("Digit7", UiKey.D7)]
    [InlineData("Numpad7", UiKey.D7)]
    [InlineData("F12", UiKey.F12)]
    [InlineData("F24", UiKey.F24)]
    [InlineData("ArrowLeft", UiKey.Left)]
    [InlineData("NumpadEnter", UiKey.Enter)]
    [InlineData("MetaLeft", UiKey.Meta)]
    [InlineData("Equal", UiKey.OemPlus)]
    [InlineData("IntlBackslash", UiKey.OemBackslash)]
    public void MapsDomKeyCodes(string code, UiKey expected) => Assert.Equal(expected, BrowserKeys.FromCode(code));

    [Fact]
    public void UnknownKeyCodesAreNotDelivered()
    {
        Assert.Null(BrowserKeys.FromCode("MediaPlayPause"));
        Assert.Null(BrowserKeys.FromCode(null));
    }

    [Fact]
    public void CursorsMapToCss()
    {
        Assert.Equal("pointer", BrowserUiHost.CssCursor(UiCursor.Pointer));
        Assert.Equal("ew-resize", BrowserUiHost.CssCursor(UiCursor.ResizeHorizontal));
        Assert.Equal("default", BrowserUiHost.CssCursor(UiCursor.Default));
        Assert.All(Enum.GetValues<UiCursor>(), cursor => Assert.False(string.IsNullOrEmpty(BrowserUiHost.CssCursor(cursor))));
    }

    [Fact]
    public void PathsBecomeSvgPathData()
    {
        string path = BrowserCommandEncoder.SvgPath(
        [
            new PathFigure(new DrawPoint(0, 0),
            [
                new LineToSegment(10, 0),
                new QuadraticBezierToSegment(15, 5, 10, 10),
                new CubicBezierToSegment(8, 12, 4, 12, 2.5f, 10),
                new ArcToSegment(0, 0, 5, 5, 0, IsLargeArc: true, SweepClockwise: false)
            ])
        ]);
        Assert.Equal("M0 0 L10 0 Q15 5 10 10 C8 12 4 12 2.5 10 A5 5 0 1 0 0 0 Z ", path);
    }

    [Fact]
    public void EncoderWritesOneOpPerCommandWithItsArguments()
    {
        var images = new RecordingImages();
        var encoder = new BrowserCommandEncoder(new BrowserTextService(new FixedWidthMeasure()), images);
        var red = new DrawColor(1, 0, 0);
        encoder.Encode(
        [
            new RoundedRectangleCommand(new DrawRect(1, 2, 3, 4), 5, red),
            new PushClipCommand(new DrawRect(0, 0, 10, 10)),
            new TextBoxCommand("hi", new TextStyle("Segoe UI", 14), new DrawRect(0, 0, 100, 20), false, red),
            new PopClipCommand(),
            new ImageCommand(new DrawRect(0, 0, 4, 4), new PixelImage(1, 1, [0, 0, 0, 0]))
        ]);

        double[] ops = encoder.Ops.ToArray();
        Assert.Equal([BrowserCommandEncoder.FillRoundRect, 1, 2, 3, 4, 5, 1, 0, 0, 1], ops[..10]);
        Assert.Equal([BrowserCommandEncoder.PushClip, 0, 0, 10, 10], ops[10..15]);
        Assert.Equal(BrowserCommandEncoder.Text, ops[15]);
        Assert.Equal(8, ops[17]);
        Assert.Equal("hi", encoder.Strings[(int)ops[19]]);
        Assert.Equal([BrowserCommandEncoder.PopClip], ops[27..28]);
        Assert.Equal([BrowserCommandEncoder.Image, 0, 0, 4, 4, 1], ops[28..34]);
        Assert.Equal(34, ops.Length);
        Assert.Equal(1, images.Prepared);
    }

    [Fact]
    public void UnwrappedTextWiderThanItsBoxIsEllipsizedAndClipped()
    {
        var encoder = new BrowserCommandEncoder(new BrowserTextService(new FixedWidthMeasure()), new RecordingImages());
        var white = new DrawColor(1, 1, 1);
        encoder.Encode([new TextBoxCommand("hello world", new TextStyle("Segoe UI", 14), new DrawRect(0, 0, 40, 20), false,
            white)]);
        Assert.Equal(BrowserCommandEncoder.PushClip, encoder.Ops[0]);
        Assert.Contains("hel\u2026", encoder.Strings);
        Assert.Equal(BrowserCommandEncoder.PopClip, encoder.Ops[^1]);
    }

    [Fact]
    public void PremultipliedBgraBecomesStraightRgba()
    {
        byte[] bgra = [0, 0, 255, 255, 0, 64, 0, 128, 10, 20, 30, 0];
        byte[] rgba = new byte[bgra.Length];
        BrowserImageCache.ToStraightRgba(bgra, rgba);
        Assert.Equal([255, 0, 0, 255, 0, 128, 0, 128, 0, 0, 0, 0], rgba);
    }

    private sealed class RecordingImages : IBrowserImageCache
    {
        public int Prepared { get; private set; }

        public int Prepare(PixelImage image) => ++Prepared;
    }
}
