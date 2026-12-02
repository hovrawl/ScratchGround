using ScratchGround;

namespace ScratchGround.Tests;

public class DrawingTests
{
    private static readonly TextStyle Style = new("Segoe UI", 15.5f, 600);
    private static readonly DrawColor[] Colors = [new(.2f, .4f, .6f)];
    private static readonly (string Text, bool Wrap)[] Labels = [("Tile", true)];

    [Theory]
    [InlineData(-20.5f, -10.25f, 150.25f, 100.5f, 129.75f, 90.25f)]
    [InlineData(.25f, .5f, 1.5f, 2.25f, 1.75f, 2.75f)]
    [InlineData(5.5f, -2.25f, -10.25f, -3.5f, -4.75f, -5.75f)]
    public void RectEdgesPreserveSignedFractionalCoordinates(
        float x, float y, float width, float height, float right, float bottom)
    {
        DrawRect rect = new(x, y, width, height);

        Assert.Equal(x, rect.X);
        Assert.Equal(y, rect.Y);
        Assert.Equal(width, rect.Width);
        Assert.Equal(height, rect.Height);
        Assert.Equal(right, rect.Right);
        Assert.Equal(bottom, rect.Bottom);
    }

    [Fact]
    public void ColorDefaultsToOpaqueAndPreservesExplicitAlpha()
    {
        Assert.Equal(1f, new DrawColor(.2f, .4f, .6f).A);
        Assert.Equal(.25f, new DrawColor(.2f, .4f, .6f, .25f).A);
    }

    [Fact]
    public void ExactTileFitStartsAtTheAreaOriginWithoutOuterPadding()
    {
        DrawRect area = new(-24.5f, 72.25f, 150, 100);

        IReadOnlyList<DrawCommand> commands = TileDrawing.Build(area, Style, Colors, Labels);

        Assert.Equal(2, commands.Count);
        RoundedRectangleCommand fill = Assert.IsType<RoundedRectangleCommand>(commands[0]);
        Assert.Equal(area, fill.Bounds);
        Assert.Equal(12f, fill.Radius);
        Assert.Equal(Colors[0], fill.Color);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(150, 0)]
    [InlineData(-1, 100)]
    [InlineData(150, -1)]
    [InlineData(149.99f, 100)]
    [InlineData(150, 99.99f)]
    public void AreaTooSmallForOneCompleteTileIsEmpty(float width, float height)
    {
        Assert.Empty(TileDrawing.Build(new DrawRect(-30.5f, 20.25f, width, height), Style, Colors, Labels));
    }

    [Theory]
    [InlineData(316, 216, 4)]
    [InlineData(315.99f, 216, 2)]
    [InlineData(316, 215.99f, 2)]
    [InlineData(315.99f, 215.99f, 1)]
    [InlineData(165.99f, 115.99f, 1)]
    public void OnlyFullyContainedTilesAreIncluded(float width, float height, int tileCount)
    {
        DrawRect area = new(-24.5f, 80.25f, width, height);

        IReadOnlyList<DrawCommand> commands = TileDrawing.Build(area, Style, Colors, Labels);

        Assert.Equal(tileCount * 2, commands.Count);
        foreach (RoundedRectangleCommand fill in commands.OfType<RoundedRectangleCommand>())
        {
            Assert.True(fill.Bounds.X >= area.X);
            Assert.True(fill.Bounds.Y >= area.Y);
            Assert.True(fill.Bounds.Right <= area.Right);
            Assert.True(fill.Bounds.Bottom <= area.Bottom);
        }
    }

    [Fact]
    public void TwoRowsAndColumnsAreRowMajorWithSixteenDipGaps()
    {
        IReadOnlyList<DrawCommand> commands = TileDrawing.Build(
            new DrawRect(-24.5f, 80.25f, 316, 216), Style, Colors, Labels);

        DrawRect[] expected =
        [
            new(-24.5f, 80.25f, 150, 100),
            new(141.5f, 80.25f, 150, 100),
            new(-24.5f, 196.25f, 150, 100),
            new(141.5f, 196.25f, 150, 100),
        ];
        Assert.Equal(8, commands.Count);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], Assert.IsType<RoundedRectangleCommand>(commands[2 * i]).Bounds);
            Assert.IsType<TextBoxCommand>(commands[2 * i + 1]);
        }
    }

    [Fact]
    public void EachFillIsImmediatelyFollowedByTextWithIndependentPaletteCycles()
    {
        DrawColor[] colors = [new(1, 0, 0, .5f), new(0, 1, 0)];
        (string Text, bool Wrap)[] labels = [("First", true), ("Second", false), ("Third", true)];

        IReadOnlyList<DrawCommand> commands = TileDrawing.Build(
            new DrawRect(24, 80, 482, 216), Style, colors, labels);

        Assert.Equal(12, commands.Count);
        for (int i = 0; i < 6; i++)
        {
            RoundedRectangleCommand fill = Assert.IsType<RoundedRectangleCommand>(commands[2 * i]);
            TextBoxCommand text = Assert.IsType<TextBoxCommand>(commands[2 * i + 1]);
            Assert.Equal(colors[i % 2], fill.Color);
            Assert.Equal(labels[i % 3].Text, text.Text);
            Assert.Equal(labels[i % 3].Wrap, text.Wrap);
            Assert.Equal(Style, text.Style);
            Assert.Equal(new DrawColor(.07f, .09f, .12f, 1), text.Color);
            Assert.Equal(new DrawRect(fill.Bounds.X + 10, fill.Bounds.Y + 10, 130, 80), text.Bounds);
            Assert.Equal(10f, fill.Bounds.Right - text.Bounds.Right);
            Assert.Equal(10f, fill.Bounds.Bottom - text.Bounds.Bottom);
        }
    }

    [Theory]
    [InlineData("日本語 العربية Ελληνικά Кириллица 👩‍💻 e\u0301", true)]
    [InlineData("日本語 العربية Ελληνικά Кириллица 👩‍💻 e\u0301", false)]
    [InlineData("A very long unwrapped label that must reach the renderer unchanged for its ellipsis policy rather than being shortened by the tile generator", false)]
    public void TextStyleUnicodeAndWrapArePassedThroughWithoutTrimming(string label, bool wrap)
    {
        TextStyle style = new("Example Font", 17.25f, 700);
        IReadOnlyList<DrawCommand> commands = TileDrawing.Build(
            new DrawRect(0, 0, 150, 100), style, Colors, [(label, wrap)]);

        TextBoxCommand text = Assert.IsType<TextBoxCommand>(commands[1]);
        Assert.Equal(label, text.Text);
        Assert.Equal(style, text.Style);
        Assert.Equal(wrap, text.Wrap);
        Assert.Equal(new DrawRect(10, 10, 130, 80), text.Bounds);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(150, 100)]
    public void EmptyColorPaletteIsRejectedEvenWhenAreaIsEmpty(float width, float height)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() =>
            TileDrawing.Build(new DrawRect(0, 0, width, height), Style, [], Labels));

        Assert.Equal("colors", error.ParamName);
        Assert.Contains("color palette must not be empty", error.Message);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(150, 100)]
    public void EmptyLabelPaletteIsRejectedEvenWhenAreaIsEmpty(float width, float height)
    {
        ArgumentException error = Assert.Throws<ArgumentException>(() =>
            TileDrawing.Build(new DrawRect(0, 0, width, height), Style, Colors, []));

        Assert.Equal("labels", error.ParamName);
        Assert.Contains("label palette must not be empty", error.Message);
    }
}
