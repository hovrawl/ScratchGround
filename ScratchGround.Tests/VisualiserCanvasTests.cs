using ScratchGround;
using ScratchGround.Visualiser;
using ScratchGround.Visualiser.Canvas;
using ScratchGround.Visualiser.Graph;

namespace ScratchGround.Tests;

public sealed class VisualiserCanvasTests
{
    private static readonly DrawRect Viewport = new(80, 60, 900, 600);

    [Fact]
    public void SceneArrangesViewportAndAddsClearlyLabeledFixtureDrawing()
    {
        var scene = new VisualiserScene();
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame arranged = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        ElementFrame presented = scene.PresentFrame(arranged);
        ArrangedElement viewport = presented.Elements.Single(element => element.Id == "graph-viewport");

        Assert.True(viewport.Bounds.Width > 0);
        Assert.True(viewport.Bounds.Height > 0);
        Assert.Contains(presented.Commands, command => command is PushClipCommand);
        Assert.Contains(presented.Commands, command => command is LineSegmentCommand);
        Assert.Contains(presented.Commands.OfType<TextBoxCommand>(), command => command.Text.Contains("FIXTURE"));
        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        Assert.True(scene.HasActiveAnimations);

        Assert.True(scene.Activate("load-source"));
        ElementFrame loading = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        Assert.Contains(loading.Commands.OfType<TextBoxCommand>(), command => command.Text.Contains("next checkpoint"));
    }

    [Fact]
    public void CameraProjectionRoundTripsLargeSignedWorldCoordinates()
    {
        var camera = new CanvasCamera();
        var point = new WorldPoint(-1_000_000_000.25, 750_000_000.5);
        Assert.True(camera.FitToBounds(new(-1_000_000_500, 749_999_500, 1000, 1000), Viewport));

        WorldPoint view = camera.WorldToView(point, Viewport);
        WorldPoint roundTrip = camera.ViewToWorld(view.X, view.Y, Viewport);

        Assert.Equal(point.X, roundTrip.X, 6);
        Assert.Equal(point.Y, roundTrip.Y, 6);
        Assert.True(view.X >= Viewport.X && view.X < Viewport.Right);
        Assert.True(view.Y >= Viewport.Y && view.Y < Viewport.Bottom);
    }

    [Fact]
    public void ZoomKeepsTheWorldPointUnderThePointerAnchoredAndClampsLimits()
    {
        var camera = new CanvasCamera();
        const double pointerX = 430;
        const double pointerY = 315;
        WorldPoint before = camera.ViewToWorld(pointerX, pointerY, Viewport);

        Assert.True(camera.ZoomAt(1.6, pointerX, pointerY, Viewport));
        WorldPoint after = camera.ViewToWorld(pointerX, pointerY, Viewport);

        Assert.Equal(before.X, after.X, 10);
        Assert.Equal(before.Y, after.Y, 10);
        camera.ZoomAt(1e100, pointerX, pointerY, Viewport);
        Assert.Equal(CanvasCamera.MaximumZoom, camera.Zoom);
        camera.ZoomAt(1e-100, pointerX, pointerY, Viewport);
        Assert.Equal(CanvasCamera.MinimumZoom, camera.Zoom);
    }

