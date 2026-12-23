using ScratchGround;
using ScratchGround.Kit;

namespace ScratchGround.Tests.Kit;

public class KitIconTests
{
    private static readonly DrawColor Ink = new(0.2f, 0.3f, 0.4f);

    [Fact]
    public void EveryStockIconDrawsInsideItsSlot()
    {
        var slot = new DrawRect(100, 50, 24, 24);
        foreach ((string name, KitIconShape icon) in KitIcons.All)
        {
            IReadOnlyList<DrawCommand> commands = icon.Draw(slot, Ink);
            Assert.True(commands.Count > 0, name);
            foreach (DrawPoint point in Points(commands))
            {
                Assert.True(point.X >= slot.X && point.X <= slot.X + slot.Width && point.Y >= slot.Y && point.Y <= slot.Y + slot.Height,
                    $"{name} draws at {point}, outside its slot");
            }
        }

        Assert.Equal(KitIcons.All.Count, KitIcons.All.Select(entry => entry.Name).Distinct().Count());
    }

    [Fact]
    public void AnIconScalesItsStrokeAndCentresInAWideSlot()
    {
        IReadOnlyList<DrawCommand> commands = KitIcons.Minimize.Draw(new DrawRect(0, 0, 64, 32), Ink);
        PathCommand path = Assert.IsType<PathCommand>(Assert.Single(commands));
        Assert.Equal(KitIconShape.DefaultStrokeWidth * 2, path.StrokeWidth, 3);
        Assert.Equal(Ink, path.Stroke);
        PathFigure line = Assert.Single(path.Figures);
        Assert.Equal(new DrawPoint(16 + 3.5f * 2, 16), line.Start);
        Assert.Equal(new LineToSegment(16 + 12.5f * 2, 16), Assert.Single(line.Segments));
    }

    [Fact]
    public void DrawingTheSameIconTwiceReusesTheCommands()
    {
        var slot = new DrawRect(0, 0, 16, 16);
        Assert.Same(KitIcons.Plus.Draw(slot, Ink), KitIcons.Plus.Draw(slot, Ink));
        Assert.NotSame(KitIcons.Plus.Draw(slot, Ink), KitIcons.Plus.Draw(slot, Ink with { A = 0.5f }));
    }

    [Fact]
    public void AnEmptyOrNonFiniteSlotDrawsNothing()
    {
        Assert.Empty(KitIcons.Check.Draw(new DrawRect(0, 0, 0, 16), Ink));
        Assert.Empty(KitIcons.Check.Draw(new DrawRect(float.NaN, 0, 16, 16), Ink));
    }

    [Fact]
    public void AnAppMakesItsOwnIconsWithThePen()
    {
        KitIconShape icon = KitIconShape.Create(p =>
        {
            p.Figure(2, 14).To(2, 13).Arc(14, 13, 6, clockwise: true).Curve(14, 14, 13, 15, 12, 15).Close();
            p.Dot(8, 5, 2);
        }, strokeWidth: 1);

        IReadOnlyList<DrawCommand> commands = icon.Draw(new DrawRect(0, 0, 32, 32), Ink);
        PathCommand path = Assert.IsType<PathCommand>(commands[0]);
        PathFigure figure = Assert.Single(path.Figures);
        Assert.True(figure.IsClosed);
        ArcToSegment arc = Assert.IsType<ArcToSegment>(figure.Segments[1]);
        Assert.Equal(12, arc.RadiusX);
        Assert.IsType<CubicBezierToSegment>(figure.Segments[2]);
        EllipseCommand dot = Assert.IsType<EllipseCommand>(commands[1]);
        Assert.Equal(Ink, dot.Fill);
        Assert.Equal(new DrawRect(12, 6, 8, 8), dot.Bounds);

        Assert.Throws<ArgumentOutOfRangeException>(() => KitIconShape.Create(_ => { }, strokeWidth: 0));
        Assert.Throws<ArgumentException>(() => KitIconShape.Create(p => p.Poly(1, 2)));
    }

    [Fact]
    public void TheKitRendererDrawsAnIconInsideTheElementsPadding()
    {
        using var layout = new UiLayout(new Measuring(), new KitAspectRenderer());
        var ui = new UiBuilder();
        using (ui.OpenElement("close", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(32), Height = ElementSize.Fixed(32), Padding = 8 },
                   Background = new ElementBackground(new DrawColor(1, 1, 1), 4),
                   PaintAspects = [new KitIconAspect(KitIcons.Close, Ink)],
               }))
        {
        }

        ElementFrame frame = layout.Arrange(ui, 100, 100);

        Assert.IsType<RoundedRectangleCommand>(frame.Commands[0]);
        PathCommand icon = Assert.IsType<PathCommand>(frame.Commands[1]);
        Assert.Equal(KitIcons.Close.Draw(new DrawRect(8, 8, 16, 16), Ink)[0], icon);
    }

    private static IEnumerable<DrawPoint> Points(IReadOnlyList<DrawCommand> commands)
    {
        foreach (DrawCommand command in commands)
        {
            switch (command)
            {
                case PathCommand path:
                    foreach (PathFigure figure in path.Figures)
                    {
                        yield return figure.Start;
                        foreach (PathSegment segment in figure.Segments)
                        {
                            if (segment is LineToSegment line)
                            {
                                yield return new DrawPoint(line.X, line.Y);
                            }
                            else if (segment is ArcToSegment arc)
                            {
                                yield return new DrawPoint(arc.EndX, arc.EndY);
                            }
                        }
                    }

                    break;
                case EllipseCommand ellipse:
                    yield return new DrawPoint(ellipse.Bounds.X, ellipse.Bounds.Y);
                    yield return new DrawPoint(ellipse.Bounds.X + ellipse.Bounds.Width, ellipse.Bounds.Y + ellipse.Bounds.Height);
                    break;
            }
        }
    }

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 16);
    }
}
