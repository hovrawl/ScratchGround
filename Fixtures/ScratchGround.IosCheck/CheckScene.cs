namespace ScratchGround.IosCheck;

/// <summary>One of everything the host draws, on a page. No UIKit here, so it can be laid out anywhere.</summary>
public sealed class CheckScene
{
    /// <summary>The page's clock, for the bar that keeps moving.</summary>
    public double Seconds;

    /// <summary>How often the button was tapped.</summary>
    public int Pressed;

    private static readonly DrawColor Panel = new(0.17f, 0.18f, 0.31f);
    private static readonly DrawColor Green = new(0.31f, 0.68f, 0.33f);

    /// <summary>Describes the page.</summary>
    public void Describe(UiBuilder ui)
    {
        using (ui.OpenElement("page", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 12) { Width = ElementSize.Grow, Height = ElementSize.Grow },
               }))
        {
            using (ui.OpenElement("shapes", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 0, Gap: 0) { Width = ElementSize.Grow, Height = ElementSize.Fixed(ShapesHeight) },
                       PaintAspects = [new ShapesAspect()],
                   }))
            {
            }

            using (ui.OpenElement("button", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Padding: 0, Gap: 0) { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(44) },
                       Background = new ElementBackground(Pressed % 2 == 0 ? Green : Panel, 22),
                       Interaction = new ElementInteraction("press"),
                   }))
            {
                Text(ui, "label", $"Tapped {Pressed}", new TextStyle("Any", 17, 600), new DrawColor(1, 1, 1));
            }

            Text(ui, "wrapped", "Text that is too long for its line goes on to the next one, and a word breaks only when it has a line to itself. Accents and emoji too: Ångström, façade, 🛡️🔥.",
                new TextStyle("Any", 15), Panel, wrap: true);
            foreach (int weight in (int[])[400, 500, 600, 700])
            {
                Text(ui, "weight" + weight, $"Weight {weight} jgpqy 0123", new TextStyle("Any", 15, weight), Panel);
            }

            Text(ui, "code", "if (a != b) return 0; ▶ ⚙ ☠ ★ ✕ ☰", new TextStyle("Cascadia Mono", 13), Panel);

            using (ui.OpenElement("track", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Padding: 2, Gap: 0) { Width = ElementSize.Grow, Height = ElementSize.Fixed(12) },
                       Background = new ElementBackground(Panel, 6),
                   }))
            {
                float along = (float)(Seconds % 4 / 4);
                using (ui.OpenElement("bar", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Padding: 0, Gap: 0) { Width = ElementSize.Fixed(8 + along * 200), Height = ElementSize.Fixed(8) },
                           Background = new ElementBackground(Green, 4),
                       }))
                {
                }
            }
        }
    }

    private static void Text(UiBuilder ui, string id, string text, TextStyle style, DrawColor color, bool wrap = false)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Padding: 0, Gap: 0) { Width = wrap ? ElementSize.Grow : ElementSize.Fit },
                   Text = new ElementText(text, style, color, Wrap: wrap),
               }))
        {
        }
    }

    internal const float ShapesHeight = 404;
}

/// <summary>The shapes, drawn from their own commands.</summary>
public sealed record ShapesAspect : IElementPaintAspect;

/// <summary>Draws <see cref="ShapesAspect"/>.</summary>
public sealed class CheckAspects : ElementAspectRenderer
{
    private static readonly PixelImage Checker = MakeChecker(8, 4);
    private static readonly PixelImage Large = MakeChecker(1200, 120);

