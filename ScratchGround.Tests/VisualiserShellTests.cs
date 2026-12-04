using ScratchGround;
using ScratchGround.Visualiser;

namespace ScratchGround.Tests;

public sealed class VisualiserShellTests
{
    [Fact]
    public void SourceLoaderDoesNotReplaceFixturesBeforeExplicitLoad()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);

        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command =>
            command.Text.Contains("FIXTURE DATA", StringComparison.Ordinal));
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "load-source");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "minimize");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "maximize");
        Assert.Contains(frame.Elements, element => element.Options.Interaction?.Action == "close");
        Assert.Contains(frame.Elements, element => element.Id == "graph-viewport");
    }

    [Fact]
    public void RootWindowUsesMatchingRoundedFillAndBorder()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = adapter.Arrange(scene.Describe(maximized: false), 1120, 720);
        DrawRect rootBounds = frame.Elements.Single(element => element.Id == "root").Bounds;
        RoundedRectangleCommand background = Assert.Single(frame.Commands.OfType<RoundedRectangleCommand>(),
            command => command.Bounds == rootBounds);
        RoundedBorderCommand border = Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(),
            command => command.Bounds == rootBounds);

        Assert.True(background.Radius > 0);
        Assert.Equal(background.Radius, border.Radius);
        Assert.True(border.Width > 0);
    }

    [Fact]
    public void HeaderIsCompactAndFitResetLiveInsideTheGraphViewport()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement toolbar = Assert.Single(frame.Elements, element => element.Id == "toolbar");
        ArrangedElement dragRegion = Assert.Single(frame.Elements, element => element.Id == "header-drag-region");
        ArrangedElement viewport = Assert.Single(frame.Elements, element => element.Id == "graph-viewport");
        ArrangedElement fit = Assert.Single(frame.Elements, element => element.Id == "fit");
        ArrangedElement reset = Assert.Single(frame.Elements, element => element.Id == "reset");
        ArrangedElement minimize = Assert.Single(frame.Elements, element => element.Id == "minimize");
        ArrangedElement maximize = Assert.Single(frame.Elements, element => element.Id == "maximize");
        ArrangedElement close = Assert.Single(frame.Elements, element => element.Id == "close");

        Assert.Contains(frame.Commands.OfType<TextBoxCommand>(), command => command.Text == "CodeVis");
        Assert.True(toolbar.Bounds.Height <= 40);
        Assert.True(minimize.Bounds.Height <= 36);
        Assert.True(maximize.Bounds.Height <= 36);
        Assert.True(close.Bounds.Height <= 36);
        Assert.True(dragRegion.Bounds.Right <= minimize.Bounds.X);
        Assert.True(fit.Bounds.Y >= viewport.Bounds.Y);
        Assert.True(reset.Bounds.Y >= viewport.Bounds.Y);
        Assert.True(fit.Bounds.Right <= viewport.Bounds.Right);
        Assert.True(reset.Bounds.Right <= viewport.Bounds.Right);
    }

    [Fact]
    public void WindowHeaderCanMoveSignedBoundsAndDoesNotMoveWhenMaximized()
    {
        var state = new WindowState(new(-900, -20, 800, 600), 144);
        var applied = new List<(ScreenPixelRect Bounds, uint Dpi)>();

        Assert.True(state.MoveByPixels(-35, 18, (bounds, dpi) => applied.Add((bounds, dpi))));
        Assert.Equal(new(-935, -2, 800, 600), state.CurrentBounds);
        Assert.Equal((new ScreenPixelRect(-935, -2, 800, 600), 144u), Assert.Single(applied));

        WindowsMonitorInfo monitor = new(new(-1920, -100, 1920, 1080), new(-1920, -60, 1920, 1040), 120);
        state.ToggleMaximize(monitor,
            (bounds, dpi) => applied.Add((bounds, dpi)));
        Assert.False(state.MoveByPixels(20, 20, (bounds, dpi) => applied.Add((bounds, dpi))));
        Assert.Equal(new(-1920, -60, 1920, 1040), state.CurrentBounds);
        state.ToggleMaximize(monitor, (bounds, dpi) => applied.Add((bounds, dpi)));
        Assert.Equal(new(-935, -2, 800, 600), state.CurrentBounds);
        Assert.Equal((new ScreenPixelRect(-935, -2, 800, 600), 144u), applied[^1]);
    }

    [Fact]
    public void WorkspacePickerIsAnAnchoredOverlayAndDoesNotReflowTheGraph()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame baseline = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        DrawRect viewportBounds = Assert.Single(baseline.Elements, element => element.Id == "graph-viewport").Bounds;

        Assert.True(scene.Activate("load-source"));
        scene.AdvanceAnimations(.18);
        ElementFrame overlay = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        DrawRect overlaidViewport = Assert.Single(overlay.Elements, element => element.Id == "graph-viewport").Bounds;
        ArrangedElement fileOption = Assert.Single(overlay.Elements, element =>
            element.Options.Interaction?.Action == "pick-source-file");

        Assert.Equal(viewportBounds, overlaidViewport);
        DrawRect anchorBounds = Assert.Single(overlay.Elements, element => element.Id == "workspace-button").Bounds;
        RoundedBorderCommand popupBorder = Assert.Single(overlay.Commands.OfType<RoundedBorderCommand>(),
            command => command.Radius == 8);
        Assert.Equal(anchorBounds.Width, popupBorder.Bounds.Width);
        Assert.Equal(anchorBounds.X, popupBorder.Bounds.X);
        Assert.Equal(fileOption.Path, overlay.HitTest(fileOption.Bounds.X + fileOption.Bounds.Width / 2,
            fileOption.Bounds.Y + fileOption.Bounds.Height / 2)?.Path);
        Assert.DoesNotContain(overlay.Elements, element => element.Id is "picker-choice" or "workspace-candidates");
        Assert.Equal(overlay.Commands.Count, overlay.CommandSources.Count);

        Assert.True(scene.HandleInput(new(WindowsUiInputKind.KeyDown, overlay, null, WindowsUiKey.Escape,
            0, 0, 96, .2)));
        scene.AdvanceAnimations(.38);
        ElementFrame dismissed = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        Assert.DoesNotContain(dismissed.Elements, element =>
            element.Options.Interaction?.Action == "pick-source-file");
    }

    [Fact]
    public void WorkspaceMenuRevealsFromItsAnchorBeforeBecomingInteractive()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame baseline = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement anchor = Assert.Single(baseline.Elements, element => element.Id == "workspace-button");
        Assert.True(scene.Activate("load-source"));

        scene.AdvanceAnimations(.09);
        ElementFrame revealing = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        PushClipCommand revealClip = revealing.Commands.OfType<PushClipCommand>().Last();
        Assert.True(revealClip.Bounds.Y >= anchor.Bounds.Y);
        Assert.True(revealClip.Bounds.Y < anchor.Bounds.Bottom);
        Assert.DoesNotContain(revealing.Elements, element =>
            element.Options.Interaction?.Action == "pick-source-file");

        scene.AdvanceAnimations(.18);
        ElementFrame settled = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        Assert.True(revealClip.Bounds.Height < settled.Commands.OfType<PushClipCommand>().Last().Bounds.Height);
        Assert.Contains(settled.Elements, element => element.Options.Interaction?.Action == "pick-source-file");
    }

    [Fact]
    public void HeaderDragUsesTheDedicatedRegionAndButtonPressAnimates()
    {
        var moves = new List<(int X, int Y)>();
        using var scene = new VisualiserScene(moveWindowByPixels: (x, y) =>
        {
            moves.Add((x, y));
            return true;
        }, textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        ArrangedElement dragRegion = Assert.Single(frame.Elements, element => element.Id == "header-drag-region");
        ArrangedElement workspaceButton = Assert.Single(frame.Elements, element => element.Id == "workspace-button");

        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerDown, frame, dragRegion.Path, null,
            100, 20, 96, 0)));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, dragRegion.Path, null,
            113, 25, 96, .02)));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerUp, frame, dragRegion.Path, null,
            113, 25, 96, .03)));
        Assert.Equal((13, 5), Assert.Single(moves));

        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerDown, frame, workspaceButton.Path, null,
            300, 20, 96, .04)));
        scene.AdvanceAnimations(.1);
        ElementFrame pressed = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        Assert.NotEqual(workspaceButton.Bounds.Y,
            Assert.Single(pressed.Elements, element => element.Id == "workspace-button").Bounds.Y);
    }

    [Fact]
    public void WindowStateFillsTheMonitorWorkAreaAndRestoresSignedBoundsAndDpi()
    {
        ScreenPixelRect restored = new(-1180, 45, 900, 650);
        var state = new WindowState(restored, 120);
        var monitor = new WindowsMonitorInfo(
            new(-1920, -100, 1920, 1080), new(-1920, -60, 1920, 1040), 144);
        var applied = new List<(ScreenPixelRect Bounds, uint Dpi)>();

        state.ToggleMaximize(monitor, (bounds, dpi) => applied.Add((bounds, dpi)));

        Assert.True(state.IsMaximized);
        Assert.Equal(monitor.WorkArea, state.CurrentBounds);
        Assert.Equal((monitor.WorkArea, 144u), Assert.Single(applied));

        state.ToggleMaximize(monitor, (bounds, dpi) => applied.Add((bounds, dpi)));

        Assert.False(state.IsMaximized);
        Assert.Equal(restored, state.CurrentBounds);
        Assert.Equal((restored, 120u), applied[1]);
    }

    [Fact]
    public void FailedBoundsChangeDoesNotCommitMaximiseState()
    {
        ScreenPixelRect restored = new(-500, 60, 900, 650);
        var state = new WindowState(restored, 96);
        var monitor = new WindowsMonitorInfo(new(0, 0, 1600, 900), new(0, 0, 1600, 860), 96);

        Assert.Throws<InvalidOperationException>(() => state.ToggleMaximize(monitor,
            (_, _) => throw new InvalidOperationException("bounds update failed")));

        Assert.False(state.IsMaximized);
        Assert.Equal(restored, state.CurrentBounds);
    }

    [Fact]
    public void HeaderDragDoesNotReverseWhenMovingWindowChangesClientOrigin()
    {
        var moves = new List<(int X, int Y)>();
        bool rejectNextMove = false;
        using var scene = new VisualiserScene(moveWindowByPixels: (x, y) =>
        {
            if ((x == 0 && y == 0) || rejectNextMove)
            {
                rejectNextMove = false;
                return false;
            }

            moves.Add((x, y));
            return true;
        }, textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame frame = scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));
        string path = Assert.Single(frame.Elements, element => element.Id == "header-drag-region").Path;
        scene.HandleInput(new(WindowsUiInputKind.PointerDown, frame, path, null, 100, 20, 96, 0));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, path, null, 110, 25, 96, .01)));
        Assert.False(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, path, null, 100, 20, 96, .02)));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, path, null, 105, 22, 96, .03)));
        rejectNextMove = true;
        Assert.False(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, path, null, 115, 22, 96, .04)));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.PointerMoved, frame, path, null, 120, 24, 96, .05)));
        Assert.Equal(new[] { (10, 5), (5, 2), (5, 2) }, moves);
    }

    [Fact]
    public void DropdownRetractsOnOutsideClickAndReopensWithAnimationAfterCaptureLoss()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementFrame Frame() => scene.PresentFrame(adapter.Arrange(scene.Describe(false), 1120, 720));

        DrawRect Popup(ElementFrame frame) => frame.Commands.Select((command, index) =>
                (command, source: frame.CommandSources[index]))
            .Where(item => item.source.ElementPath == "root/app-overlay")
            .Select(item => item.command).OfType<RoundedRectangleCommand>().First().Bounds;

        Frame();
        scene.Activate("load-source");
        scene.AdvanceAnimations(.18);
        ElementFrame opened = Frame();
        DrawRect resting = Popup(opened);
        ArrangedElement anchor = opened.Elements.Single(element => element.Id == "workspace-button");
        string outside = opened.Elements.Single(element => element.Id == "header-drag-region").Path;
        scene.HandleInput(new(WindowsUiInputKind.PointerDown, opened, outside, null, 100, 20, 96, .18));
        scene.HandleInput(new(WindowsUiInputKind.PointerCaptureLost, opened, null, null, -1, -1, 96, .18));
        scene.AdvanceAnimations(.27);
        ElementFrame closing = Frame();
        DrawRect retracting = Popup(closing);
        Assert.True(retracting.Height < resting.Height);
        Assert.True(retracting.Width <= resting.Width);
        Assert.DoesNotContain(closing.Elements, element => element.Options.Interaction?.Action == "pick-source-file");
        scene.AdvanceAnimations(.38);
        Frame();
        scene.Activate("load-source");
        scene.AdvanceAnimations(.47);
        ElementFrame reopening = Frame();
        DrawRect budding = Popup(reopening);
        Assert.True(budding.Height < resting.Height);
        Assert.Equal(anchor.Bounds.Width, budding.Width);
        Assert.True(budding.Y < resting.Y);
        Assert.DoesNotContain(reopening.Elements, element => element.Options.Interaction?.Action == "pick-source-file");
    }

    [Fact]
    public void DropdownCapturesButtonWidthPerOpeningAndRetainsItUntilClosed()
    {
        using var scene = new VisualiserScene(textMeasurer: new Measuring());
        using var adapter = new ClayLayoutAdapter(new Measuring());

        ElementFrame Frame(float width)
        {
            ElementFrame arranged = adapter.Arrange(scene.Describe(false), 1120, 720);
            ArrangedElement anchor = arranged.Elements.Single(element => element.Id == "workspace-button");
            return scene.PresentFrame(ElementPresentation.MapSubtreeToBounds(arranged, anchor.Path,
                anchor.Bounds with { Width = width }));
        }

        float PopupWidth(ElementFrame frame) => Assert.Single(frame.Commands.OfType<RoundedBorderCommand>(),
            command => command.Radius == 8).Bounds.Width;

        Frame(250);
        scene.Activate("load-source");
        scene.AdvanceAnimations(.18);
        Assert.Equal(250, PopupWidth(Frame(250)));
        Assert.Equal(250, PopupWidth(Frame(320)));
        scene.Activate("cancel-overlay");
        scene.AdvanceAnimations(.36);
        Frame(320);
        scene.Activate("load-source");
        scene.AdvanceAnimations(.54);
        Assert.Equal(320, PopupWidth(Frame(320)));
    }

    private sealed class Measuring : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 8, 24);

        public TextSize Measure(string text, TextStyle style, TextShape shape) =>
            new(MathF.Min(text.Length * 8, shape.MaxWidth), 24);
    }
}