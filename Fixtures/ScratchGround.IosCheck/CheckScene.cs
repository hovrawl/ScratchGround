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
            }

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

    internal const float ShapesHeight = 330;
}

/// <summary>The shapes, drawn from their own commands.</summary>
public sealed record ShapesAspect : IElementPaintAspect;

/// <summary>Draws <see cref="ShapesAspect"/>.</summary>
public sealed class CheckAspects : ElementAspectRenderer
{
    private static readonly PixelImage Checker = MakeChecker(8, 4);
    private static readonly PixelImage Large = MakeChecker(600, 60);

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
