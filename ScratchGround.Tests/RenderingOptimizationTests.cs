using ScratchGround;

namespace ScratchGround.Tests;

public sealed class RenderingOptimizationTests
{
    private static readonly DrawColor Blue = new(0.1f, 0.3f, 0.9f, 1f);
    private static readonly DrawColor Red = new(0.9f, 0.1f, 0.1f, 1f);
    private static readonly DrawColor White = new(1f, 1f, 1f, 1f);
    private static readonly TextStyle SampleTextStyle = new("Segoe UI", 14f);

    [Fact]
    public void DirtyRegion_ReturnsFullSurface_WhenPreviousFrameIsMissing()
    {
        DrawCommand[] current = [new RoundedRectangleCommand(new DrawRect(10, 10, 40, 20), 4, Blue)];

        DirtyRegionResult result = FrameDirtyRegion.Compute(null, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.FullSurface, result.Kind);
    }

    [Fact]
    public void DirtyRegion_ReturnsUnchanged_WhenCommandsAreIdentical()
    {
        DrawCommand[] previous =
        [
            new RoundedRectangleCommand(new DrawRect(10, 10, 40, 20), 4, Blue),
            new TextBoxCommand("Hello", SampleTextStyle, new DrawRect(12, 12, 36, 16), false, White)
        ];
        DrawCommand[] current =
        [
            new RoundedRectangleCommand(new DrawRect(10, 10, 40, 20), 4, Blue),
            new TextBoxCommand("Hello", SampleTextStyle, new DrawRect(12, 12, 36, 16), false, White)
        ];

        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.Unchanged, result.Kind);
    }

    [Fact]
    public void DirtyRegion_ComputesPartialPixelRect_ForSingleChangedCommandAtScaledDpi()
    {
        DrawCommand[] previous =
        [
            new RoundedRectangleCommand(new DrawRect(0, 0, 800, 600), 0, White),
            new RoundedRectangleCommand(new DrawRect(100, 50, 40, 20), 4, Blue)
        ];
        DrawCommand[] current =
        [
            new RoundedRectangleCommand(new DrawRect(0, 0, 800, 600), 0, White),
            new RoundedRectangleCommand(new DrawRect(100, 50, 40, 20), 4, Red)
        ];

        // At 144 DPI (1.5x), logical [98..142] x [48..72] (with 2 DIP AA margin) -> [147..213] x [72..108].
        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 1200, 900, 144);

        Assert.Equal(DirtyRegionKind.Partial, result.Kind);
        Assert.Equal(new PixelDirtyRect(147, 72, 213, 108), result.Rect);
    }

    [Fact]
    public void DirtyRegion_UnionsPreviousAndCurrentBounds_WhenCommandMoves()
    {
        DrawCommand[] previous = [new RoundedRectangleCommand(new DrawRect(20, 20, 30, 30), 0, Blue)];
        DrawCommand[] current = [new RoundedRectangleCommand(new DrawRect(100, 80, 30, 30), 0, Blue)];

        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.Partial, result.Kind);
        Assert.Equal(new PixelDirtyRect(18, 18, 132, 112), result.Rect);
    }

    [Fact]
    public void DirtyRegion_FallsBackToFullSurface_WhenClipCommandChanges()
    {
        DrawCommand[] previous =
        [
            new PushClipCommand(new DrawRect(0, 0, 100, 100)),
            new RoundedRectangleCommand(new DrawRect(10, 10, 20, 20), 0, Blue),
            new PopClipCommand()
        ];
        DrawCommand[] current =
        [
            new PushClipCommand(new DrawRect(0, 0, 120, 100)),
            new RoundedRectangleCommand(new DrawRect(10, 10, 20, 20), 0, Blue),
            new PopClipCommand()
        ];

        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.FullSurface, result.Kind);
    }

    [Fact]
    public void DirtyRegion_FallsBackToFullSurface_WhenDirtyCoverageExceedsThreshold()
    {
        DrawCommand[] previous = [new RoundedRectangleCommand(new DrawRect(0, 0, 750, 550), 0, Blue)];
        DrawCommand[] current = [new RoundedRectangleCommand(new DrawRect(0, 0, 750, 550), 0, Red)];

        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.FullSurface, result.Kind);
    }

    [Fact]
    public void DirtyRegion_IncludesStrokeAndArcEnvelope_ForVectorCommands()
    {
        var pathA = new PathCommand(
            [new PathFigure(new DrawPoint(50, 50), [new ArcToSegment(80, 50, 15, 15, IsLargeArc: false)], false)],
            Stroke: Blue,
            StrokeWidth: 4);
        var pathB = pathA with { Stroke = Red };

        DirtyRegionResult result = FrameDirtyRegion.Compute([pathA], [pathB], 800, 600, 96);

        Assert.Equal(DirtyRegionKind.Partial, result.Kind);
        // X: [50 - 15 - 4 .. 80 + 15 + 4] = [31..99], Y: [50 - 15 - 4 .. 50 + 15 + 4] = [31..69]
        Assert.Equal(new PixelDirtyRect(31, 31, 99, 69), result.Rect);
    }

    [Fact]
    public void DirtyRegion_ReturnsUnchanged_WhenChangedCommandIsCompletelyOffScreen()
    {
        DrawCommand[] previous = [new RoundedRectangleCommand(new DrawRect(900, 900, 20, 20), 0, Blue)];
        DrawCommand[] current = [new RoundedRectangleCommand(new DrawRect(900, 900, 20, 20), 0, Red)];

        DirtyRegionResult result = FrameDirtyRegion.Compute(previous, current, 800, 600, 96);

        Assert.Equal(DirtyRegionKind.Unchanged, result.Kind);
    }

    [Fact]
    public void RenderCommandBuffer_EncodesAllCommandKindsAndReusesStorageAcrossFrames()
    {
        var image = new PixelImage(1, 1, [0, 0, 0, 255]);
        var path = new PathCommand([new PathFigure(new DrawPoint(0, 0), [new LineToSegment(10, 10)], false)], Stroke: Blue, StrokeWidth: 2);
        var editor = new TextEditorSnapshot(
            "abc", SampleTextStyle, MultiLine: false,
            SelectionStart: 0, SelectionLength: 0, CaretIndex: 1, CaretTrailing: false,
            Focused: true, CaretVisible: true, HorizontalScroll: 0, VerticalScroll: 0,
            TextEditorAppearance.Default);

        DrawCommand[] firstFrame =
        [
            new RoundedRectangleCommand(new DrawRect(1, 2, 3, 4), 5, Blue),
            new RoundedBorderCommand(new DrawRect(1, 2, 3, 4), 5, 2, Red),
            new LineSegmentCommand(1, 2, 10, 20, 3, White),
            new EllipseCommand(new DrawRect(5, 6, 7, 8), Blue, Red, 1.5f),
            path,
            new PushClipCommand(new DrawRect(0, 0, 50, 50)),
            new ImageCommand(new DrawRect(0, 0, 10, 10), image),
            new TextBoxCommand("hi", SampleTextStyle, new DrawRect(0, 0, 20, 12), true, White),
            new TextEditorCommand(new DrawRect(0, 15, 40, 20), editor),
            new PopClipCommand()
        ];

        var buffer = new RenderCommandBuffer();
        buffer.Encode(firstFrame);

        Assert.Equal(10, buffer.Count);
        Assert.Equal(RenderCommandKind.RoundedRectangle, buffer.Commands[0].Kind);
        Assert.Equal(RenderCommandKind.RoundedBorder, buffer.Commands[1].Kind);
        Assert.Equal(RenderCommandKind.LineSegment, buffer.Commands[2].Kind);
        Assert.Equal(RenderCommandKind.Ellipse, buffer.Commands[3].Kind);
        Assert.True(buffer.Commands[3].HasPrimary);
        Assert.True(buffer.Commands[3].HasSecondary);
        Assert.Equal(RenderCommandKind.Path, buffer.Commands[4].Kind);
        Assert.Same(path, buffer.Commands[4].Payload);
        Assert.Equal(RenderCommandKind.PushClip, buffer.Commands[5].Kind);
        Assert.Equal(RenderCommandKind.Image, buffer.Commands[6].Kind);
        Assert.Same(image, buffer.Commands[6].Payload);
        Assert.Equal(RenderCommandKind.TextBox, buffer.Commands[7].Kind);
        Assert.True(buffer.Commands[7].Wrap);
        Assert.Equal(RenderCommandKind.TextEditor, buffer.Commands[8].Kind);
        Assert.Equal(RenderCommandKind.PopClip, buffer.Commands[9].Kind);

        // Encoding a shorter second frame clears stale commands while reusing buffer storage.
        buffer.Encode([new RoundedRectangleCommand(new DrawRect(0, 0, 10, 10), 0, Red)]);
        Assert.Equal(1, buffer.Count);
        Assert.Equal(Red, buffer.Commands[0].PrimaryColor);
    }

    [Fact]
    public void RenderCommandBuffer_ValidatesUnclosedClips()
    {
        var buffer = new RenderCommandBuffer();

        Assert.Throws<InvalidOperationException>(() =>
            buffer.Encode([new PushClipCommand(new DrawRect(0, 0, 10, 10))]));
    }

    [Fact]
    public void CompositorTickGate_CoalescesPendingTicksUntilConsumed()
    {
        var gate = new CompositorTickGate();

        Assert.True(gate.TryMarkPending());
        Assert.False(gate.TryMarkPending());
        Assert.True(gate.TryConsume());
        Assert.False(gate.TryConsume());
        Assert.True(gate.TryMarkPending());

        gate.Reset();
        Assert.False(gate.TryConsume());
    }

    [Theory]
    [InlineData(WindowsGraphicsDevice.D2dRecreateTargetHResult, true)]
    [InlineData(WindowsGraphicsDevice.DxgiDeviceRemovedHResult, true)]
    [InlineData(WindowsGraphicsDevice.DxgiDeviceResetHResult, true)]
    [InlineData(0, false)]
    [InlineData(unchecked((int)0x80004005), false)]
    public void IsDeviceLost_ClassifiesGraphicsDeviceLossHResults(int hresult, bool expected)
    {
        Assert.Equal(expected, WindowsGraphicsDevice.IsDeviceLost(hresult));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("public sealed class EditorWindow : IDisposable", false)]
    [InlineData("Hello, world! 0123456789 ~!@#$%^&*()_+-=[]{}|;':\",./<>?", false)]
    [InlineData("src \u203A Passenger \u00D7 \u25B8 \u25BE \u00B7 \u2013 \u2022 \u2026 \u2192 \u2212 \u25CB \u25CF \u2713 \u2717", false)]
    [InlineData("\u25AA \u25B6 \u2611 \u2699 \u26A0 caf\u00E9", false)]
    [InlineData("Rocket \U0001F680", true)]
    [InlineData("Warning \u26A0\uFE0F", true)]
    [InlineData("#\uFE0F\u20E3", true)]
    [InlineData("1\u20E3", true)]
    public void NeedsColorFont_OnlyTriggersForColorEmojiSequences(string text, bool expected)
    {
        Assert.Equal(expected, WindowsTextService.NeedsColorFont(text));
    }

    [Fact]
    public void GlyphAtlas_ShouldCache_AutoCachesColorEmojiTextBoxes()
    {
        var style = new TextStyle("Segoe UI", 13);
        var bounds = new DrawRect(0, 0, 100, 20);
        var buffer = new RenderCommandBuffer();
        buffer.Encode([
            new TextBoxCommand("Plain ASCII", style, bounds, false, Red, CacheBitmap: false),
            new TextBoxCommand("Explicit cache", style, bounds, false, Red, CacheBitmap: true),
            new TextBoxCommand("\u25B8 Explorer", style, bounds, false, Red, CacheBitmap: false),
            new TextBoxCommand("Rocket \U0001F680", style, bounds, false, Red, CacheBitmap: false),
            new TextBoxCommand("Rocket \U0001F680", style, bounds, false, Red, CacheBitmap: false,
                Runs: TextRuns.Create(9, [new TextRun(0, 6, Color: Blue)]))
        ]);

        Assert.False(WindowsGlyphAtlas.ShouldCache(in buffer.Commands[0]));
        Assert.True(WindowsGlyphAtlas.ShouldCache(in buffer.Commands[1]));
        Assert.False(WindowsGlyphAtlas.ShouldCache(in buffer.Commands[2]));
        Assert.True(WindowsGlyphAtlas.ShouldCache(in buffer.Commands[3]));
        Assert.False(WindowsGlyphAtlas.ShouldCache(in buffer.Commands[4]));
    }

    [Fact]
    public void PathGeometryKey_UsesStructuralEqualityAndSnapshotsMutableLists()
    {
        var segmentsA = new List<PathSegment>
        {
            new LineToSegment(10, 0),
            new QuadraticBezierToSegment(15, 5, 10, 10)
        };
        var figuresA = new List<PathFigure> { new(new DrawPoint(0, 0), segmentsA, IsClosed: true) };

        var figuresB = new PathFigure[]
        {
            new(new DrawPoint(0, 0),
                [new LineToSegment(10, 0), new QuadraticBezierToSegment(15, 5, 10, 10)],
                IsClosed: true)
        };

        var keyA = new PathGeometryKey(figuresA, PathFillRule.EvenOdd, hasFill: true);
        var keyB = new PathGeometryKey(figuresB, PathFillRule.EvenOdd, hasFill: true);
        var keyDifferentRule = new PathGeometryKey(figuresB, PathFillRule.NonZero, hasFill: true);
        var keyDifferentFill = new PathGeometryKey(figuresB, PathFillRule.EvenOdd, hasFill: false);

        Assert.Equal(keyA, keyB);
        Assert.Equal(keyA.GetHashCode(), keyB.GetHashCode());
        Assert.NotEqual(keyA, keyDifferentRule);
        Assert.NotEqual(keyA, keyDifferentFill);

        PathGeometryKey snapshot = keyA.Snapshot();
        segmentsA[0] = new LineToSegment(99, 99);
        figuresA.Clear();

        Assert.Equal(snapshot, keyB);
    }

    [Fact]
    public void InsideBorderGeometry_PreservesBorderWidthForRingAndFullFill()
    {
        InsideBorderGeometry ring = InsideBorderGeometry.Create(new DrawRect(0, 0, 100, 40), 8, 2)!.Value;
        Assert.Equal(2, ring.BorderWidth);
        Assert.NotNull(ring.InnerBounds);

        InsideBorderGeometry solid = InsideBorderGeometry.Create(new DrawRect(0, 0, 10, 10), 4, 6)!.Value;
        Assert.Equal(6, solid.BorderWidth);
        Assert.Null(solid.InnerBounds);
    }

    [Fact]
    public void FrameDirtyRegion_TreatsStructurallyEqualPathCommandsAsUnchanged()
    {
        PathCommand MakeIcon() => new(
            [new PathFigure(new DrawPoint(4, 4), [new LineToSegment(12, 4), new LineToSegment(12, 12)], IsClosed: true)],
            Fill: Red);

        DrawCommand[] frame1 =
        [
            MakeIcon(),
            new RoundedRectangleCommand(new DrawRect(20, 20, 10, 16), 0, Blue)
        ];
        DrawCommand[] frame2 =
        [
            MakeIcon(),
            new RoundedRectangleCommand(new DrawRect(20, 20, 10, 16), 0, Blue)
        ];
        DrawCommand[] frame3 =
        [
            MakeIcon(),
            new RoundedRectangleCommand(new DrawRect(40, 20, 10, 16), 0, Blue)
        ];

        DirtyRegionResult unchanged = FrameDirtyRegion.Compute(frame1, frame2, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Unchanged, unchanged.Kind);

        DirtyRegionResult partial = FrameDirtyRegion.Compute(frame1, frame3, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Partial, partial.Kind);
        Assert.True(partial.Rect.Left >= 18);
        Assert.True(partial.Rect.Right <= 52);
    }
}
