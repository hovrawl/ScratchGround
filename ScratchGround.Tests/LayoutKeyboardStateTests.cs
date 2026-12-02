using ScratchGround;

namespace ScratchGround.Tests;

public class LayoutKeyboardStateTests
{
    private const uint Dpi = 96;
    private const string AddPath = "/n5:panel/n6:header/n3:add";
    private const string ResetPath = "/n5:panel/n6:header/n5:reset";

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ClayLayoutAdapter adapter = new(new Measuring());

        public ElementFrame Frame { get; } = null!;
        public ButtonModel AddButton { get; } = new();
        public ButtonModel ResetButton { get; } = new();
        public LayoutKeyboardState Keyboard { get; }
        public LayoutPointerState Pointer { get; }

        public Fixture()
        {
            Frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
            string addPath = Target(Frame, "add").Path;
            string resetPath = Target(Frame, "reset").Path;
            var buttons = new Dictionary<string, ButtonModel>
            {
                [addPath] = AddButton,
                [resetPath] = ResetButton
            };
            Keyboard = new LayoutKeyboardState([addPath, resetPath], buttons);
            Pointer = new LayoutPointerState(buttons);
        }

        public LayoutKeyboardResult DispatchKeyDown(LayoutKey key, bool isRepeat = false,
            bool shift = false, bool control = false, bool alt = false)
        {
            Pointer.CaptureLost();
            return Keyboard.KeyDown(key, isRepeat, shift, control, alt);
        }

        public ElementFrame ArrangeCurrentVisuals() => adapter.Arrange(
            LayoutExperiment.BuildDescription(
                buttonVisual: Keyboard.VisualFor(AddPath),
                resetButtonVisual: Keyboard.VisualFor(ResetPath)), 1000, 420);

