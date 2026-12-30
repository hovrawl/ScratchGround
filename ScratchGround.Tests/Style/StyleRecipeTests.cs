using System.Text.Json;
using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class StyleRecipeTests
{
    private static readonly StyleTheme Theme = StyleTheme.Storybook;

    [Fact]
    public void StyleFileRoundTrips()
    {
        StyleDocument document = StyleDocument.Starter;
        string json = StyleJson.Write(document);
        StyleDocument read = StyleJson.Read(json);
        Assert.Equal(document.Theme, read.Theme);
        Assert.Equal(document.Scales, read.Scales);
        Assert.Equal(document.FrameKeys(), read.FrameKeys());
        Assert.Equal(json, StyleJson.Write(read));
        Assert.Contains("\"recipe\": \"Button\"", json);
        Assert.Contains("\"outline\": \"#161A30\"", json);
    }

    [Fact]
    public void ColoursReadWithOrWithoutAlpha()
    {
        string json = StyleJson.Write(StyleDocument.Starter).Replace("\"outline\": \"#161A30\"", "\"outline\": \"#161A3080\"");
        Assert.Equal(new DrawColor(0x16 / 255f, 0x1A / 255f, 0x30 / 255f, 0x80 / 255f), StyleJson.Read(json).Theme.Outline);
        string bad = json.Replace("#161A3080", "navy");
        Assert.Throws<JsonException>(() => StyleJson.Read(bad));
    }

    [Fact]
    public void NewerFormatIsRefused()
    {
        string json = StyleJson.Write(StyleDocument.Starter).Replace("\"version\": 1", "\"version\": 99");
        Assert.Throws<JsonException>(() => StyleJson.Read(json));
    }

    [Fact]
    public void FrameKeysExpandStatesAndSizesOnce()
    {
        var document = new StyleDocument(1, Theme, [1],
        [
            new(StyleRecipeKind.Button, StyleRole.Fire, [StyleState.Normal, StyleState.Pressed], [StyleSizeClass.Small, StyleSizeClass.Large]),
            new(StyleRecipeKind.Button, StyleRole.Fire, [StyleState.Normal], [StyleSizeClass.Small]),
        ]);
        Assert.Equal(4, document.FrameKeys().Count);
        Assert.Equal("button.fire.pressed.large", document.FrameKeys()[3].ToString());
    }

    [Fact]
    public void SameThemeGivesTheSamePixels()
    {
        var key = new StyleFrameKey(StyleRecipeKind.Panel, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium);
        PaintedFrame a = StylePainter.Paint(key, Theme, 2);
        PaintedFrame b = StylePainter.Paint(key, StyleJson.Read(StyleJson.Write(StyleDocument.Starter)).Theme, 2);
        Assert.True(a.Image.Pixels.SequenceEqual(b.Image.Pixels));
        PaintedFrame other = StylePainter.Paint(key, Theme with { OutlineWidth = 4 }, 2);
        Assert.False(a.Image.Pixels.SequenceEqual(other.Image.Pixels));
    }

    [Fact]
    public void ButtonFrameHasItsSpecifiedSizeAndSlices()
    {
        // Medium is 44 high. The shadow reaches 2.5 + 3 = 5.5, so the outset is 7. The ends hold the round half
        // (22) plus room for the outline (ceil(2.5 + 2) = 5); the middle is two 6 pixel dot periods.
        PaintedFrame frame = StylePainter.Paint(
            new StyleFrameKey(StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Normal, StyleSizeClass.Medium), Theme, 1);
        Assert.Equal(7 + 27 + 12 + 27 + 7, frame.Image.Width);
        Assert.Equal(7 + 44 + 7, frame.Image.Height);
        Assert.Equal(new PixelInsets(34, 29, 34, 28), frame.Slices);
        Assert.Equal(new PixelInsets(7, 7, 7, 7), frame.Outset);
        Assert.True(frame.TileX);
        Assert.False(frame.TileY);

        PaintedFrame twice = StylePainter.Paint(frame.Key, Theme, 2);
        Assert.Equal(12 + 88 + 12, twice.Image.Height); // the shadow reaches 11 pixels, so the outset is 12
        Assert.Equal(0, (twice.Image.Width - twice.Slices.Left - twice.Slices.Right) % 12); // whole 12 pixel periods
    }

    [Fact]
    public void PanelFrameIsSquareWithEqualCorners()
    {
        PaintedFrame frame = StylePainter.Paint(
            new StyleFrameKey(StyleRecipeKind.Panel, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium), Theme, 1);
        Assert.Equal(frame.Image.Width, frame.Image.Height);
        PixelInsets s = frame.Slices;
        Assert.True(s.Left == s.Top && s.Top == s.Right && s.Right == s.Bottom);
        Assert.Equal(12, frame.Image.Width - s.Left - s.Right);
        Assert.True(frame.TileX && frame.TileY);
    }

    [Fact]
    public void BadgesAreWholeSquares()
    {
        PaintedFrame frame = StylePainter.Paint(
            new StyleFrameKey(StyleRecipeKind.DiamondBadge, StyleRole.Light, StyleState.Normal, StyleSizeClass.Small), Theme, 1);
        Assert.Equal(StyleSlicing.Whole, frame.Slicing);
        Assert.Equal(32 + 2 * frame.Outset.Left, frame.Image.Width);
        Assert.Equal(frame.Image.Width, frame.Image.Height);
        Assert.Equal(default, frame.Slices);
    }

    [Theory]
    [InlineData(StyleRecipeKind.Button, 1)]
    [InlineData(StyleRecipeKind.Button, 2)]
    [InlineData(StyleRecipeKind.Tab, 1)]
    [InlineData(StyleRecipeKind.Ribbon, 2)]
    [InlineData(StyleRecipeKind.BarBody, 1)]
    [InlineData(StyleRecipeKind.Panel, 1)]
    [InlineData(StyleRecipeKind.Panel, 3)]
    public void RepeatedMiddleJoinsUp(StyleRecipeKind kind, float scale)
    {
        // Tiling the middle only works if the middle repeats and the piece after it starts as the middle does.
        PaintedFrame frame = StylePainter.Paint(new StyleFrameKey(kind, StyleRole.Water, StyleState.Normal, StyleSizeClass.Medium), Theme, scale);
        int width = frame.Image.Width, height = frame.Image.Height;
        ReadOnlySpan<byte> px = frame.Image.Pixels;
        int middleX = width - frame.Slices.Left - frame.Slices.Right;
        for (int y = 0; y < height; y++)
        {
            for (int c = 0; c < 4; c++)
            {
                int first = (y * width + frame.Slices.Left) * 4 + c;
                int after = (y * width + frame.Slices.Left + middleX) * 4 + c;
                Assert.InRange(px[after] - px[first], -1, 1);
            }
        }

        if (frame.TileY)
        {
            int middleY = height - frame.Slices.Top - frame.Slices.Bottom;
            for (int x = 0; x < width; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int first = (frame.Slices.Top * width + x) * 4 + c;
                    int after = ((frame.Slices.Top + middleY) * width + x) * 4 + c;
                    Assert.InRange(px[after] - px[first], -1, 1);
                }
            }
        }
    }

    [Fact]
    public void EveryRecipeRoleAndStatePaints()
    {
        foreach (StyleRecipeKind kind in Enum.GetValues<StyleRecipeKind>())
        {
            foreach (StyleRole role in Enum.GetValues<StyleRole>())
            {
                foreach (StyleState state in Enum.GetValues<StyleState>())
                {
                    PaintedFrame frame = StylePainter.Paint(new StyleFrameKey(kind, role, state, StyleSizeClass.Small), Theme, 1);
                    Assert.True(frame.Image.Width > frame.Slices.Left + frame.Slices.Right);
                }
            }
        }
    }

    [Fact]
    public void ScaleMustBePositive() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => StylePainter.Paint(default, Theme, 0));
}
