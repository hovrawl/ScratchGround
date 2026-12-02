using ScratchGround;

namespace ScratchGround.Tests;

public class ElementAspectRendererTests
{
    private static readonly DrawColor Blue = new(.2f, .4f, .8f);
    private static readonly DrawColor White = new(1, 1, 1);
    private static readonly TextStyle Style = new("Test font", 16);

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

    public enum BorderBehavior
    {
        Replace,
        Delegate,
        Suppress
    }

    private sealed class BorderOverride(BorderBehavior behavior) : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element)
        {
            if (element.Id != "target")
            {
                return base.CreateBorderCommands(element);
            }

            return behavior switch
            {
                BorderBehavior.Replace when element.Options.Border is { } border =>
                    [new RoundedBorderCommand(element.Bounds, border.Radius, border.Width, new(1, 0, 1))],
                BorderBehavior.Delegate => base.CreateBorderCommands(element),
                BorderBehavior.Suppress => Array.Empty<DrawCommand>(),
                _ => base.CreateBorderCommands(element)
            };
        }
    }

    private sealed class MultiCommandBorderRenderer : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element) =>
            element.Id == "target"
                ?
                [
                    new RoundedBorderCommand(element.Bounds, 4, 2, White),
                    new RoundedRectangleCommand(element.Bounds, 3, Blue)
                ]
                : base.CreateBorderCommands(element);
    }

    private sealed class ObservingRenderer : ElementAspectRenderer
    {
        public List<DrawRect> BackgroundBounds { get; } = [];

        public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
        {
            BackgroundBounds.Add(element.Bounds);
            return base.CreateBackgroundCommands(element);
        }
    }

    private sealed class ThrowOnceRenderer : ElementAspectRenderer
    {
        private bool shouldThrow = true;

        public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element)
        {
            if (shouldThrow)
            {
                shouldThrow = false;
                throw new InvalidOperationException("Test rendering failure.");
            }

            return base.CreateBorderCommands(element);
        }
    }

    [Fact]
    public void ExplicitDefaultRendererMatchesImplicitDefaults()
    {
        IReadOnlyList<ElementDescription> description = DescriptionWithTextAndBorder();
        ElementFrame implicitDefaults;
        ElementFrame explicitDefaults;
        using (var adapter = new ClayLayoutAdapter(new Measuring()))
        {
            implicitDefaults = adapter.Arrange(description, 200, 100);
        }

        using (var adapter = new ClayLayoutAdapter(new Measuring(), new ElementAspectRenderer()))
        {
            explicitDefaults = adapter.Arrange(description, 200, 100);
        }

        Assert.Equal(implicitDefaults.Commands, explicitDefaults.Commands);
        Assert.Equal(implicitDefaults.CommandSources, explicitDefaults.CommandSources);
        Assert.Equal(implicitDefaults.Elements, explicitDefaults.Elements);
    }

    [Theory]
    [InlineData(BorderBehavior.Replace)]
    [InlineData(BorderBehavior.Delegate)]
    [InlineData(BorderBehavior.Suppress)]
    public void BorderOverrideCanReplaceDelegateOrSuppressWithoutChangingOtherAspects(BorderBehavior behavior)
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new BorderOverride(behavior));

        ElementFrame frame = adapter.Arrange(DescriptionWithTextAndBorder(), 200, 100);

        Assert.IsType<RoundedRectangleCommand>(frame.Commands[0]);
        Assert.IsType<TextBoxCommand>(frame.Commands[1]);
        RoundedBorderCommand? border = frame.Commands.OfType<RoundedBorderCommand>().SingleOrDefault();
        switch (behavior)
        {
            case BorderBehavior.Replace:
                Assert.NotNull(border);
                Assert.Equal(new DrawColor(1, 0, 1), border.Color);
                break;
            case BorderBehavior.Delegate:
                Assert.NotNull(border);
                Assert.Equal(new DrawColor(0.1f, 0.2f, 0.3f), border.Color);
                break;
            case BorderBehavior.Suppress:
                Assert.Null(border);
                Assert.Equal(2, frame.Commands.Count);
                break;
        }
    }

    [Fact]
    public void ParentContentPrecedesChildrenAndParentBorderFollowsThem()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = adapter.Arrange(ParentWithChild(), 200, 100);

        Assert.Collection(frame.Commands,
            command => Assert.IsType<RoundedRectangleCommand>(command),
            command => Assert.IsType<RoundedRectangleCommand>(command),
            command => Assert.IsType<TextBoxCommand>(command),
            command => Assert.IsType<RoundedBorderCommand>(command),
            command => Assert.IsType<RoundedBorderCommand>(command));
        string parentPath = PathFor(frame, "parent");
        string childPath = PathFor(frame, "child");
        Assert.Equal(parentPath, frame.CommandSources[0].ElementPath);
        Assert.Equal(childPath, frame.CommandSources[1].ElementPath);
        Assert.Equal(childPath, frame.CommandSources[2].ElementPath);
        Assert.Equal(childPath, frame.CommandSources[3].ElementPath);
        Assert.Equal(parentPath, frame.CommandSources[4].ElementPath);
    }

    [Fact]
    public void EveryCommandFromAnOverrideGetsItsElementProvenance()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new MultiCommandBorderRenderer());

        ElementFrame frame = adapter.Arrange(DescriptionWithTextAndBorder(), 200, 100);

        Assert.Equal(frame.Commands.Count, frame.CommandSources.Count);
        Assert.Equal(Enumerable.Repeat(PathFor(frame, "target"), 4),
            frame.CommandSources.Select(source => source.ElementPath));
        Assert.IsType<RoundedBorderCommand>(frame.Commands[^2]);
        Assert.IsType<RoundedRectangleCommand>(frame.Commands[^1]);
    }

    [Fact]
    public void WrappedTextIsRenderedOnlyOnceUsingFinalPassGeometry()
    {
        var measurer = new WrappedMeasuring();
        var renderer = new ObservingRenderer();
        using var adapter = new ClayLayoutAdapter(measurer, renderer);
        UiBuilder ui = new();
        using (ui.OpenElement("wrapped", new()
               {
                   Layout = new() { Width = ElementSize.Grow },
                   Background = new(Blue),
                   Text = new("wrapped text", Style, White, Wrap: true)
               }))
        {
        }

        ElementFrame frame = adapter.Arrange(ui.Complete(), 120, 100);

        Assert.Equal(1, measurer.WrappedMeasureCalls);
        Assert.Equal(new DrawRect(0, 0, 120, 40), Assert.Single(renderer.BackgroundBounds));
        Assert.Equal(new DrawRect(0, 0, 120, 40), Assert.Single(frame.Elements).Bounds);
    }

    [Fact]
    public void RendererFailureDoesNotLeaveAdapterInNativeLayoutScope()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new ThrowOnceRenderer());
        IReadOnlyList<ElementDescription> description = DescriptionWithTextAndBorder();

        Assert.Throws<InvalidOperationException>(() => adapter.Arrange(description, 200, 100));
        ElementFrame recovered = adapter.Arrange(description, 200, 100);

        Assert.Contains(recovered.Commands, command => command is RoundedBorderCommand);
    }

    [Fact]
    public void OverriddenBuiltInCommandKeepsPresentationAndHitTestingAligned()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring(), new MultiCommandBorderRenderer());
        UiBuilder ui = new();
        using (ui.OpenElement("target", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(30) },
                   Border = new(Blue, 2),
                   Interaction = new("activate")
               }))
        {
        }

        ElementFrame resting = adapter.Arrange(ui.Complete(), 100, 100);
        string targetPath = PathFor(resting, "target");
        ElementFrame presented = ElementPresentation.TranslateSubtree(resting, targetPath, 20, 10);

        RoundedRectangleCommand customCommand = Assert.IsType<RoundedRectangleCommand>(resting.Commands[^1]);
        RoundedRectangleCommand translatedCommand = Assert.IsType<RoundedRectangleCommand>(presented.Commands[^1]);
        Assert.Equal(customCommand.Bounds with { X = 20, Y = 10 }, translatedCommand.Bounds);
        Assert.Equal("target", resting.HitTest(20, 15)?.Id);
        Assert.Equal("target", presented.HitTest(40, 25)?.Id);
        Assert.Null(presented.HitTest(10, 15));
    }

    private static string PathFor(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id).Path;

    private static IReadOnlyList<ElementDescription> DescriptionWithTextAndBorder()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("target", new()
               {
                   Background = new(Blue, 5),
                   Border = new(new(0.1f, 0.2f, 0.3f), 2, 5),
                   Text = new("label", Style, White)
               }))
        {
        }

        return ui.Complete();
    }

    private static IReadOnlyList<ElementDescription> ParentWithChild()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("parent", new()
               {
                   Background = new(Blue),
                   Border = new(White, 1)
               }))
        {
            using (ui.OpenElement("child", new()
                   {
                       Background = new(White),
                       Border = new(Blue, 1),
                       Text = new("child", Style, Blue)
                   }))
            {
            }
        }

        return ui.Complete();
    }
}