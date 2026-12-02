using ScratchGround;

namespace ScratchGround.Tests;

public class LayoutPointerStateTests
{
    private const uint Dpi = 96;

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
        public string AddPath { get; }
        public string ResetPath { get; }
        public LayoutPointerState Pointer { get; }

        public Fixture()
        {
            Frame = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
            AddPath = Target(Frame, "add").Path;
            ResetPath = Target(Frame, "reset").Path;
            Pointer = new LayoutPointerState(new Dictionary<string, ButtonModel>(StringComparer.Ordinal)
            {
                [AddPath] = AddButton,
                [ResetPath] = ResetButton
            });
        }

        public ElementFrame Rebuild() => adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);

        public void Dispose() => adapter.Dispose();
    }

    [Fact]
    public void HoverAndPressedStateBelongToTheirOwnButtons()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        fixture.Pointer.PointerMoved(fixture.Frame, addX, addY, Dpi);
        Assert.Equal(ButtonVisual.Hover, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Normal, fixture.ResetButton.Visual);

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);
        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);
        Assert.True(fixture.AddButton.IsPressed);
        Assert.Equal(ButtonVisual.Normal, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Hover, fixture.ResetButton.Visual);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void PressingAddAndReleasingOverResetDoesNotActivateReset()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);
        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);
        Assert.Equal(ButtonVisual.Hover, fixture.ResetButton.Visual);

        LayoutPointerResult released = fixture.Pointer.ButtonUp(fixture.Frame, resetX, resetY, Dpi);

        Assert.Null(released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
        Assert.Equal(ButtonVisual.Normal, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Hover, fixture.ResetButton.Visual);
    }

    [Fact]
    public void PressingResetAndReleasingOverAddDoesNotActivateAdd()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, resetX, resetY, Dpi).CaptureWanted);
        fixture.Pointer.PointerMoved(fixture.Frame, addX, addY, Dpi);
        Assert.Equal(ButtonVisual.Hover, fixture.AddButton.Visual);

        LayoutPointerResult released = fixture.Pointer.ButtonUp(fixture.Frame, addX, addY, Dpi);

        Assert.Null(released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
        Assert.Equal(ButtonVisual.Hover, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Normal, fixture.ResetButton.Visual);
    }

    [Fact]
    public void PressingAddDraggingAwayAndBackActivatesAddAcrossRebuiltFrames()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");
        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);

        fixture.Pointer.PointerMoved(fixture.Frame, resetX, resetY, Dpi);
        ElementFrame rebuilt = fixture.Rebuild();
        Assert.Equal(fixture.AddPath, Target(rebuilt, "add").Path);
        Assert.Equal(fixture.ResetPath, Target(rebuilt, "reset").Path);
        (int rebuiltAddX, int rebuiltAddY) = Center(rebuilt, "add");
        fixture.Pointer.PointerMoved(rebuilt, resetX, resetY, Dpi);

        LayoutPointerResult released = fixture.Pointer.ButtonUp(rebuilt, rebuiltAddX, rebuiltAddY, Dpi);

        Assert.Equal(fixture.AddPath, released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void ResetActivatesItsOwnStablePath()
    {
        using var fixture = new Fixture();
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, resetX, resetY, Dpi).CaptureWanted);
        LayoutPointerResult released = fixture.Pointer.ButtonUp(fixture.Frame, resetX, resetY, Dpi);

        Assert.Equal(fixture.ResetPath, released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void BackgroundAndDuplicateDownCannotAcquireOrTransferCapture()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        Assert.False(fixture.Pointer.ButtonDown(fixture.Frame, 24, 100, Dpi).CaptureWanted);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);
        Assert.Equal(default, fixture.Pointer.ButtonDown(fixture.Frame, resetX, resetY, Dpi));
        LayoutPointerResult released = fixture.Pointer.ButtonUp(fixture.Frame, resetX, resetY, Dpi);

        Assert.Null(released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void CaptureLossAndRelayoutResetCancelUnfinishedPresses()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(fixture.Frame, "add");
        (int resetX, int resetY) = Center(fixture.Frame, "reset");

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, addX, addY, Dpi).CaptureWanted);
        Assert.Null(fixture.Pointer.CaptureLost().ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.Null(fixture.Pointer.ButtonUp(fixture.Frame, addX, addY, Dpi).ActivatedPath);

        Assert.True(fixture.Pointer.ButtonDown(fixture.Frame, resetX, resetY, Dpi).CaptureWanted);
        Assert.False(fixture.Pointer.Reset().CaptureWanted);
        Assert.False(fixture.ResetButton.IsPressed);
        Assert.Null(fixture.Pointer.ButtonUp(fixture.Frame, resetX, resetY, Dpi).ActivatedPath);
        Assert.Equal(ButtonVisual.Normal, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Hover, fixture.ResetButton.Visual);
    }

    private static ArrangedElement Target(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id && element.Options.Interaction is not null);

    private static (int X, int Y) Center(ElementFrame frame, string id)
    {
        DrawRect bounds = Target(frame, id).Bounds;
        return ((int)(bounds.X + bounds.Width / 2), (int)(bounds.Y + bounds.Height / 2));
    }
}
