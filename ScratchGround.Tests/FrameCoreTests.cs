namespace ScratchGround.Tests;

public sealed class FrameCoreTests
{
    private const uint Dpi = 96;

    [Fact]
    public void ArrangeLaysOutInDipsAndKeepsThePresentedFrame()
    {
        var core = new FrameCore(new Measuring());
        ElementFrame? arranged = null;

        ElementFrame presented = core.Arrange(Scene(Blue), 600, 300, 192, frame =>
        {
            arranged = frame;
            return frame with { };
        });

        Assert.NotNull(arranged);
        Assert.Equal(300, arranged!.Viewport.Width);
        Assert.Equal(150, arranged.Viewport.Height);
        Assert.Same(presented, core.Frame);
        Assert.NotSame(arranged, core.Frame);
    }

    [Fact]
    public void DirtyRegionIsFullUntilAFrameIsRenderedThenFollowsChanges()
    {
        var core = new FrameCore(new Measuring());

        core.Arrange(Scene(Blue), 400, 200, Dpi, null);
        Assert.Equal(DirtyRegionKind.FullSurface, core.DirtyRegion(false, 400, 200, Dpi).Kind);
        core.MarkRendered();

        core.Arrange(Scene(Blue), 400, 200, Dpi, null);
        Assert.Equal(DirtyRegionKind.Unchanged, core.DirtyRegion(false, 400, 200, Dpi).Kind);
        Assert.Equal(DirtyRegionKind.FullSurface, core.DirtyRegion(true, 400, 200, Dpi).Kind);

        core.Arrange(Scene(Red), 400, 200, Dpi, null);
        Assert.Equal(DirtyRegionKind.Partial, core.DirtyRegion(false, 400, 200, Dpi).Kind);

        core.ForgetRendered();
        Assert.Equal(DirtyRegionKind.FullSurface, core.DirtyRegion(false, 400, 200, Dpi).Kind);
    }

    [Fact]
    public void PressAndReleaseOnTheSameInteractiveElementActivatesIt()
    {
        var core = new FrameCore(new Measuring());
        core.Arrange(Scene(Blue), 400, 200, Dpi, null);

        ArrangedElement? pressed = core.Press(10, 10, Dpi);
        Assert.Equal("add", pressed?.Id);
        Assert.True(core.HasPress);

        PointerRelease release = core.Release(12, 12, Dpi);
        Assert.False(core.HasPress);
        Assert.Equal("add", release.Released?.Id);
        Assert.Same(release.Released, release.Activated);
    }

    [Fact]
    public void AFingerThatMovesPastTheSlopDropsThePressButAMouseKeepsIt()
    {
        var core = new FrameCore(new Measuring());
        core.Arrange(Scene(Blue), 400, 200, Dpi, null);

        core.PressDips(10, 10);
        core.MovedDips(14, 16, UiPointerKind.Touch);
        Assert.True(core.HasPress);
        core.MovedDips(10, 30, UiPointerKind.Touch);
        Assert.False(core.HasPress);
        Assert.Null(core.ReleaseDips(10, 10).Activated);

        core.PressDips(10, 10);
        core.MovedDips(10, 60, UiPointerKind.Mouse);
        Assert.True(core.HasPress);
    }

    [Fact]
    public void ReleaseElsewhereOrAfterCancelActivatesNothing()
    {
        var core = new FrameCore(new Measuring());
        core.Arrange(Scene(Blue), 400, 200, Dpi, null);

        core.Press(10, 10, Dpi);
        PointerRelease outside = core.Release(390, 190, Dpi);
        Assert.Null(outside.Activated);

        core.Press(10, 10, Dpi);
        core.CancelPress();
        Assert.False(core.HasPress);
        Assert.Null(core.Release(10, 10, Dpi).Activated);

        Assert.Null(core.Release(10, 10, Dpi).Activated);
    }

    [Fact]
    public void PressOnAPlainElementStartsNoPress()
    {
        var core = new FrameCore(new Measuring());
        core.Arrange(Scene(Blue), 400, 200, Dpi, null);

        ArrangedElement? target = core.Press(10, 150, Dpi);

        Assert.Null(target?.Options.Interaction);
        Assert.False(core.HasPress);
        Assert.Null(core.Release(10, 150, Dpi).Activated);
    }

    [Fact]
    public void HitTestAndCursorWorkBeforeAndAfterTheFirstFrame()
    {
        var core = new FrameCore();
        Assert.Null(core.HitTest(10, 10, Dpi));
        Assert.Equal(UiCursor.Default, core.ResolveCursor(true, 10, 10, Dpi));

        core.SetUpLayout(new Measuring());
        core.Arrange(Scene(Blue), 400, 200, Dpi, null);
        Assert.Equal("add", core.HitTest(10, 10, Dpi)?.Id);
        Assert.Equal(UiCursor.Default, core.ResolveCursor(false, 10, 10, Dpi));
        Assert.Equal(core.Frame!.ResolveCursorPixels(10, 10, Dpi), core.ResolveCursor(true, 10, 10, Dpi));
    }

    [Fact]
    public void DirtyRegionBeforeAnyFrameIsFull()
    {
        var core = new FrameCore();
        Assert.Equal(DirtyRegionKind.FullSurface, core.DirtyRegion(false, 10, 10, Dpi).Kind);
    }

    private static readonly DrawColor Blue = new(0.2f, 0.4f, 0.8f);
    private static readonly DrawColor Red = new(0.8f, 0.2f, 0.2f);

    [Fact]
    public void AHostsAspectRendererDrawsTheAppsOwnAspects()
    {
        var core = new FrameCore();
        core.SetUpLayout(new Measuring(), aspectRenderer: new MarkRenderer());
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(20) },
                   PaintAspects = [new Mark(Blue)]
               }))
        {
        }

        ElementFrame frame = core.Arrange(ui.Complete(), 100, 100, Dpi, null);
        Assert.Contains(frame.Commands, command => command is EllipseCommand { Fill: var fill } && fill == Blue);
    }

    private sealed record Mark(DrawColor Color) : IElementPaintAspect;

    private sealed class MarkRenderer : ElementAspectRenderer
    {
        public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element) =>
            element.Options.PaintAspects.OfType<Mark>().FirstOrDefault() is { } mark
                ? [new EllipseCommand(element.Bounds, Fill: mark.Color)]
                : base.CreateOverlayCommands(element);
    }

    private static IReadOnlyList<ElementDescription> Scene(DrawColor buttonColor)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement("add", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(40) },
                       Background = new ElementBackground(buttonColor, 6),
                       Interaction = new ElementInteraction("add", 6)
                   }))
            {
            }

            using (ui.OpenElement("panel", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Background = new ElementBackground(new DrawColor(0.1f, 0.1f, 0.1f))
                   }))
            {
            }
        }

        return ui.Complete();
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 7, 18);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 7, shape.MaxWidth), 18);
    }
}
