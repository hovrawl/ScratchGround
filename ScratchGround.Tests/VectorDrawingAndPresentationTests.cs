using System.Reflection;
using ScratchGround;

namespace ScratchGround.Tests;

public sealed class VectorDrawingAndPresentationTests
{
    [Fact]
    public void TranslateSubtreeTransformsEllipseAndAllPathSegments()
    {
        var bounds = new DrawRect(10, 20, 100, 80);
        var ellipse = new EllipseCommand(bounds, Fill: new DrawColor(1, 0, 0), Stroke: new DrawColor(0, 1, 0), StrokeWidth: 2);
        var path = new PathCommand(
            [
                new PathFigure(
                    new DrawPoint(10, 20),
                    [
                        new LineToSegment(50, 20),
                        new QuadraticBezierToSegment(70, 30, 80, 50),
                        new CubicBezierToSegment(90, 60, 95, 70, 100, 80),
                        new ArcToSegment(10, 80, 25, 15, RotationDegrees: 15, IsLargeArc: true, SweepClockwise: false)
                    ],
                    IsClosed: true)
            ],
            Fill: new DrawColor(0.2f, 0.4f, 0.8f),
            Stroke: new DrawColor(1, 1, 1),
            StrokeWidth: 2f,
            FillRule: PathFillRule.NonZero);

        var frame = new ElementFrame(
            new DrawRect(0, 0, 200, 200),
            [ellipse, path],
            [new ArrangedElement("root/icon", "icon", bounds, new ElementOptions())])
        {
            CommandSources = [new DrawCommandSource("root/icon"), new DrawCommandSource("root/icon")]
        };

        ElementFrame translated = ElementPresentation.TranslateSubtree(frame, "root/icon", 30f, -10f);

        EllipseCommand movedEllipse = Assert.IsType<EllipseCommand>(translated.Commands[0]);
        Assert.Equal(new DrawRect(40, 10, 100, 80), movedEllipse.Bounds);
        Assert.Equal(2f, movedEllipse.StrokeWidth);

        PathCommand movedPath = Assert.IsType<PathCommand>(translated.Commands[1]);
        PathFigure fig = Assert.Single(movedPath.Figures);
        Assert.Equal(new DrawPoint(40, 10), fig.Start);
        Assert.Equal(new LineToSegment(80, 10), fig.Segments[0]);
        Assert.Equal(new QuadraticBezierToSegment(100, 20, 110, 40), fig.Segments[1]);
        Assert.Equal(new CubicBezierToSegment(120, 50, 125, 60, 130, 70), fig.Segments[2]);
        ArcToSegment arc = Assert.IsType<ArcToSegment>(fig.Segments[3]);
        Assert.Equal(40f, arc.EndX);
        Assert.Equal(70f, arc.EndY);
        Assert.Equal(25f, arc.RadiusX);
        Assert.Equal(15f, arc.RadiusY);
        Assert.Equal(15f, arc.RotationDegrees);
        Assert.True(arc.IsLargeArc);
        Assert.False(arc.SweepClockwise);
    }