        public ElementFrame ArrangeNormal() => adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);

        public void Dispose() => adapter.Dispose();
    }

    [Fact]
    public void TabStartsAtAddAndCyclesForwardWhileShiftTabStartsAtResetAndCyclesBackward()
    {
        using var fixture = new Fixture();

        Assert.Equal(AddPath, fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false).Handled
            ? fixture.Keyboard.FocusedPath
            : null);
        Assert.True(fixture.Keyboard.ShowsFocusIndicator);
        Assert.Equal(ResetPath, fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false).Handled
            ? fixture.Keyboard.FocusedPath
            : null);
        Assert.Equal(AddPath, fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false).Handled
            ? fixture.Keyboard.FocusedPath
            : null);

        fixture.Keyboard.ClearFocus();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);

        Assert.Equal(ResetPath, fixture.Keyboard.FocusedPath);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.Equal(AddPath, fixture.Keyboard.FocusedPath);
    }

    [Fact]
    public void TabAutoRepeatDoesNotMoveFocusAgain()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);

        LayoutKeyboardResult repeat = fixture.Keyboard.KeyDown(LayoutKey.Tab, true, false, false, false);

        Assert.True(repeat.Handled);
        Assert.False(repeat.Changed);
        Assert.Equal(AddPath, fixture.Keyboard.FocusedPath);
    }

    [Fact]
    public void TabTreatsTilesAsOneStopAfterAddRemoveAndReset()
    {
        const string add = "add";
        const string remove = "remove";
        const string reset = "reset";
        var buttons = new Dictionary<string, ButtonModel>
        {
            [add] = new(),
            [remove] = new(),
            [reset] = new()
        };
        var keyboard = new LayoutKeyboardState([add, remove, reset], buttons);
        keyboard.SetTileGroupAvailable(true);

        keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.Equal(add, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.Equal(remove, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.Equal(reset, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.True(keyboard.TileGroupFocused);
        Assert.Null(keyboard.FocusedPath);

        keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.Equal(reset, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.Equal(remove, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.Equal(add, keyboard.FocusedPath);
        keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.True(keyboard.TileGroupFocused);
    }

    [Theory]
    [InlineData("add", 1)]
    [InlineData("remove", 2)]
    [InlineData("reset", 3)]
    public void DockCanTransferFocusToTheTileGroupFromEachButton(string path, int tabPresses)
    {
        var buttons = new Dictionary<string, ButtonModel>
        {
            ["add"] = new(),
            ["remove"] = new(),
            ["reset"] = new()
        };
        var keyboard = new LayoutKeyboardState(["add", "remove", "reset"], buttons);
        keyboard.SetTileGroupAvailable(true);
        for (int i = 0; i < tabPresses; i++)
        {
            keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        }

        Assert.Equal(path, keyboard.FocusedPath);
        Assert.True(keyboard.FocusTileGroup());

        Assert.True(keyboard.TileGroupFocused);
        Assert.Null(keyboard.FocusedPath);
        Assert.False(keyboard.ShowsFocusIndicator);
    }

    [Fact]
    public void DockCanTransferFocusWithoutAButtonTargetButNotWhenTheGroupIsEmpty()
    {
        var buttons = new Dictionary<string, ButtonModel>
        {
            ["add"] = new(),
            ["reset"] = new()
        };
        var keyboard = new LayoutKeyboardState(["add", "reset"], buttons);

        Assert.False(keyboard.FocusTileGroup());
        keyboard.SetTileGroupAvailable(true);

        Assert.True(keyboard.FocusTileGroup());
        Assert.True(keyboard.TileGroupFocused);
        Assert.False(keyboard.FocusTileGroup());
    }

    [Theory]
    [InlineData(false, "add")]
    [InlineData(true, "reset")]
    public void TabLeavesTheGroupInEitherDirectionAfterDockArrowEntry(bool shift, string path)
    {
        var buttons = new Dictionary<string, ButtonModel>
        {
            ["add"] = new(),
            ["remove"] = new(),
            ["reset"] = new()
        };
        var keyboard = new LayoutKeyboardState(["add", "remove", "reset"], buttons);
        keyboard.SetTileGroupAvailable(true);
        keyboard.FocusTileGroup();

        LayoutKeyboardResult result = keyboard.KeyDown(LayoutKey.Tab, false, shift, false, false);

        Assert.True(result.Handled);
        Assert.True(result.Changed);
        Assert.False(keyboard.TileGroupFocused);
        Assert.Equal(path, keyboard.FocusedPath);
    }

    [Fact]
    public void DockArrowEntryCancelsButtonSpaceAndMakesItsStaleReleaseHarmless()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.SetTileGroupAvailable(true);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);

        Assert.True(fixture.Keyboard.FocusTileGroup());

        Assert.True(fixture.Keyboard.TileGroupFocused);
        Assert.Null(fixture.Keyboard.FocusedPath);
        Assert.False(fixture.Keyboard.ShowsFocusIndicator);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void RemovingTileGroupWhileFocusedClearsItsFocusAndRestoresButtonTraversal()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.SetTileGroupAvailable(true);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.True(fixture.Keyboard.TileGroupFocused);

        fixture.Keyboard.SetTileGroupAvailable(false);
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);

        Assert.False(fixture.Keyboard.TileGroupFocused);
        Assert.Equal(AddPath, fixture.Keyboard.FocusedPath);
        Assert.True(fixture.Keyboard.ShowsFocusIndicator);
    }

    [Fact]
    public void SpaceAndEnterDoNothingUntilATargetHasFocus()
    {
        using var fixture = new Fixture();

        LayoutKeyboardResult space = fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);
        LayoutKeyboardResult enter = fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, false, false);

        Assert.Null(space.ActivatedPath);
        Assert.Null(enter.ActivatedPath);
        Assert.Null(fixture.Keyboard.FocusedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void SpaceActivatesOnlyOnMatchingReleaseAndIgnoresAutoRepeat()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);

        LayoutKeyboardResult down = fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);
        Assert.True(down.Changed);
        Assert.Equal(AddPath, fixture.Keyboard.PressedPath);
        Assert.True(fixture.AddButton.IsPressed);

        LayoutKeyboardResult repeat = fixture.Keyboard.KeyDown(LayoutKey.Space, true, false, false, false);
        Assert.True(repeat.Handled);
        Assert.False(repeat.Changed);
        Assert.True(fixture.AddButton.IsPressed);

        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Enter).ActivatedPath);
        LayoutKeyboardResult up = fixture.Keyboard.KeyUp(LayoutKey.Space);

        Assert.Equal(AddPath, up.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void SpacePressSurvivesItsKeyRepeatAndActivatesOnlyOnce()
    {
        using var fixture = new Fixture();
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);

        LayoutKeyboardResult repeat = fixture.DispatchKeyDown(LayoutKey.Space, isRepeat: true);

        Assert.True(fixture.AddButton.IsPressed);
        Assert.Null(repeat.ActivatedPath);
        Assert.Equal(AddPath, fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Theory]
    [InlineData(LayoutKey.Enter)]
    [InlineData(LayoutKey.Tab)]
    public void RepeatedEnterOrTabDoesNotCancelHeldSpace(LayoutKey repeatedKey)
    {
        using var fixture = new Fixture();
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);

        LayoutKeyboardResult repeat = fixture.DispatchKeyDown(repeatedKey, isRepeat: true);

        Assert.True(fixture.AddButton.IsPressed);
        Assert.Null(repeat.ActivatedPath);
        Assert.Equal(AddPath, fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void PointerOwnedPressIsCancelledBeforeKeyboardSpaceActivation()
    {
        using var fixture = new Fixture();
        ArrangedElement add = Target(fixture.Frame, "add");
        int x = (int)(add.Bounds.X + add.Bounds.Width / 2);
        int y = (int)(add.Bounds.Y + add.Bounds.Height / 2);
        fixture.Keyboard.SelectFromPointer(AddPath);
        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, x, y, Dpi).CaptureWanted);

        fixture.DispatchKeyDown(LayoutKey.Space);
        LayoutPointerResult pointerUp = fixture.Pointer.ButtonUp(fixture.Frame, x, y, Dpi);

        Assert.Null(pointerUp.ActivatedPath);
        Assert.True(fixture.AddButton.IsPressed);
        Assert.Equal(AddPath, fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
    }

    [Fact]
    public void HeldSpaceVisualSurvivesPointerHoverAndReturnsToActualHoverAfterRelease()
    {
        using var fixture = new Fixture();
        ArrangedElement reset = Target(fixture.Frame, "reset");
        int resetX = (int)(reset.Bounds.X + reset.Bounds.Width / 2);
        int resetY = (int)(reset.Bounds.Y + reset.Bounds.Height / 2);
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);

        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);

        Assert.Equal(ButtonVisual.Pressed, fixture.Keyboard.VisualFor(AddPath));
        Assert.Equal(ButtonVisual.Hover, fixture.Keyboard.VisualFor(ResetPath));

        fixture.Pointer.PointerLeft();

        Assert.Equal(ButtonVisual.Pressed, fixture.Keyboard.VisualFor(AddPath));
        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(ResetPath));

        LayoutKeyboardResult release = fixture.Keyboard.KeyUp(LayoutKey.Space);
        fixture.Pointer.PointerMoved(fixture.Frame, 0, 0, Dpi);

        Assert.Equal(AddPath, release.ActivatedPath);
        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(AddPath));
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void CancellingKeyboardPressRestoresRealPointerHover()
    {
        using var fixture = new Fixture();
        ArrangedElement reset = Target(fixture.Frame, "reset");
        int resetX = (int)(reset.Bounds.X + reset.Bounds.Width / 2);
        int resetY = (int)(reset.Bounds.Y + reset.Bounds.Height / 2);
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);
        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);

        Assert.Equal(ButtonVisual.Pressed, fixture.Keyboard.VisualFor(AddPath));
        Assert.True(fixture.Keyboard.CancelPress());
        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);

        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(AddPath));
        Assert.Equal(ButtonVisual.Hover, fixture.Keyboard.VisualFor(ResetPath));
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void BackgroundPointerDownCancelsHeldSpaceEvenWhenPointerVisualsDoNotChange()
    {
        using var fixture = new Fixture();
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);
        ElementFrame heldFrame = fixture.ArrangeCurrentVisuals();

        bool keyboardChanged = fixture.Keyboard.SelectFromPointer(null);
        LayoutPointerResult pointer = fixture.Pointer.ButtonDown(fixture.Frame, 0, 0, Dpi);
        ElementFrame cancelledFrame = fixture.ArrangeCurrentVisuals();

        Assert.True(keyboardChanged);
        Assert.False(pointer.Changed);
        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(AddPath));
        Assert.False(heldFrame.Commands.SequenceEqual(cancelledFrame.Commands));
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Theory]
    [InlineData("add", AddPath)]
    [InlineData("reset", ResetPath)]
    public void PointerDownTakesOwnershipFromHeldSpace(string targetId, string targetPath)
    {
        using var fixture = new Fixture();
        fixture.DispatchKeyDown(LayoutKey.Tab);
        fixture.DispatchKeyDown(LayoutKey.Space);
        ArrangedElement target = Target(fixture.Frame, targetId);
        int x = (int)(target.Bounds.X + target.Bounds.Width / 2);
        int y = (int)(target.Bounds.Y + target.Bounds.Height / 2);

        bool keyboardChanged = fixture.Keyboard.SelectFromPointer(targetPath);
        LayoutPointerResult down = fixture.Pointer.ButtonDown(fixture.Frame, x, y, Dpi);
        ElementFrame transferredFrame = fixture.ArrangeCurrentVisuals();

        Assert.True(keyboardChanged);
        Assert.True(down.Changed);
        Assert.True(down.CaptureWanted);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(AddPath == targetPath ? ResetPath : AddPath));
        Assert.Equal(ButtonVisual.Pressed, fixture.Keyboard.VisualFor(targetPath));
        Assert.False(fixture.ArrangeNormal().Commands.SequenceEqual(transferredFrame.Commands));
        Assert.Equal(targetPath, fixture.Pointer.ButtonUp(fixture.Frame, x, y, Dpi).ActivatedPath);
    }

    [Fact]
    public void EffectiveKeyboardVisualDoesNotOverridePointerOwnedDragAway()
    {
        using var fixture = new Fixture();
        ArrangedElement add = Target(fixture.Frame, "add");
        int addX = (int)(add.Bounds.X + add.Bounds.Width / 2);
        int addY = (int)(add.Bounds.Y + add.Bounds.Height / 2);

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);
        fixture.Pointer.PointerMoved(fixture.Frame, 0, 0, Dpi);

        Assert.Equal(ButtonVisual.Normal, fixture.Keyboard.VisualFor(AddPath));
        Assert.True(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Pointer.ButtonUp(fixture.Frame, 0, 0, Dpi).ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
    }

    [Fact]
    public void EnterActivatesOnFirstDownAndItsAutoRepeatDoesNotActivateAgain()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);

        LayoutKeyboardResult down = fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, false, false);
        LayoutKeyboardResult repeat = fixture.Keyboard.KeyDown(LayoutKey.Enter, true, false, false, false);

        Assert.Equal(AddPath, down.ActivatedPath);
        Assert.True(down.Changed);
        Assert.Null(repeat.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void ModifiedActivationChordsAreIgnored(bool shift, bool control, bool alt)
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);

        LayoutKeyboardResult space = fixture.Keyboard.KeyDown(LayoutKey.Space, false, shift, control, alt);
        LayoutKeyboardResult enter = fixture.Keyboard.KeyDown(LayoutKey.Enter, false, shift, control, alt);

        Assert.False(space.Handled);
        Assert.False(enter.Handled);
        Assert.Null(space.ActivatedPath);
        Assert.Null(enter.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
    }

    [Fact]
    public void ControlAndAltTabAreIgnoredButShiftTabRemainsNavigation()
    {
        using var fixture = new Fixture();

        Assert.False(fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, true, false).Handled);
        Assert.False(fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, true).Handled);
        Assert.Null(fixture.Keyboard.FocusedPath);

        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, true, false, false);
        Assert.Equal(ResetPath, fixture.Keyboard.FocusedPath);
    }

    [Fact]
    public void MixedKeysAndCancellationCannotLeaveAStuckOrMisownedPress()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);

        LayoutKeyboardResult enterWhileSpaceHeld =
            fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, false, false);
        Assert.Null(enterWhileSpaceHeld.ActivatedPath);
        Assert.True(fixture.AddButton.IsPressed);

        Assert.True(fixture.Keyboard.CancelPress());
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Equal(AddPath, fixture.Keyboard.FocusedPath);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);

        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);
        Assert.True(fixture.Keyboard.ClearFocus());
        Assert.Null(fixture.Keyboard.FocusedPath);
        Assert.False(fixture.Keyboard.ShowsFocusIndicator);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void PointerSelectionHidesKeyboardCueCancelsPressAndCanSelectReset()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false);

        Assert.True(fixture.Keyboard.SelectFromPointer(ResetPath));

        Assert.Equal(ResetPath, fixture.Keyboard.FocusedPath);
        Assert.False(fixture.Keyboard.ShowsFocusIndicator);
        Assert.Null(fixture.Keyboard.PressedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedPath);
    }

    [Fact]
    public void KeyboardNavigationCancelsPointerCaptureAfterPointerSelection()
    {
        using var fixture = new Fixture();
        ArrangedElement add = Target(fixture.Frame, "add");
        int x = (int)(add.Bounds.X + add.Bounds.Width / 2);
        int y = (int)(add.Bounds.Y + add.Bounds.Height / 2);
        fixture.Keyboard.SelectFromPointer(AddPath);
        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, x, y, Dpi).CaptureWanted);

        fixture.DispatchKeyDown(LayoutKey.Tab);
        LayoutPointerResult release = fixture.Pointer.ButtonUp(fixture.Frame, x, y, Dpi);

        Assert.Null(release.ActivatedPath);
        Assert.Equal(ResetPath, fixture.Keyboard.FocusedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void FocusIndicatorTracksPresentedBoundsWithoutChangingLayoutOrHitGeometry()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        DrawRect restingBounds = Target(fixture.Frame, "add").Bounds;
        DrawCommand[] restingCommands = fixture.Frame.Commands.ToArray();
        ElementFrame presented = ElementPresentation.TranslateSubtree(fixture.Frame, AddPath, 0, 17);

        RoundedBorderCommand indicator =
            Assert.IsType<RoundedBorderCommand>(fixture.Keyboard.FocusIndicator(presented));

        Assert.Equal(new DrawRect(restingBounds.X + 3, restingBounds.Y + 20,
            restingBounds.Width - 6, restingBounds.Height - 6), indicator.Bounds);
        Assert.Equal(restingBounds, Target(fixture.Frame, "add").Bounds);
        Assert.Equal(restingCommands, fixture.Frame.Commands);
        Assert.Equal(restingBounds.Y + 17, Target(presented, "add").Bounds.Y);
        Assert.Equal(Target(presented, "add").Path, presented.HitTest(
            (int)(restingBounds.X + restingBounds.Width / 2),
            (int)(restingBounds.Y + 17 + restingBounds.Height / 2))?.Path);

        fixture.Keyboard.SelectFromPointer(AddPath);
        Assert.Null(fixture.Keyboard.FocusIndicator(presented));
    }

    private static ArrangedElement Target(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id && element.Options.Interaction is not null);
}