    /// <inheritdoc />
    public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        IReadOnlyList<DrawCommand> drawn = base.CreateBackgroundCommands(element);
        return element.Options.PaintAspects.Any(aspect => aspect is ShapesAspect) ? [.. drawn, .. Shapes(element.Bounds)] : drawn;
    }

    /// <summary>Every shape command, in rows.</summary>
    public static IEnumerable<DrawCommand> Shapes(DrawRect at)
    {
        DrawRect Place(float x, float y, float w, float h) => new(at.X + x, at.Y + y, w, h);
        DrawColor red = new(0.86f, 0.25f, 0.2f), navy = new(0.12f, 0.13f, 0.25f), gold = new(1, 0.8f, 0.2f);

        // Fills: square, rounded, a full round, see-through over another.
        yield return new RoundedRectangleCommand(Place(0, 0, 70, 50), 0, red);
        yield return new RoundedRectangleCommand(Place(80, 0, 70, 50), 12, red);
        yield return new RoundedRectangleCommand(Place(160, 0, 70, 50), 25, red);
        yield return new RoundedRectangleCommand(Place(240, 0, 50, 50), 8, gold);
        yield return new RoundedRectangleCommand(Place(260, 15, 50, 45), 8, navy with { A = 0.5f });

        // Borders: a hairline, a thick one, a rounded one, one that fills.
        yield return new RoundedBorderCommand(Place(0, 70, 70, 50), 0, 1, navy);
        yield return new RoundedBorderCommand(Place(80, 70, 70, 50), 12, 4, navy);
        yield return new RoundedBorderCommand(Place(160, 70, 70, 50), 25, 8, navy);
        yield return new RoundedBorderCommand(Place(240, 70, 70, 50), 12, 40, navy);

        // Ellipses and lines.
        yield return new EllipseCommand(Place(0, 140, 50, 50), Fill: gold, Stroke: navy, StrokeWidth: 3);
        yield return new EllipseCommand(Place(60, 145, 90, 40), Fill: red);
        yield return new EllipseCommand(Place(163, 143, 44, 44), Stroke: navy, StrokeWidth: 6);
        yield return new LineSegmentCommand(at.X + 220, at.Y + 145, at.X + 310, at.Y + 145, 1, navy);
        yield return new LineSegmentCommand(at.X + 220, at.Y + 155, at.X + 310, at.Y + 190, 4, red);
        yield return new LineSegmentCommand(at.X + 220, at.Y + 190, at.X + 300, at.Y + 155, 0.5f, navy);

        // Pictures: blown up, at one pixel to a pixel or less, and one too large to share a page.
        yield return new ImageCommand(Place(0, 210, 60, 50), Checker);
        yield return new ImageCommand(Place(70, 210, 16, 8), Checker);
        yield return new ImageCommand(Place(100, 210, 200, 20), Large);

        // Clips inside clips: only the overlap of the two shows, and drawing after them is whole again.
        yield return new PushClipCommand(Place(100, 240, 100, 40));
        yield return new RoundedRectangleCommand(Place(90, 230, 220, 80), 0, gold);
        yield return new PushClipCommand(Place(150.5f, 250.5f, 100, 100));
        yield return new RoundedRectangleCommand(Place(90, 230, 220, 80), 0, navy);
        yield return new PopClipCommand();
        yield return new ImageCommand(Place(110, 270, 60, 50), Checker);
        yield return new PopClipCommand();
        yield return new RoundedRectangleCommand(Place(0, 290, 310, 6), 3, red);

        // Paths: a filled star with an outline, a hole, a curve, and a ring part way round.
        yield return new PathCommand([Star(at.X + 25, at.Y + 330, 24)], Fill: gold, Stroke: navy, StrokeWidth: 2);
        yield return new PathCommand([Star(at.X + 85, at.Y + 330, 24), Star(at.X + 85, at.Y + 330, 12)], Fill: red);
        yield return new PathCommand([new PathFigure(new DrawPoint(at.X + 120, at.Y + 350),
            [new CubicBezierToSegment(at.X + 140, at.Y + 290, at.X + 160, at.Y + 370, at.X + 180, at.Y + 310)], IsClosed: false)], Stroke: navy, StrokeWidth: 3);
        yield return new EllipseCommand(Place(195, 306, 48, 48), Stroke: navy with { A = 0.3f }, StrokeWidth: 6);
        yield return Ring(at.X + 219, at.Y + 330, 24, 0.7f, red);
        yield return Ring(at.X + 280, at.Y + 330, 24, 0.2f, red);

        // Styled runs, and one line that has to end early.
        const string styled = "Plain, coloured, underlined, struck";
        yield return new TextBoxCommand(styled, new TextStyle("Any", 14), Place(0, 362, 310, 20), false, navy, Runs: TextRuns.Create(styled.Length,
            [new TextRun(7, 8, Color: red), new TextRun(17, 10, Underline: true), new TextRun(29, 6, Strikethrough: true, Background: gold)]));
        yield return new TextBoxCommand("This label is much too long for the box it is in", new TextStyle("Any", 14), Place(0, 382, 200, 20), false, navy);
    }

    private static PathFigure Star(float x, float y, float radius)
    {
        DrawPoint Tip(int i)
        {
            float angle = i * MathF.PI / 5 - MathF.PI / 2, r = i % 2 == 0 ? radius : radius * 0.45f;
            return new DrawPoint(x + r * MathF.Cos(angle), y + r * MathF.Sin(angle));
        }

        return new PathFigure(Tip(0), [.. Enumerable.Range(1, 9).Select(i => new LineToSegment(Tip(i).X, Tip(i).Y))]);
    }

    private static PathCommand Ring(float x, float y, float radius, float part, DrawColor color)
    {
        float end = part * MathF.Tau - MathF.PI / 2;
        return new PathCommand([new PathFigure(new DrawPoint(x, y - radius),
            [new ArcToSegment(x + radius * MathF.Cos(end), y + radius * MathF.Sin(end), radius, radius, IsLargeArc: part > 0.5f)], IsClosed: false)],
            Stroke: color, StrokeWidth: 6);
    }

    private static PixelImage MakeChecker(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int cell = width / 8, i = (y * width + x) * 4;
                bool dark = (x / cell + y / cell) % 2 == 0;
                // Blue, green, red, alpha; the light cells are half see-through.
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = dark ? ((byte)200, (byte)90, (byte)30, (byte)255) : ((byte)128, (byte)128, (byte)128, (byte)128);
            }
        }

        return new PixelImage(width, height, pixels);
    }
}
