using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class NineSliceTests
{
    private static readonly PixelInsets Slices = new(10, 8, 12, 6);

    [Fact]
    public void SourcePiecesCoverThePictureOnce()
    {
        var pieces = NineSlice.SourcePieces(40, 30, Slices);
        Assert.Equal((0, 0, 10, 8), pieces[0]);
        Assert.Equal((10, 8, 18, 16), pieces[4]);
        Assert.Equal((28, 24, 12, 6), pieces[8]);
        Assert.Equal(40 * 30, pieces.Sum(p => p.Width * p.Height));
        Assert.Throws<ArgumentException>(() => NineSlice.SourcePieces(20, 30, Slices));
    }

    [Theory]
    [InlineData(40, 30, 1)]
    [InlineData(100, 30, 1)]
    [InlineData(13, 9, 1)]      // smaller than the corners together
    [InlineData(3, 2, 1)]
    [InlineData(200, 150, 2)]
    [InlineData(7.5f, 50, 2)]
    public void StretchedPiecesFillTheTargetExactly(float width, float height, float scale)
    {
        var target = new DrawRect(5, 7, width, height);
        IReadOnlyList<SlicePlacement> placements =
            NineSlice.Place(target, 40, 30, Slices, scale, tileX: false, tileY: false, out var clips);
        Assert.All(clips, Assert.Null);
        Assert.All(placements, p => Assert.True(Inside(p.Bounds, target)));
        Assert.Equal(width * height, placements.Sum(p => p.Bounds.Width * p.Bounds.Height), 2);
        // Corners keep their size while they fit, and shrink in proportion when they don't.
        DrawRect topLeft = placements.First(p => p.Piece == 0).Bounds;
        float expectedWidth = MathF.Min(10 / scale, width * 10 / 22f);
        Assert.Equal(expectedWidth, topLeft.Width, 3);
    }

    [Fact]
    public void TiledMiddleRepeatsAtItsOwnSizeAndClipsTheLastRepeat()
    {
        // Middle piece 18 pixels wide at 2x = 9 logical units. The middle of a 60 wide target is 60 - 5 - 6 = 49:
        // five repeats (45) and a sixth cut off by a clip.
        var target = new DrawRect(0, 0, 60, 15);
        IReadOnlyList<SlicePlacement> placements =
            NineSlice.Place(target, 40, 30, Slices, 2, tileX: true, tileY: false, out var clips);
        SlicePlacement[] middle = [.. placements.Where(p => p.Piece == 1)];
        Assert.Equal(6, middle.Length);
        Assert.All(middle, p => Assert.Equal(9, p.Bounds.Width, 4));
        Assert.Equal(5 + 5 * 9, middle[^1].Bounds.X, 4);
        int index = placements.ToList().IndexOf(middle[0]);
        Assert.Equal(new DrawRect(5, 0, 49, 4), clips[index]);
        Assert.Null(clips[placements.ToList().IndexOf(placements.First(p => p.Piece == 0))]);
    }

    [Fact]
    public void TiledBothWaysRepeatsTheCentreInAGrid()
    {
        var target = new DrawRect(0, 0, 100, 100);
        IReadOnlyList<SlicePlacement> placements =
            NineSlice.Place(target, 40, 30, Slices, 1, tileX: true, tileY: true, out _);
        // Middle 78 wide by 86 high, from an 18 by 16 piece: 5 across and 6 down.
        Assert.Equal(5 * 6, placements.Count(p => p.Piece == 4));
        Assert.Equal(5, placements.Count(p => p.Piece == 1));
        Assert.Equal(6, placements.Count(p => p.Piece == 3));
    }

    [Fact]
    public void EmptyTargetDrawsNothing()
    {
        Assert.Empty(NineSlice.Place(new DrawRect(0, 0, 0, 20), 40, 30, Slices, 1, true, true, out _));
        PaintedFrame painted = StylePainter.Paint(Key(StyleRecipeKind.Panel), StyleTheme.Storybook, 1);
        Assert.Empty(new SlicedFrame(painted).Commands(new DrawRect(0, 0, float.NaN, 10)));
    }

    [Fact]
    public void FrameCommandsGrowByTheOutsetAndBalanceTheirClips()
    {
        var frame = new SlicedFrame(StylePainter.Paint(Key(StyleRecipeKind.Button), StyleTheme.Storybook, 2));
        var bounds = new DrawRect(10, 20, 160, 44);
        IReadOnlyList<DrawCommand> commands = frame.Commands(bounds);
        ImageCommand[] images = [.. commands.OfType<ImageCommand>()];
        float outset = frame.Outset.Left / frame.Scale;
        Assert.Equal(bounds.X - outset, images.Min(i => i.Bounds.X), 3);
        Assert.Equal(bounds.Right + frame.Outset.Right / frame.Scale, images.Max(i => i.Bounds.Right), 3);
        Assert.Equal(commands.OfType<PushClipCommand>().Count(), commands.OfType<PopClipCommand>().Count());
        int depth = 0;
        foreach (DrawCommand command in commands)
        {
            depth += command is PushClipCommand ? 1 : command is PopClipCommand ? -1 : 0;
            Assert.InRange(depth, 0, 1);
        }

        // The same piece instances are drawn on every call, so the host uploads them once.
        Assert.Same(images[0].Image, frame.Commands(bounds with { Width = 300 }).OfType<ImageCommand>().First().Image);
    }

    [Fact]
    public void WholeFramesAreOneImage()
    {
        var frame = new SlicedFrame(StylePainter.Paint(Key(StyleRecipeKind.RoundBadge), StyleTheme.Storybook, 1));
        Assert.Single(frame.Commands(new DrawRect(0, 0, 32, 32)));
    }

    [Fact]
    public void AtlasRoundTrips()
    {
        StyleAtlas atlas = StyleAtlas.Bake(StyleDocument.Starter);
        Assert.Equal(StyleDocument.Starter.FrameKeys().Count * StyleDocument.Starter.Scales.Count, atlas.Entries.Count);
        byte[] bytes = atlas.ToBytes();
        Assert.Equal("SGAT"u8.ToArray(), bytes[..4]);
        StyleAtlas read = StyleAtlas.Read(bytes);
        Assert.Equal(atlas.Entries, read.Entries);
        Assert.True(atlas.PageImage().Pixels.SequenceEqual(read.PageImage().Pixels));
        Assert.Equal(bytes, read.ToBytes());
    }

    [Fact]
    public void AtlasFramesMatchFreshPaintingAndDontOverlap()
    {
        StyleAtlas atlas = StyleAtlas.Bake(StyleDocument.Starter);
        foreach (StyleAtlasEntry a in atlas.Entries)
        {
            foreach (StyleAtlasEntry b in atlas.Entries)
            {
                bool overlap = a != b && a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
                Assert.False(overlap, $"{a.Key} and {b.Key} overlap.");
            }
        }

        StyleFrameKey key = StyleDocument.Starter.FrameKeys()[0];
        Assert.True(atlas.TryGetFrame(key, 2, out SlicedFrame fromAtlas));
        var fresh = new SlicedFrame(StylePainter.Paint(key, StyleDocument.Starter.Theme, 2));
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(fresh.Piece(i)?.Pixels.ToArray(), fromAtlas.Piece(i)?.Pixels.ToArray());
        }
    }

    [Fact]
    public void AtlasPicksTheNearestDenserScale()
    {
        StyleAtlas atlas = StyleAtlas.Bake(StyleDocument.Starter); // scales 1 and 2
        StyleFrameKey key = StyleDocument.Starter.FrameKeys()[0];
        Assert.True(atlas.TryGetFrame(key, 1.5f, out SlicedFrame frame));
        Assert.Equal(2, frame.Scale);
        Assert.True(atlas.TryGetFrame(key, 3, out frame));
        Assert.Equal(2, frame.Scale);
        Assert.True(atlas.TryGetFrame(key, 1, out frame));
        Assert.Equal(1, frame.Scale);
        Assert.True(atlas.TryGetFrame(key, 1, out SlicedFrame again));
        Assert.Same(frame, again);
        Assert.False(atlas.TryGetFrame(Key(StyleRecipeKind.Panel) with { Role = StyleRole.Wind }, 1, out _));
    }

    [Fact]
    public void DamagedAtlasIsRefused()
    {
        byte[] bytes = StyleAtlas.Bake(StyleDocument.Starter).ToBytes();
        Assert.Throws<InvalidDataException>(() => StyleAtlas.Read(bytes.AsSpan(0, 40)));
        Assert.Throws<InvalidDataException>(() => StyleAtlas.Read(bytes.AsSpan(0, bytes.Length - 100)));
        byte[] newer = [.. bytes];
        newer[4] = 9;
        Assert.Throws<InvalidDataException>(() => StyleAtlas.Read(newer));
        Assert.Throws<InvalidDataException>(() => StyleAtlas.Read("PNG!...................."u8));
    }

    [Fact]
    public void RendererAddsStyleAspectsBehindTheElement()
    {
        var frame = new SlicedFrame(StylePainter.Paint(Key(StyleRecipeKind.Button), StyleTheme.Storybook, 1));
        var ui = new UiBuilder();
        using (ui.OpenElement("button", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(44) },
                   Background = new ElementBackground(new DrawColor(1, 0, 0)),
                   PaintAspects = [new StyleFrameAspect(frame)],
               }))
        {
        }

        using var layout = new UiLayout(new ApproximateTextMeasurer(), new StyleAspectRenderer());
        ElementFrame arranged = layout.Arrange(ui.Complete(), 200, 100);
        Assert.IsType<RoundedRectangleCommand>(arranged.Commands[0]); // the element's own background first
        Assert.Equal(frame.Commands(new DrawRect(0, 0, 120, 44)).Count + 1, arranged.Commands.Count);
    }

    [Fact]
    public void MeterClipsItsFillToTheFraction()
    {
        var track = new SlicedFrame(StylePainter.Paint(Key(StyleRecipeKind.BarBody), StyleTheme.Storybook, 1));
        var fill = new SlicedFrame(StylePainter.Paint(Key(StyleRecipeKind.BarBody) with { Role = StyleRole.Fire }, StyleTheme.Storybook, 1));
        var element = new ArrangedElement("m", "m", new DrawRect(0, 0, 200, 32),
            new ElementOptions { PaintAspects = [new StyleMeterAspect(track, fill, 0.25f)] });
        IReadOnlyList<DrawCommand> commands = new StyleAspectRenderer().CreateBackgroundCommands(element);
        // The meter's clip comes straight after the track's commands; the fill's own repeat clips sit inside it.
        var clip = Assert.IsType<PushClipCommand>(commands[track.Commands(element.Bounds).Count]);
        Assert.Equal(50, clip.Bounds.Right, 3);
        var empty = new ArrangedElement("m", "m", new DrawRect(0, 0, 200, 32),
            new ElementOptions { PaintAspects = [new StyleMeterAspect(track, fill, float.NaN)] });
        Assert.Equal(track.Commands(empty.Bounds).Count, new StyleAspectRenderer().CreateBackgroundCommands(empty).Count);
    }

    [Fact]
    public void PathShapesStayInsideTheirBounds()
    {
        var bounds = new DrawRect(10, 10, 200, 80);
        foreach (StylePathShape shape in Enum.GetValues<StylePathShape>())
        {
            var aspect = StylePathAspect.FromTheme(shape, StyleTheme.Storybook, StyleRole.Water);
            IReadOnlyList<DrawCommand> commands = aspect.Commands(bounds);
            Assert.Equal(2, commands.Count); // shadow copy, then the shape
            foreach (PathCommand path in commands.OfType<PathCommand>())
            {
                foreach (DrawPoint p in path.Figures.SelectMany(f => PolygonField.Flatten(f)))
                {
                    float half = path.StrokeWidth / 2;
                    Assert.InRange(p.X - half, bounds.X - 0.01f, bounds.Right + 0.01f);
                    Assert.InRange(p.Y - half, bounds.Y - 0.01f, bounds.Bottom + 0.01f);
                    Assert.InRange(p.X + half, bounds.X - 0.01f, bounds.Right + 0.01f);
                    Assert.InRange(p.Y + half, bounds.Y - 0.01f, bounds.Bottom + 0.01f);
                }
            }
        }
    }

    [Fact]
    public void SpeechBubbleTailReachesTheBottom()
    {
        var bounds = new DrawRect(0, 0, 200, 80);
        var points = PolygonField.Flatten(StylePaths.SpeechBubble(bounds, 12, 14, 0.25f, 16));
        Assert.Equal(80, points.Max(p => p.Y), 3);
        var field = new PolygonField([points]);
        Assert.True(field.Distance(100, 30) < 0);   // inside the box
        Assert.True(field.Distance(150, 75) > 0);   // below the box, away from the tail
        Assert.True(field.Distance(45, 70) < 0);    // inside the tail
    }

    private static StyleFrameKey Key(StyleRecipeKind kind) =>
        new(kind, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Small);

    private static bool Inside(DrawRect inner, DrawRect outer) =>
        inner.X >= outer.X - 1e-3f && inner.Y >= outer.Y - 1e-3f && inner.Right <= outer.Right + 1e-3f &&
        inner.Bottom <= outer.Bottom + 1e-3f;

    [Fact]
    public void PiecesMeetOnWholeScreenPixelsAtFractionalPositions()
    {
        // Each piece is its own picture; at a fractional pixel its edges go soft and a faint line shows between two
        // tiles. Snapping puts every edge on the screen's pixel grid, so tiles meet exactly.
        StyleAtlas atlas = StyleAtlas.Bake(StyleDocument.Starter); // scales 1 and 2
        StyleFrameKey key = StyleDocument.Starter.FrameKeys().First(k => k.Recipe == StyleRecipeKind.Button);
        foreach (float screen in new[] { 1f, 1.5f, 2f, 3f })
        {
            Assert.True(atlas.TryGetFrame(key, screen, out SlicedFrame frame));
            Assert.Equal(screen, frame.PixelScale);
            var images = frame.Commands(new DrawRect(10.37f, 4.5f, 151.3f, frame.NaturalSize.Height))
                .OfType<ImageCommand>().Select(c => c.Bounds).ToList();
            foreach (DrawRect r in images)
            {
                foreach (float edge in new[] { r.X, r.Y, r.Right, r.Bottom })
                {
                    Assert.Equal(MathF.Round(edge * screen), edge * screen, 3);
                }
            }

            // Along the top row, the left end, then each repeated tile starts where the one before it ended (the last
            // tile runs on under a clip, and the right end sits on top of it).
            var row = images.Where(r => r.Y == images[0].Y).OrderBy(r => r.X).ToList();
            DrawRect rightEnd = row.MaxBy(r => r.Right);
            row.Remove(rightEnd);
            Assert.True(row.Count >= 3);
            for (int i = 1; i < row.Count; i++)
            {
                Assert.Equal(row[i - 1].Right, row[i].X, 3);
            }

            Assert.True(row[^1].Right >= rightEnd.X);
        }
    }
}