    [Fact]
    public void FitCentersGraphAndRejectsEmptyOrInvalidBounds()
    {
        var camera = new CanvasCamera();
        WorldRect bounds = Assert.IsType<WorldRect>(GraphLayout.Bounds(FixtureGraphs.CreateProgramFlow()));

        Assert.True(camera.FitToBounds(bounds, Viewport));
        WorldPoint center = camera.WorldToView(new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2),
            Viewport);
        Assert.Equal(Viewport.X + Viewport.Width / 2, center.X, 6);
        Assert.Equal(Viewport.Y + Viewport.Height / 2, center.Y, 6);
        Assert.False(camera.FitToBounds(null, Viewport));
        Assert.False(camera.FitToBounds(new(0, 0, 1, 1), new(0, 0, 40, 40), paddingDips: 24));
        Assert.False(camera.FitToBounds(new(0, 0, 1, 1), new(0, 0, 0, 100)));
        Assert.Null(GraphLayout.Bounds(new GraphModel([], [])));
    }

    [Fact]
    public void ResetReturnsCameraToItsInitialWorldOriginAndZoom()
    {
        var camera = new CanvasCamera();
        camera.PanBy(80, -35);
        camera.ZoomAt(1.7, 400, 200, Viewport);

        camera.Reset();

        Assert.Equal(0, camera.OriginX);
        Assert.Equal(0, camera.OriginY);
        Assert.Equal(1, camera.Zoom);
    }

    [Fact]
    public void FixtureGraphContainsChainBranchSharedCalleeRecursionCycleAndDisconnectedNode()
    {
        GraphModel graph = FixtureGraphs.CreateProgramFlow();

        Assert.Contains(graph.Edges, edge => edge.SourceId == "entry" && edge.TargetId == "scene");
        Assert.Contains(graph.Edges, edge => edge.SourceId == "scene" && edge.TargetId == "click");
        Assert.Equal(3, graph.Edges.Count(edge => edge.TargetId == "shared"));
        Assert.Contains(graph.Edges, edge => edge.SourceId == "recursive" && edge.TargetId == "recursive");
        Assert.Contains(graph.Edges, edge => edge.SourceId == "cycle-a" && edge.TargetId == "cycle-b");
        Assert.Contains(graph.Edges, edge => edge.SourceId == "cycle-b" && edge.TargetId == "cycle-a");
        Assert.DoesNotContain(graph.Edges, edge => edge.SourceId == "isolated" || edge.TargetId == "isolated");

        GraphModel stress = FixtureGraphs.CreateLargeCoordinateGraph();
        Assert.Equal(-1_000_000_000, stress.FindNode("negative")!.Position.X);
        Assert.Equal(1_000_000_000, stress.FindNode("positive")!.Position.X);
    }

    [Fact]
    public void CubicRoutesHaveFiniteSamplesTangentsAndArcLengthProgression()
    {
        GraphModel graph = FixtureGraphs.CreateProgramFlow();
        GraphEdge edge = graph.Edges.Single(item => item.Id == "entry-scene");
        CubicCurve curve = GraphLayout.Route(edge, graph.FindNode(edge.SourceId)!, graph.FindNode(edge.TargetId)!, 0);
        IReadOnlyList<WorldPoint> samples = curve.Sample(24);

        Assert.Equal(25, samples.Count);
        Assert.Equal(curve.Start, samples[0]);
        Assert.Equal(curve.End, samples[^1]);
        Assert.All(samples, point => Assert.True(double.IsFinite(point.X) && double.IsFinite(point.Y)));
        Assert.NotEqual(new WorldPoint(0, 0), curve.TangentAt(1));
        WorldPoint firstPulse = curve.PointAtLengthFraction(.2);
        WorldPoint secondPulse = curve.PointAtLengthFraction(.7);
        Assert.NotEqual(firstPulse, secondPulse);
    }

    [Fact]
    public void PanUsesViewDipsAndCaptureLossCancelsTheGesture()
    {
        var camera = new CanvasCamera();
        var interaction = new CanvasInteraction();
        interaction.BeginPan(150, 120);

        Assert.True(interaction.UpdatePan(-20, 240, camera));
        Assert.Equal(170, camera.OriginX);
        Assert.Equal(-120, camera.OriginY);
        Assert.True(interaction.Cancel());
        Assert.False(interaction.IsPanning);
        Assert.False(interaction.UpdatePan(200, 200, camera));
        Assert.False(interaction.Cancel());
    }

    [Fact]
    public void WheelPansVerticallyAndHorizontallyWithFractionalDeltasAtEventDpi()
    {
        var scene = new VisualiserScene();
        ElementFrame arranged = ArrangeScene(scene);
        DrawRect viewport = arranged.Elements.Single(element => element.Id == "graph-viewport").Bounds;
        DrawRect before = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        const uint dpi = 144;
        double pointerX = viewport.X + viewport.Width / 2;
        double pointerY = viewport.Y + viewport.Height / 2;

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, 60)));
        DrawRect afterVertical = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        Assert.Equal(before.X, afterVertical.X, 3);
        Assert.Equal(before.Y + 20, afterVertical.Y, 3);
        Assert.Equal(before.Width, afterVertical.Width, 3);

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, -30,
            horizontalWheel: true)));
        DrawRect afterHorizontal = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        Assert.Equal(afterVertical.X + 10, afterHorizontal.X, 3);
        Assert.Equal(afterVertical.Y, afterHorizontal.Y, 3);

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, 30,
            horizontalWheel: true)));
        DrawRect afterHorizontalReverse = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        Assert.Equal(afterVertical.X, afterHorizontalReverse.X, 3);
        Assert.Equal(afterVertical.Y, afterHorizontalReverse.Y, 3);

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, 30, shift: true)));
        DrawRect afterShift = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        Assert.Equal(afterHorizontalReverse.X + 10, afterShift.X, 3);
        Assert.Equal(afterHorizontalReverse.Y, afterShift.Y, 3);
    }

    [Fact]
    public void ControlWheelZoomsAtThePointerAndOrdinaryWheelDoesNotZoom()
    {
        var scene = new VisualiserScene();
        ElementFrame arranged = ArrangeScene(scene);
        DrawRect viewport = arranged.Elements.Single(element => element.Id == "graph-viewport").Bounds;
        DrawRect before = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        double pointerX = viewport.X + viewport.Width * .45;
        double pointerY = viewport.Y + viewport.Height * .55;
        const uint dpi = 144;

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, 120, control: true)));
        DrawRect after = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        LogicalPoint actualPointer = WindowsUiGeometry.ClientPixelsToDips(
            (int)Math.Round(pointerX * dpi / 96), (int)Math.Round(pointerY * dpi / 96), dpi);
        Assert.Equal(before.Width * 1.15, after.Width, 2);
        Assert.Equal(actualPointer.X + (before.X - actualPointer.X) * 1.15, after.X, 2);
        Assert.Equal(actualPointer.Y + (before.Y - actualPointer.Y) * 1.15, after.Y, 2);

        Assert.True(scene.HandleInput(WheelInput(arranged, pointerX, pointerY, dpi, 120)));
        DrawRect afterPan = NodeBounds(scene.PresentFrame(arranged), "Program.Main");
        Assert.Equal(after.Width, afterPan.Width, 2);
    }

    [Fact]
    public void WheelInputOutsideViewportIsIgnored()
    {
        var scene = new VisualiserScene();
        ElementFrame arranged = ArrangeScene(scene);
        DrawRect viewport = arranged.Elements.Single(element => element.Id == "graph-viewport").Bounds;
        DrawRect before = NodeBounds(scene.PresentFrame(arranged), "Program.Main");

        Assert.False(scene.HandleInput(WheelInput(arranged, viewport.Right + 20, viewport.Bottom + 20, 96, 120,
            control: true)));
        DrawRect after = NodeBounds(scene.PresentFrame(arranged), "Program.Main");

        Assert.Equal(before, after);
    }

    [Fact]
    public void NodePickingUsesReversePaintOrderAndRejectsPointsOutsideTheViewport()
    {
        GraphNode first = new("first", "First", "fixture", new(10, 10), 90, 90, new(.2f, .3f, .4f));
        GraphNode second = new("second", "Second", "fixture", new(40, 40), 90, 90, new(.4f, .5f, .6f));
        var graph = new GraphModel([first, second], []);
        var presenter = new GraphPresenter();

        Assert.Equal(second, presenter.HitTestNode(graph, new(), new(0, 0, 100, 100), 60, 60));
        Assert.Null(presenter.HitTestNode(graph, new(), new(0, 0, 100, 100), -1, 50));
        Assert.Null(presenter.HitTestNode(graph, new(), new(0, 0, 100, 100), 160, 50));
    }

    [Fact]
    public void PresenterKeepsCrossingCurvesAndProvenanceWhileCullingOffscreenCards()
    {
        GraphNode left = new("left", "Left", "fixture", new(-500, 60), 100, 60, new(.2f, .3f, .4f));
        GraphNode right = new("right", "Right", "fixture", new(500, 60), 100, 60, new(.4f, .5f, .6f));
        var graph = new GraphModel([left, right], [new("crossing", "left", "right")]);
        var viewport = new DrawRect(0, 0, 200, 200);
        var elements = new ArrangedElement("root/graph-viewport", "graph-viewport", viewport,
            new() { Background = new(new(.03f, .04f, .05f)), Interaction = new("canvas", 8) });
        var sidebar = new ArrangedElement("root/sidebar", "sidebar", new(210, 0, 100, 200), new());
        DrawCommand[] initialCommands =
        [
            new RoundedRectangleCommand(viewport, 8, new(.03f, .04f, .05f)),
            new RoundedBorderCommand(viewport, 8, 1, new(.2f, .25f, .36f)),
            new RoundedRectangleCommand(sidebar.Bounds, 8, new(.08f, .09f, .1f))
        ];
        DrawCommandSource[] initialSources = [new(elements.Path), new(elements.Path), new(sidebar.Path)];
        var frame = new ElementFrame(new(0, 0, 310, 200), initialCommands, [elements, sidebar])
        {
            CommandSources = initialSources
        };
        var presenter = new GraphPresenter();

        ElementFrame presented = presenter.PresentFrame(frame, graph, new(), null, 0);

        Assert.Equal(presented.Commands.Count, presented.CommandSources.Count);
        Assert.Equal(initialCommands[0], presented.Commands[0]);
        Assert.Equal(initialCommands[1], presented.Commands[^2]);
        Assert.Equal(initialCommands[2], presented.Commands[^1]);
        Assert.NotEmpty(presented.Commands.OfType<LineSegmentCommand>());
        Assert.Empty(presented.Commands.OfType<TextBoxCommand>());
        Assert.Contains(presented.Commands, command => command is PushClipCommand);
        Assert.Contains(presented.Commands, command => command is PopClipCommand);
        Assert.All(presented.CommandSources.Skip(1).SkipLast(2),
            source => Assert.Equal(elements.Path, source.ElementPath));
        DrawingClipScope.Validate(presented.Commands);
    }

    [Fact]
    public void ArrowheadsPointAlongTheCurveAndPulsesProgressOverTime()
    {
        GraphModel graph = FixtureGraphs.CreateProgramFlow();
        GraphEdge edge = graph.Edges.Single(item => item.Id == "entry-scene");
        CubicCurve curve = GraphLayout.Route(edge, graph.FindNode(edge.SourceId)!, graph.FindNode(edge.TargetId)!, 0);
        IReadOnlyList<(WorldPoint Start, WorldPoint End)> arrow = GraphPresenter.CreateArrowhead(curve, 12);
        WorldPoint tangent = curve.TangentAt(1);
        WorldPoint firstWing = arrow[0].End;

        Assert.Equal(2, arrow.Count);
        Assert.Equal(curve.End, arrow[0].Start);
        Assert.True((firstWing.X - curve.End.X) * tangent.X + (firstWing.Y - curve.End.Y) * tangent.Y < 0);
        Assert.NotEqual(GraphPresenter.PulseFraction(0, 0), GraphPresenter.PulseFraction(.5, 0));
    }

    [Fact]
    public void PixelInputUsesEventDpiForLogicalPointerCoordinates()
    {
        LogicalPoint point = WindowsUiGeometry.ClientPixelsToDips(150, -75, 144);

        Assert.Equal(100, point.X);
        Assert.Equal(-50, point.Y);
    }

    [Fact]
    public void GraphModelRejectsDuplicateNodesAndUnknownEdgeEndpoints()
    {
        GraphNode node = new("one", "One", "fixture", new(0, 0), 10, 10, new(.2f, .3f, .4f));
        Assert.Throws<ArgumentException>(() => new GraphModel([node, node], []));
        Assert.Throws<ArgumentException>(() => new GraphModel([node], [new("bad", "one", "missing")]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new GraphModel(
            [node with { Position = new(double.NaN, 0) }], []));
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 22);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 22);
    }

    private static ElementFrame ArrangeScene(VisualiserScene scene)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        return adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
    }

    private static DrawRect NodeBounds(ElementFrame frame, string title)
    {
        int titleIndex = frame.Commands.ToList().FindIndex(command =>
            command is TextBoxCommand text && text.Text == title);
        Assert.True(titleIndex >= 2);
        return Assert.IsType<RoundedRectangleCommand>(frame.Commands[titleIndex - 2]).Bounds;
    }

    private static WindowsUiInputEvent WheelInput(ElementFrame frame, double xDips, double yDips, uint dpi,
        int wheelDelta, bool control = false, bool shift = false, bool horizontalWheel = false)
    {
        string viewportPath = frame.Elements.Single(element => element.Id == "graph-viewport").Path;
        return new(WindowsUiInputKind.PointerWheel, frame, viewportPath, null,
            (int)Math.Round(xDips * dpi / 96), (int)Math.Round(yDips * dpi / 96), dpi, 0,
            Shift: shift, Control: control, WheelDelta: wheelDelta, HorizontalWheel: horizontalWheel);
    }
}