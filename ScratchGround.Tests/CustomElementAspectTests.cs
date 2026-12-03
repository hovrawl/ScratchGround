using ScratchGround;

namespace ScratchGround.Tests;

public class CustomElementAspectTests
{
    private static readonly DrawColor Blue = new(.2f, .4f, .8f);
    private static readonly DrawColor White = new(1, 1, 1);
    private static readonly DrawColor UnderlayColor = new(0, 1, 0);
    private static readonly DrawColor OverlayColor = new(1, 0, 1);
    private static readonly DrawColor ChildColor = new(1, 1, 0);
    private static readonly TextStyle Style = new("Test font", 16);

    private sealed record PaintMarker(DrawColor UnderlayColor, DrawColor OverlayColor) : IElementPaintAspect;

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 20);
    }

    private sealed class WrappedMeasuring : ITextLayoutMeasurer
    {
        public int WrappedMeasureCalls { get; private set; }

        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 20);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            WrappedMeasureCalls++;
            return new(shape.MaxWidth, 40);
        }
    }

    private sealed class PaintRenderer : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element) =>
            element.Options.PaintAspects.OfType<PaintMarker>()
                .Select(aspect => (DrawCommand)new RoundedRectangleCommand(element.Bounds, 0, aspect.UnderlayColor))
                .ToArray();

        public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element) =>
            element.Options.PaintAspects.OfType<PaintMarker>()
                .Select(aspect => (DrawCommand)new RoundedBorderCommand(element.Bounds, 0, 3, aspect.OverlayColor))
                .ToArray();
    }

    private sealed class PaintObserver : ElementAspectRenderer
    {
        public List<DrawRect> UnderlayBounds { get; } = [];
        public List<DrawRect> OverlayBounds { get; } = [];

        public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
        {
            if (element.Options.PaintAspects.OfType<PaintMarker>().Any())
            {
                UnderlayBounds.Add(element.Bounds);
            }

            return base.CreateUnderlayCommands(element);
        }

        public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element)
        {
            if (element.Options.PaintAspects.OfType<PaintMarker>().Any())
            {
                OverlayBounds.Add(element.Bounds);
            }

            return base.CreateOverlayCommands(element);
        }
    }

    private sealed class ThrowOnceRenderer : ElementAspectRenderer
    {
        private bool shouldThrow = true;

        public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element)
        {
            if (!element.Options.PaintAspects.OfType<PaintMarker>().Any())
            {
                return base.CreateUnderlayCommands(element);
            }

            if (shouldThrow)
            {
                shouldThrow = false;
                throw new InvalidOperationException("Test custom aspect failure.");
            }

            return [new RoundedRectangleCommand(element.Bounds, 0, UnderlayColor)];
        }
    }

    [Fact]
    public void PaintAspectCollectionIsCopiedAndExposedReadOnly()
    {
        PaintMarker first = new(UnderlayColor, OverlayColor);
        PaintMarker second = new(Blue, White);
        List<IElementPaintAspect> supplied = [first];

        ElementOptions options = new() { PaintAspects = supplied };
        supplied.Add(second);

        Assert.Equal([first], options.PaintAspects);
        Assert.Throws<NotSupportedException>(() =>
            ((IList<IElementPaintAspect>)options.PaintAspects).Add(second));
        Assert.Throws<ArgumentNullException>(() => new ElementOptions { PaintAspects = null! });
        Assert.Throws<ArgumentException>(() =>
            new ElementOptions { PaintAspects = new IElementPaintAspect[] { null! } });
    }

    [Fact]
    public void UnhandledCustomAspectsAreNoOpsForDefaultRendererAndLayout()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame ordinary = adapter.Arrange(DescriptionWithPaintAspect(false), 200, 100);
        ElementFrame withCustomAspect = adapter.Arrange(DescriptionWithPaintAspect(true), 200, 100);

        Assert.Equal(ordinary.Commands, withCustomAspect.Commands);
        Assert.Equal(ordinary.Elements.Select(element => element.Bounds),
            withCustomAspect.Elements.Select(element => element.Bounds));
        Assert.Equal(ordinary.HitTest(10, 10)?.Path, withCustomAspect.HitTest(10, 10)?.Path);
        ArrangedElement element = Assert.Single(withCustomAspect.Elements);
        var renderer = new ElementAspectRenderer();
        Assert.Empty(renderer.CreateUnderlayCommands(element));
        Assert.Empty(renderer.CreateOverlayCommands(element));
    }

    [Fact]
    public void CustomPaintHooksFollowLayerOrderAndAttachElementProvenance()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new PaintRenderer());
        ElementFrame frame = adapter.Arrange(ParentWithCustomPaint(), 200, 100);

        Assert.Collection(frame.Commands,
            command => Assert.Equal(Blue, Assert.IsType<RoundedRectangleCommand>(command).Color),
            command => Assert.Equal(UnderlayColor, Assert.IsType<RoundedRectangleCommand>(command).Color),
            command => Assert.Equal(ChildColor, Assert.IsType<RoundedRectangleCommand>(command).Color),
            command => Assert.IsType<TextBoxCommand>(command),
            command => Assert.Equal(White, Assert.IsType<RoundedBorderCommand>(command).Color),
            command => Assert.Equal(OverlayColor, Assert.IsType<RoundedBorderCommand>(command).Color));

        string parentPath = Assert.Single(frame.Elements, element => element.Id == "parent").Path;
        string childPath = Assert.Single(frame.Elements, element => element.Id == "child").Path;
        Assert.Equal([parentPath, parentPath, childPath, childPath, parentPath, parentPath],
            frame.CommandSources.Select(source => source.ElementPath));
        Assert.Equal(frame.Commands.Count, frame.CommandSources.Count);
    }

    [Fact]
    public void CustomCommandsTransformWithElementAndPresentedHitTesting()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new PaintRenderer());
        ElementFrame resting = adapter.Arrange(ParentWithCustomPaint(interactive: true), 200, 100);
        ArrangedElement target = Assert.Single(resting.Elements, element => element.Id == "parent");
        ElementFrame presented = ElementPresentation.TranslateSubtree(resting, target.Path, 30, 10);

        RoundedRectangleCommand restingUnderlay = Assert.Single(resting.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Color == UnderlayColor);
        RoundedRectangleCommand movedUnderlay = Assert.Single(presented.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Color == UnderlayColor);
        RoundedBorderCommand restingOverlay = Assert.Single(resting.Commands.OfType<RoundedBorderCommand>(),
            command => command.Color == OverlayColor);
        RoundedBorderCommand movedOverlay = Assert.Single(presented.Commands.OfType<RoundedBorderCommand>(),
            command => command.Color == OverlayColor);

        Assert.Equal(
            restingUnderlay.Bounds with { X = restingUnderlay.Bounds.X + 30, Y = restingUnderlay.Bounds.Y + 10 },
            movedUnderlay.Bounds);
        Assert.Equal(restingOverlay.Bounds with { X = restingOverlay.Bounds.X + 30, Y = restingOverlay.Bounds.Y + 10 },
            movedOverlay.Bounds);
        Assert.Equal("parent", resting.HitTest(10, 10)?.Id);
        Assert.Null(presented.HitTest(10, 10));
        Assert.Equal("parent", presented.HitTest(40, 20)?.Id);
    }

    [Fact]
    public void WrappedCustomPaintHooksRunOnceWithFinalGeometry()
    {
        var measurer = new WrappedMeasuring();
        var renderer = new PaintObserver();
        using var adapter = new ClayLayoutAdapter(measurer, renderer);
        UiBuilder builder = new();
        using (builder.OpenElement("wrapped", new()
               {
                   Layout = new() { Width = ElementSize.Grow },
                   Text = new("wrapped text", Style, White, Wrap: true),
                   PaintAspects = [new PaintMarker(UnderlayColor, OverlayColor)]
               }))
        {
        }

        ElementFrame frame = adapter.Arrange(builder.Complete(), 120, 100);

        Assert.Equal(1, measurer.WrappedMeasureCalls);
        Assert.Equal([new DrawRect(0, 0, 120, 40)], renderer.UnderlayBounds);
        Assert.Equal([new DrawRect(0, 0, 120, 40)], renderer.OverlayBounds);
        Assert.Equal(new DrawRect(0, 0, 120, 40), Assert.Single(frame.Elements).Bounds);
    }

    [Fact]
    public void CustomAspectFailureLeavesAdapterReadyForNextArrange()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new ThrowOnceRenderer());

        Assert.Throws<InvalidOperationException>(() =>
            adapter.Arrange(ParentWithCustomPaint(), 200, 100));
        ElementFrame recovered = adapter.Arrange(ParentWithCustomPaint(), 200, 100);

        Assert.Single(recovered.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Color == UnderlayColor);
        Assert.Equal(recovered.Commands.Count, recovered.CommandSources.Count);
    }

    private static IReadOnlyList<ElementDescription> DescriptionWithPaintAspect(bool includeAspect)
    {
        UiBuilder builder = new();
        using (builder.OpenElement("target", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(30) },
                   Background = new(Blue),
                   Interaction = new("activate"),
                   PaintAspects = includeAspect
                       ? [new PaintMarker(UnderlayColor, OverlayColor)]
                       : Array.Empty<IElementPaintAspect>()
               }))
        {
        }

        return builder.Complete();
    }

    private static IReadOnlyList<ElementDescription> ParentWithCustomPaint(bool interactive = false)
    {
        UiBuilder builder = new();
        using (builder.OpenElement("parent", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(60) },
                   Background = new(Blue),
                   Border = new(White, 1),
                   Interaction = interactive ? new("target") : null,
                   PaintAspects = [new PaintMarker(UnderlayColor, OverlayColor)]
               }))
        {
            using (builder.OpenElement("child", new()
                   {
                       Layout = new() { Width = ElementSize.Fixed(50), Height = ElementSize.Fixed(20) },
                       Background = new(ChildColor),
                       Text = new("child", Style, White)
                   }))
            {
            }
        }

        return builder.Complete();
    }
}