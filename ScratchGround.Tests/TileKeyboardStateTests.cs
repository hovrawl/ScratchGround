using ScratchGround;

namespace ScratchGround.Tests;

public class TileKeyboardStateTests
{
    private static readonly string[] TileIds = ["inbox", "japanese", "arabic", "greek", "cyrillic", "emoji"];

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ClayLayoutAdapter adapter = new(new Measuring());

        public ElementFrame Frame { get; }
        public TileKeyboardState Keyboard { get; } = new();
        public TileSelection Selection { get; } = new();

        public Fixture(int itemCount = 3)
        {
            Frame = adapter.Arrange(LayoutExperiment.BuildDescription(itemCount: itemCount, showRemoveButton: true),
                1000, 420);
            Keyboard.SetItems(TileIds.Take(itemCount).ToArray());
        }

        public ElementFrame Arrange(bool reverse = false, bool spacious = true, int itemCount = 3) => adapter.Arrange(
            LayoutExperiment.BuildDescription(reverseOrder: reverse, spacious: spacious, itemCount: itemCount,
                showRemoveButton: true), 1000, 420);

        public void Dispose() => adapter.Dispose();
    }

    [Fact]
    public void EmptyGroupHasNoTabEntryOrActivationTarget()
    {
        using var fixture = new Fixture(0);

        Assert.False(fixture.Keyboard.HasItems);
        Assert.False(fixture.Keyboard.EnterGroup());
        Assert.False(fixture.Keyboard.ShowsFocusIndicator);
        Assert.Null(fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, false, false, fixture.Frame).ActivatedId);
    }

    [Fact]
    public void ArrowNavigationUsesArrangedPositionsAndStopsAtEdges()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();
        string first = fixture.Keyboard.FocusedId!;
        ArrangedElement firstBounds = Tile(fixture.Frame, first);
        Assert.False(fixture.Keyboard.KeyDown(LayoutKey.Left, false, false, false, false, fixture.Frame).Changed);

        TileKeyboardResult moved = fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false,
            fixture.Frame);
        ArrangedElement focused = Tile(fixture.Frame, fixture.Keyboard.FocusedId!);
        while (moved.Changed)
        {
            moved = fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false, fixture.Frame);
            if (moved.Changed)
            {
                focused = Tile(fixture.Frame, fixture.Keyboard.FocusedId!);
            }
        }

        Assert.True(focused.Bounds.X + focused.Bounds.Width / 2 > firstBounds.Bounds.X + firstBounds.Bounds.Width / 2);
        Assert.False(fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false, fixture.Frame).Changed);
    }

    [Fact]
    public void ArrowNavigationChoosesNearestVerticalSlotAndDoesNotWrap()
    {
        using var fixture = new Fixture(6);
        fixture.Keyboard.EnterGroup();

        TileKeyboardResult moved = fixture.Keyboard.KeyDown(LayoutKey.Down, false, false, false, false,
            fixture.Frame);

        Assert.True(moved.Changed);
        Assert.Equal("greek", fixture.Keyboard.FocusedId);
        Assert.True(fixture.Keyboard.KeyDown(LayoutKey.Up, false, false, false, false, fixture.Frame).Changed);
        Assert.Equal("inbox", fixture.Keyboard.FocusedId);
    }

    [Fact]
    public void SpaceSelectsOnMatchingReleaseAndEnterSelectsOnFirstDown()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();

        TileKeyboardResult armed = fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false,
            fixture.Frame);
        Assert.True(armed.Handled);
        Assert.Null(armed.ActivatedId);
        Assert.Equal(LayoutKey.Space, fixture.Keyboard.PressedKey);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Enter).ActivatedId);
        Assert.Equal("inbox", fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId);

        TileKeyboardResult enter = fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, false, false,
            fixture.Frame);
        Assert.Equal("inbox", enter.ActivatedId);
        Assert.Null(fixture.Keyboard.KeyDown(LayoutKey.Enter, true, false, false, false, fixture.Frame).ActivatedId);
    }

    [Fact]
    public void RepeatsModifiersAndUnmatchedReleasesDoNotActivate()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();

        Assert.Null(fixture.Keyboard.KeyDown(LayoutKey.Space, true, false, false, false, fixture.Frame).ActivatedId);
        Assert.Null(fixture.Keyboard.KeyDown(LayoutKey.Space, false, true, false, false, fixture.Frame).ActivatedId);
        Assert.Null(fixture.Keyboard.KeyDown(LayoutKey.Enter, false, false, true, false, fixture.Frame).ActivatedId);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId);
    }

    [Fact]
    public void NavigationAndLifecycleCancelHeldSpaceAndStaleRelease()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false, fixture.Frame);

        Assert.True(fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false, fixture.Frame).Changed);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId);
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false, fixture.Frame);
        fixture.Keyboard.LeaveGroup();

        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId);
        Assert.False(fixture.Keyboard.ShowsFocusIndicator);
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);
        Assert.True(fixture.Keyboard.EnterGroup());
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);

        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false, fixture.Frame);
        fixture.Keyboard.ClearFocus();
        Assert.Null(fixture.Keyboard.FocusedId);
        Assert.Null(fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId);
    }

    [Fact]
    public void RemovingFocusedTileClearsUnavailableFocusAndPress()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();
        fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false, fixture.Frame);
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false, fixture.Frame);

        Assert.True(fixture.Keyboard.SetItems(["inbox"]));

        Assert.Null(fixture.Keyboard.FocusedId);
        Assert.Null(fixture.Keyboard.PressedKey);
        Assert.Null(fixture.Keyboard.FocusIndicator(fixture.Frame));
    }

    [Fact]
    public void StableFocusSurvivesReorderAndCueTracksPresentedBoundsOnly()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();
        fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false, fixture.Frame);
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);

        ElementFrame reordered = fixture.Arrange(reverse: true);
        Assert.False(fixture.Keyboard.SetItems(TileIds.Take(3).ToArray()));
        Assert.NotEqual(Tile(fixture.Frame, "japanese").Bounds, Tile(reordered, "japanese").Bounds);
        ElementFrame respaced = fixture.Arrange(reverse: true, spacious: false);
        Assert.NotEqual(Tile(reordered, "japanese").Bounds, Tile(respaced, "japanese").Bounds);
        ElementFrame presented = ElementPresentation.TranslateSubtree(respaced,
            Tile(respaced, "japanese").Path, 13, -7);
        DrawCommand[] before = presented.Commands.ToArray();
        ArrangedElement target = Tile(presented, "japanese");

        RoundedBorderCommand cue = Assert.IsType<RoundedBorderCommand>(fixture.Keyboard.FocusIndicator(presented));

        Assert.Equal(new DrawRect(target.Bounds.X + 3, target.Bounds.Y + 3,
            target.Bounds.Width - 6, target.Bounds.Height - 6), cue.Bounds);
        Assert.Equal(new DrawColor(.35f, .95f, 1), cue.Color);
        Assert.Equal(before, presented.Commands);
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);
        Assert.Equal("inbox", Tile(fixture.Frame, "inbox").Id);
    }

    [Fact]
    public void DockFocusHandoffRestoresRememberedTileWithoutChangingSelection()
    {
        using var fixture = new Fixture();
        ArrangedElement add = Target(fixture.Frame, "add");
        ArrangedElement remove = Target(fixture.Frame, "remove");
        ArrangedElement reset = Target(fixture.Frame, "reset");
        var buttons = new Dictionary<string, ButtonModel>
        {
            [add.Path] = new(),
            [remove.Path] = new(),
            [reset.Path] = new()
        };
        var dockKeyboard = new LayoutKeyboardState([add.Path, remove.Path, reset.Path], buttons);
        dockKeyboard.SetTileGroupAvailable(true);
        var selection = new TileSelection();
        selection.Select("arabic", 0);

        dockKeyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.True(dockKeyboard.FocusTileGroup());
        Assert.True(fixture.Keyboard.EnterGroup());
        Assert.Equal("inbox", fixture.Keyboard.FocusedId);
        TileKeyboardResult move = fixture.Keyboard.KeyDown(LayoutKey.Right, false, false, false, false,
            fixture.Frame);
        Assert.Equal("japanese", fixture.Keyboard.FocusedId);
        Assert.Null(move.ActivatedId);

        fixture.Keyboard.LeaveGroup();
        dockKeyboard.KeyDown(LayoutKey.Tab, false, false, false, false);
        Assert.Equal(add.Path, dockKeyboard.FocusedPath);
        Assert.True(dockKeyboard.FocusTileGroup());
        Assert.True(fixture.Keyboard.EnterGroup());

        Assert.Equal("japanese", fixture.Keyboard.FocusedId);
        Assert.Equal("arabic", selection.SelectedId);
    }

    [Fact]
    public void SpaceAndEnterSelectionUseTheExistingPulseWithoutMovingTheFocusCue()
    {
        using var fixture = new Fixture();
        fixture.Keyboard.EnterGroup();
        fixture.Keyboard.KeyDown(LayoutKey.Space, false, false, false, false, fixture.Frame);
        string? activated = fixture.Keyboard.KeyUp(LayoutKey.Space).ActivatedId;
        Assert.Equal("inbox", activated);
        fixture.Selection.Select(activated!, 0);
        Assert.True(fixture.Selection.Advance(0.12));

        ElementFrame pulsed = fixture.Selection.Present(fixture.Frame, TileIds);
        RoundedBorderCommand cue = Assert.IsType<RoundedBorderCommand>(fixture.Keyboard.FocusIndicator(pulsed));
        ArrangedElement tile = Tile(pulsed, "inbox");
        Assert.NotEqual(Tile(fixture.Frame, "inbox").Bounds, tile.Bounds);
        Assert.Equal(new DrawRect(tile.Bounds.X + 3, tile.Bounds.Y + 3,
            tile.Bounds.Width - 6, tile.Bounds.Height - 6), cue.Bounds);
        Assert.Equal("inbox", fixture.Selection.SelectedId);
    }

    private static ArrangedElement Tile(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id);

    private static ArrangedElement Target(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id && element.Options.Interaction is not null);
}