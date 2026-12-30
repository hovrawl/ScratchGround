using System.Text.Json;
using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

// Pieces of your own: anchored points, layers, links to the theme, and pictures that serve more than one size.
public sealed class StylePieceTests
{
    private static readonly StyleTheme Theme = StyleTheme.Storybook;

    private static readonly DrawColor White = new(1, 1, 1);

    private static PiecePoint[] Box(float round) =>
        [new(0, 0, Round: round), new(1, 0, Round: round), new(1, 1, Round: round), new(0, 1, Round: round)];

    private static readonly PiecePoint[] Slanted = [new(0, 0, 24, 0, 6f), new(1, 0, 0, 0, 6f), new(1, 1, -24, 0, 6f), new(0, 1, 0, 0, 6f)];

    private static PieceLayer[] Layers(float? gradientEnds) =>
    [
        new(PieceLayerKind.Shadow, new DrawColor(0, 0, 0), Opacity: 0.4f, Y: 3f, Soft: 2.5f),
        new(PieceLayerKind.Fill, PieceColor.To("outline")),
        new(PieceLayerKind.Gradient, PieceColor.To("water.light"), PieceColor.To("water.base"), Inset: PieceNumber.To("outline"),
            To: gradientEnds is { } to ? to : null),
        new(PieceLayerKind.EdgeLight, White, Opacity: 0.5f, Inset: PieceNumber.To("outline"), Width: 1.25f),
    ];

    private static readonly PieceLayer Dots =
        new(PieceLayerKind.Dots, White, Opacity: 0.3f, Spacing: 6f, Width: 1.25f, Inset: 3f, To: 0f);