    [Fact]
    public void MapSubtreeToBoundsScalesEllipsePathSegmentsAndStrokeWidths()
    {
        var source = new DrawRect(0, 0, 100, 50);
        var target = new DrawRect(20, 40, 200, 150); // scaleX = 2, scaleY = 3, metricScale = 2
        var ellipse = new EllipseCommand(source, Fill: new DrawColor(1, 1, 1), Stroke: new DrawColor(0, 0, 0), StrokeWidth: 2f);
        var path = new PathCommand(
            [
                new PathFigure(
                    new DrawPoint(10, 10),
                    [
                        new LineToSegment(60, 10),
                        new QuadraticBezierToSegment(50, 25, 60, 40),
                        new CubicBezierToSegment(40, 45, 20, 45, 10, 40),
                        new ArcToSegment(10, 10, 10, 5)
                    ],
                    IsClosed: true)
            ],
            Stroke: new DrawColor(1, 1, 1),
            StrokeWidth: 1.5f);

        var frame = new ElementFrame(
            new DrawRect(0, 0, 200, 200),
            [ellipse, path],
            [new ArrangedElement("badge", "badge", source, new ElementOptions())])
        {
            CommandSources = [new DrawCommandSource("badge"), new DrawCommandSource("badge")]
        };

        ElementFrame mapped = ElementPresentation.MapSubtreeToBounds(frame, "badge", target);

        EllipseCommand scaledEllipse = Assert.IsType<EllipseCommand>(mapped.Commands[0]);
        Assert.Equal(target, scaledEllipse.Bounds);
        Assert.Equal(4f, scaledEllipse.StrokeWidth);

        PathCommand scaledPath = Assert.IsType<PathCommand>(mapped.Commands[1]);
        Assert.Equal(3f, scaledPath.StrokeWidth);
        PathFigure fig = Assert.Single(scaledPath.Figures);
        Assert.Equal(new DrawPoint(40, 70), fig.Start);
        Assert.Equal(new LineToSegment(140, 70), fig.Segments[0]);
        Assert.Equal(new QuadraticBezierToSegment(120, 115, 140, 160), fig.Segments[1]);
        Assert.Equal(new CubicBezierToSegment(100, 175, 60, 175, 40, 160), fig.Segments[2]);
        ArcToSegment arc = Assert.IsType<ArcToSegment>(fig.Segments[3]);
        Assert.Equal(40f, arc.EndX);
        Assert.Equal(70f, arc.EndY);
        Assert.Equal(20f, arc.RadiusX);
        Assert.Equal(15f, arc.RadiusY);
    }

    [Fact]
    public void CustomPaintAspectCanEmitVectorCommandsThroughClayLayoutAdapter()
    {
        var builder = new UiBuilder();
        using (builder.OpenElement("icon", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(64), Height = ElementSize.Fixed(64) },
            PaintAspects = [new BadgeShapeAspect()]
        }))
        {
        }

        using var adapter = new ClayLayoutAdapter(new StubMeasurer(), new BadgeAspectRenderer());
        ElementFrame frame = adapter.Arrange(builder.Complete(), 200, 200);

        Assert.Contains(frame.Commands, c => c is EllipseCommand);
        Assert.Contains(frame.Commands, c => c is PathCommand);
    }

    [Fact]
    public void UiWidgetAttributeStoresMetadata()
    {
        MethodInfo method = typeof(SampleWidgets).GetMethod(nameof(SampleWidgets.Pill))!;
        UiWidgetAttribute? attr = method.GetCustomAttribute<UiWidgetAttribute>();

        Assert.NotNull(attr);
        Assert.Equal("Status Pill", attr!.Name);
        Assert.Equal("Indicators", attr.Category);
        Assert.Equal("A compact status pill.", attr.Description);
    }

    private sealed record BadgeShapeAspect : IElementPaintAspect;

    private sealed class BadgeAspectRenderer : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
        {
            if (!element.Options.PaintAspects.OfType<BadgeShapeAspect>().Any())
            {
                return Array.Empty<DrawCommand>();
            }

            DrawRect b = element.Bounds;
            return
            [
                new EllipseCommand(b, Fill: new DrawColor(0.2f, 0.4f, 0.8f)),
                new PathCommand(
                    [new PathFigure(new DrawPoint(b.X, b.Y), [new LineToSegment(b.Right, b.Bottom)], IsClosed: false)],
                    Stroke: new DrawColor(1, 1, 1),
                    StrokeWidth: 2f)
            ];
        }
    }

    private static class SampleWidgets
    {
        [UiWidget("Status Pill", Category = "Indicators", Description = "A compact status pill.")]
        public static void Pill(UiBuilder ui, string id, string text = "Ready")
        {
            using (ui.OpenElement(id, new ElementOptions())) { }
        }
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7f, style.Size * 1.3f);
        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
