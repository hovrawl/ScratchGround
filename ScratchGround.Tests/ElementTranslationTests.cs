using ScratchGround;

namespace ScratchGround.Tests;

public class ElementTranslationTests
{
    private const uint Dpi = 96;

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly ClayLayoutAdapter adapter = new(new Measuring());

        public ElementFrame Resting { get; }
        public string AddPath { get; }
        public string ResetPath { get; }
        public ButtonModel AddButton { get; } = new();
        public ButtonModel ResetButton { get; } = new();
        public LayoutPointerState Pointer { get; }

        public Fixture()
        {
            Resting = adapter.Arrange(LayoutExperiment.BuildDescription(), 1000, 420);
            AddPath = Target(Resting, "add").Path;
            ResetPath = Target(Resting, "reset").Path;
            Pointer = new LayoutPointerState(new Dictionary<string, ButtonModel>(StringComparer.Ordinal)
            {
                [AddPath] = AddButton,
                [ResetPath] = ResetButton
            });
        }

        public ElementFrame Present(float offsetY) => offsetY == 0
            ? Resting
            : ElementPresentation.TranslateSubtree(Resting, AddPath, 0, offsetY);

        public void Dispose() => adapter.Dispose();
    }

    [Fact]
    public void RetargetStartsAtCurrentValueAndCompletesAtExactEndpoint()
    {
        var translation = new ElementTranslation();

        translation.Retarget(48, 0);

        Assert.Equal(0, translation.Value);
        Assert.True(translation.IsRunning);
        Assert.True(translation.Advance(0));
        Assert.True(translation.Advance(ElementTranslation.DurationSeconds / 2));
        Assert.Equal(42, translation.Value);
        Assert.False(translation.Advance(ElementTranslation.DurationSeconds));
        Assert.Equal(48, translation.Value);
        Assert.False(translation.IsRunning);
    }

    [Fact]
    public void DelayedAndRepeatedSamplesDoNotAccumulateDrift()
    {
        var translation = new ElementTranslation();
        translation.Retarget(48, 2);

        Assert.True(translation.Advance(2.2));
        float firstSample = translation.Value;
        Assert.True(translation.Advance(2.2));
        Assert.Equal(firstSample, translation.Value);
        Assert.False(translation.Advance(2.8));
        Assert.Equal(48, translation.Value);
        Assert.False(translation.Advance(10));
        Assert.Equal(48, translation.Value);
    }

    [Fact]
    public void ReversingRetargetDoesNotJumpAndSettlesAtTheNewEndpoint()
    {
        var translation = new ElementTranslation();
        translation.Retarget(48, 0);
        translation.Advance(.15);
        Assert.Equal(42, translation.Value);

        translation.Retarget(0, .15);

        Assert.Equal(42, translation.Value);
        Assert.True(translation.IsRunning);
        Assert.True(translation.Advance(.15));
        Assert.Equal(42, translation.Value);
        Assert.True(translation.Advance(.30));
        Assert.Equal(5.25f, translation.Value);
        Assert.False(translation.Advance(.45));
        Assert.Equal(0, translation.Value);
    }

    [Fact]
    public void SameEndpointDoesNotRestartAndSnapIsImmediateAndIdempotent()
    {
        var translation = new ElementTranslation();
        Assert.False(translation.Snap(0));
        translation.Retarget(48, 0);
        translation.Advance(.1);
        float beforeRetarget = translation.Value;

        translation.Retarget(48, .2);

        Assert.True(translation.IsRunning);
        Assert.True(translation.Advance(.2));
        Assert.True(translation.Value > beforeRetarget);
        Assert.True(translation.Snap(12));
        Assert.Equal(12, translation.Value);
        Assert.Equal(12, translation.Target);
        Assert.False(translation.IsRunning);
        Assert.False(translation.Snap(12));
    }

    [Fact]
    public void NonfiniteValuesAndInvalidElapsedTimesAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ElementTranslation(float.NaN));
        var translation = new ElementTranslation();
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Retarget(float.PositiveInfinity, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Retarget(48, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Retarget(48, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Retarget(48, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Advance(double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => translation.Snap(float.NegativeInfinity));
    }

    [Fact]
    public void PresentedFramesMoveHitTestingWithoutChangingRestingGeometry()
    {
        using var fixture = new Fixture();
        var translation = new ElementTranslation();
        ArrangedElement restingAdd = Target(fixture.Resting, "add");
        (int oldX, int oldY) = Center(restingAdd);
        translation.Retarget(48, 0);
        translation.Advance(.15);
        ElementFrame moving = fixture.Present(translation.Value);
        ArrangedElement movingAdd = Target(moving, "add");
        (int movingX, int movingY) = Center(movingAdd);

        Assert.Equal(restingAdd.Bounds, Target(fixture.Resting, "add").Bounds);
        Assert.Equal(fixture.AddPath, moving.HitTestPixels(movingX, movingY, Dpi)?.Path);
        Assert.Null(moving.HitTestPixels(oldX, oldY, Dpi));
    }

    [Fact]
    public void StationaryPointerHoverFollowsTheMovingAddBounds()
    {
        using var fixture = new Fixture();
        var translation = new ElementTranslation();
        (int x, int centerY) = Center(Target(fixture.Resting, "add"));
        int stationaryY = centerY + 48;

        fixture.Pointer.PointerMoved(fixture.Resting, x, stationaryY, Dpi);
        Assert.Equal(ButtonVisual.Normal, fixture.AddButton.Visual);
        translation.Retarget(48, 0);
        translation.Advance(ElementTranslation.DurationSeconds);
        ElementFrame moved = fixture.Present(translation.Value);
        fixture.Pointer.PointerMoved(moved, x, stationaryY, Dpi);

        Assert.Equal(ButtonVisual.Hover, fixture.AddButton.Visual);
        Assert.Equal(ButtonVisual.Normal, fixture.ResetButton.Visual);
    }

    [Fact]
    public void PressDuringMotionKeepsStableOwnerAcrossFramesAndActivatesThatPath()
    {
        using var fixture = new Fixture();
        var translation = new ElementTranslation();
        translation.Retarget(48, 0);
        translation.Advance(.05);
        ElementFrame first = fixture.Present(translation.Value);
        (int firstX, int firstY) = Center(Target(first, "add"));

        Assert.True(fixture.Pointer.ButtonDown(first, firstX, firstY, Dpi).CaptureWanted);
        translation.Advance(.2);
        ElementFrame second = fixture.Present(translation.Value);
        (int secondX, int secondY) = Center(Target(second, "add"));
        fixture.Pointer.PointerMoved(second, secondX, secondY, Dpi);
        translation.Advance(.35);
        ElementFrame finished = fixture.Present(translation.Value);
        (int finalX, int finalY) = Center(Target(finished, "add"));

        LayoutPointerResult released = fixture.Pointer.ButtonUp(finished, finalX, finalY, Dpi);

        Assert.Equal(fixture.AddPath, released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void MovingAddReleaseOverResetDoesNotTransferCapture()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(Target(fixture.Resting, "add"));
        (int resetX, int resetY) = Center(Target(fixture.Resting, "reset"));
        Assert.True(fixture.Pointer.ButtonDown(fixture.Resting, addX, addY, Dpi).CaptureWanted);
        var translation = new ElementTranslation();
        translation.Retarget(48, 0);
        translation.Advance(ElementTranslation.DurationSeconds);
        ElementFrame moved = fixture.Present(translation.Value);

        LayoutPointerResult released = fixture.Pointer.ButtonUp(moved, resetX, resetY, Dpi);

        Assert.Null(released.ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
        Assert.False(fixture.ResetButton.IsPressed);
    }

    [Fact]
    public void PresentationSnapCanCancelAnUnfinishedPress()
    {
        using var fixture = new Fixture();
        (int addX, int addY) = Center(Target(fixture.Resting, "add"));
        Assert.True(fixture.Pointer.ButtonDown(fixture.Resting, addX, addY, Dpi).CaptureWanted);
        var translation = new ElementTranslation();
        translation.Retarget(48, 0);
        translation.Advance(.1);
        translation.Snap(translation.Target);
        fixture.Pointer.Reset();
        ElementFrame snapped = fixture.Present(translation.Value);

        Assert.Null(fixture.Pointer.ButtonUp(snapped, addX, addY, Dpi).ActivatedPath);
        Assert.False(fixture.AddButton.IsPressed);
    }

    private static ArrangedElement Target(ElementFrame frame, string id) =>
        Assert.Single(frame.Elements, element => element.Id == id && element.Options.Interaction is not null);

    private static (int X, int Y) Center(ArrangedElement element) =>
        ((int)(element.Bounds.X + element.Bounds.Width / 2), (int)(element.Bounds.Y + element.Bounds.Height / 2));
}