    [Fact]
    public void ACornerIsRoundedExactlyAndASharpOneIsNot()
    {
        var field = new RoundedPolygonField([new(0, 0), new(100, 0), new(100, 60), new(0, 60)], [20, 0, 0, 0]);
        var rounded = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox, 20), 0, 0, 100, 60);
        for (float y = -5; y < 30; y += 1.5f)
        {
            for (float x = -5; x < 50; x += 1.5f)
            {
                Assert.Equal(rounded.Distance(x, y), field.Distance(x, y), 0.001f); // the rounded corner's quarter
            }
        }

        Assert.Equal(MathF.Sqrt(32), field.Distance(104, -4), 0.001f); // the sharp corner's point
        Assert.True(field.Distance(99, 1) < 0);
    }

    [Fact]
    public void ACornerThatGoesInIsRoundedToo()
    {
        // An L: the corner at (40, 40) goes in, so rounding it fills the corner a little.
        var field = new RoundedPolygonField([new(0, 0), new(100, 0), new(100, 40), new(40, 40), new(40, 100), new(0, 100)],
            [0, 0, 0, 16, 0, 0]);
        Assert.True(field.Distance(41, 41) < 0, "filled by the rounding");
        Assert.True(field.Distance(50, 50) > 0);
        Assert.Equal(-(MathF.Sqrt(2 * 16 * 16) - 16), field.Distance(40, 40), 0.001f);
        // Points on the line through the arc's ends are on the side their neighbours are on.
        for (int i = 1; i < 16; i++)
        {
            float a = field.Distance(56 - i, 40 + i), b = field.Distance(56 - i - 0.01f, 40 + i - 0.01f);
            Assert.Equal(a, b, 0.05f);
        }
    }

    [Theory]
    [InlineData(300, 110)]
    [InlineData(300, 240)]
    [InlineData(181, 140)]
    public void ARepeatedMiddleLooksLikeTheWholePicture(int width, int height)
    {
        foreach (PiecePoint[] points in new[] { Box(10), Slanted })
        {
            foreach (PieceLayer[] layers in new PieceLayer[][] { Layers(20), Layers(null), [.. Layers(20), Dots] })
            {
                var piece = new StylePiece("p", 160, 100, points, layers);
                SlicedFrame frame = PiecePainter.Paint(piece, Theme, width, height, 1);
                SlicedFrame whole = PiecePainter.Paint(piece, Theme, new PiecePainter.Plan(width, height, 0, 0, 0, 0), 1);
                Assert.Equal(StyleSlicing.Both, frame.Slicing);
                Assert.True(frame.Width < whole.Width);

                byte[] a = Draw(frame, width, height), b = Draw(whole, width, height);
                bool dots = layers.Contains(Dots); // dots are only lined up with the repeat, not with each other
                for (int i = 0; i < a.Length && !dots; i++)
                {
                    Assert.True(Math.Abs(a[i] - b[i]) <= 1, $"{points[0]} at {i / 4 % (width + 20)}, {i / 4 / (width + 20)}: {a[i]} and {b[i]}");
                }
            }
        }
    }

    [Fact]
    public void OnePictureServesEveryWidthOfAPieceWhoseMiddleRepeats()
    {
        var pieces = new StylePieces([new StylePiece("panel", 160, 100, Box(10), Layers(20)),
            new StylePiece("button", 150, 44, Box(22), Layers(null)), new StylePiece("slanted", 160, 100, Slanted, Layers(20)),
            new StylePiece("crest", 90, 100, [new(0, 0), new(0.5f, 0, 0, -8), new(1, 0), new(0.5f, 1)], Layers(20))], Theme);

        SlicedFrame panel = pieces.Frame("panel", 200, 200, 2)!;
        Assert.Same(panel, pieces.Frame("panel", 350, 420, 2)); // any size
        SlicedFrame button = pieces.Frame("button", 150, 44, 2)!;
        Assert.Same(button, pieces.Frame("button", 320, 44, 2)); // any width: its colour runs all the way down
        Assert.NotSame(button, pieces.Frame("button", 150, 60, 2));
        SlicedFrame slanted = pieces.Frame("slanted", 200, 100, 2)!;
        Assert.Same(slanted, pieces.Frame("slanted", 300, 100, 2)); // its sides lean, so each height has its own
        Assert.NotSame(slanted, pieces.Frame("slanted", 300, 140, 2));
        Assert.NotSame(pieces.Frame("crest", 90, 100, 2), pieces.Frame("crest", 120, 100, 2)); // tied to its middle
        Assert.Equal(7, pieces.PicturesPainted);

        Assert.Null(pieces.Frame("nothing", 10, 10, 1));
        Assert.Null(pieces.Frame("panel", 0, 10, 1));
        Assert.NotNull(pieces.Frame("panel", 3, 2, 1)); // smaller than its corners
    }

    [Fact]
    public void LinksFollowTheThemeAndOwnValuesDoNot()
    {
        StyleTheme other = Theme with { OutlineWidth = 6, Outline = new DrawColor(1, 0, 0) };
        Assert.Equal(6, PieceNumber.To("outline").Resolve(other));
        Assert.Equal(2, ((PieceNumber)2f).Resolve(other));
        Assert.Equal(other.Outline, PieceColor.To("outline").Resolve(other));
        Assert.Equal(White, ((PieceColor)White).Resolve(other));
        Assert.All(PieceColor.Links, link => PieceColor.To(link).Resolve(Theme));
        Assert.Equal(Theme.Palette.NeutralDark.Dark, PieceColor.To("neutralDark.dark").Resolve(Theme));
        Assert.All(PieceNumber.Links, link => Assert.True(PieceNumber.To(link).Resolve(Theme) is >= 0));
        Assert.Throws<ArgumentException>(() => PieceNumber.To("nothing"));
        Assert.Throws<ArgumentException>(() => PieceColor.To("water"));
    }

    [Fact]
    public void AStyleFileKeepsItsPiecesAndIsOnlyMarkedNewerWhenItHasSome()
    {
        var piece = new StylePiece("slanted", 160, 100, Slanted, [.. Layers(20), Dots with { Hidden = true }]);
        string json = StyleJson.Write(StyleDocument.Starter with { Pieces = [piece] });
        Assert.Contains("\"@water.light\"", json);
        Assert.Contains("\"@outline\"", json);
        StyleDocument read = StyleJson.Read(json);
        Assert.Equal(3, read.Version);
        StylePiece back = Assert.Single(read.Pieces!);
        Assert.Equal(piece.Points, back.Points);
        Assert.Equal(piece.Layers, back.Layers);

        Assert.Contains("\"version\": 2", StyleJson.Write(StyleDocument.Starter));
        Assert.DoesNotContain("pieces", StyleJson.Write(StyleDocument.Starter));
        Assert.Throws<JsonException>(() => StyleJson.Read(json.Replace("@water.light", "@tea.light")));
        Assert.Throws<JsonException>(() => StyleJson.Read(json.Replace("\"@outline\"", "\"wide\"")));
    }

    [Fact]
    public void AnElementDrawsAPieceAtItsSizeUnderItsText()
    {
        var pieces = new StylePieces([new StylePiece("panel", 160, 100, Box(10), Layers(20))], Theme);
        var element = new ArrangedElement("root", "root", new DrawRect(10, 10, 200, 80),
            new ElementOptions { PaintAspects = [new StylePieceAspect(pieces, "panel", 2), new StylePieceAspect(pieces, "gone")] });
        IReadOnlyList<DrawCommand> commands = new StyleAspectRenderer().CreateBackgroundCommands(element);
        Assert.NotEmpty(commands);
        Assert.All(commands, command => Assert.IsType<ImageCommand>(command));
        Assert.True(commands.OfType<ImageCommand>().Min(c => c.Bounds.X) < 10, "with room for its shadow");
    }

    // The frame's pictures laid on nothing, at one pixel a unit.
    private static byte[] Draw(SlicedFrame frame, int width, int height)
    {
        int w = width + 20, h = height + 20;
        var pixels = new byte[w * h * 4];
        DrawRect? clip = null;
        foreach (DrawCommand command in frame.Commands(new DrawRect(10, 10, width, height)))
        {
            clip = command switch { PushClipCommand push => push.Bounds, PopClipCommand => null, _ => clip };
            if (command is not ImageCommand { Bounds: var b, Image: var image })
            {
                continue;
            }

            for (int y = Math.Max(0, (int)b.Y); y < Math.Min(h, b.Bottom); y++)
            {
                for (int x = Math.Max(0, (int)b.X); x < Math.Min(w, b.Right); x++)
                {
                    if (clip is { } c && (x < c.X || x >= c.Right || y < c.Y || y >= c.Bottom))
                    {
                        continue;
                    }

                    int sx = (int)((x - b.X + 0.5f) * image.Width / b.Width), sy = (int)((y - b.Y + 0.5f) * image.Height / b.Height);
                    image.Pixels.Slice((sy * image.Width + sx) * 4, 4).CopyTo(pixels.AsSpan((y * w + x) * 4, 4));
                }
            }
        }

        return pixels;
    }
}
