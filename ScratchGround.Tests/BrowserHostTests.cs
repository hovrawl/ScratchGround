namespace ScratchGround.Tests;

/// <summary>
/// The browser host's pure parts: CSS fonts, key mapping, the draw op buffer and image conversion. Its line breaking
/// is Core's (see <see cref="TextLineLayoutTests"/>). Drawing and input in a real browser are checked by hand (see
/// the browser example in ScratchGround.Apps).
/// </summary>
public sealed class BrowserHostTests
{
    [Theory]
    [InlineData("Segoe UI", "400 14px \"Segoe UI\", system-ui")]
    [InlineData("Cascadia Mono", "400 14px \"Cascadia Mono\", ui-monospace")]
    [InlineData("Segoe UI Emoji", "400 14px \"Segoe UI Emoji\", \"Apple Color Emoji\"")]
    public void CssFontNamesTheFamilyThenAFallback(string family, string expectedStart)
    {
        Assert.StartsWith(expectedStart, BrowserFonts.CssFont(new TextStyle(family, 14)));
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
        var encoder = new BrowserCommandEncoder(new TextLineService(new FixedWidthRunMeasure()), images);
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
        var encoder = new BrowserCommandEncoder(new TextLineService(new FixedWidthRunMeasure()), new RecordingImages());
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
