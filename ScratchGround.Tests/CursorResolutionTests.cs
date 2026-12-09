using ScratchGround;

namespace ScratchGround.Tests;

public sealed class CursorResolutionTests
{
    [Fact]
    public void ResolveCursor_ReturnsDefaultWhenUnsetOrOutsideViewport()
    {
        var frame = new ElementFrame(
            new DrawRect(0, 0, 200, 100),
            Array.Empty<DrawCommand>(),
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 200, 100), new ElementOptions())
            ]);

        Assert.Equal(UiCursor.Default, frame.ResolveCursor(50, 50));
        Assert.Equal(UiCursor.Default, frame.ResolveCursor(-1, 50));
        Assert.Equal(UiCursor.Default, frame.ResolveCursor(200, 50));
        Assert.Equal(UiCursor.Default, frame.ResolveCursor(float.NaN, 50));
    }

    [Fact]
    public void ResolveCursor_UsesTopmostNonNullCursorAndInheritsThroughNull()
    {
        var frame = new ElementFrame(
            new DrawRect(0, 0, 300, 200),
            Array.Empty<DrawCommand>(),
            [
                new ArrangedElement(
                    "root/viewport",
                    "viewport",
                    new DrawRect(0, 0, 300, 200),
                    new ElementOptions { Cursor = UiCursor.Text }),
                new ArrangedElement(
                    "root/overlay-transparent",
                    "overlay-transparent",
                    new DrawRect(0, 0, 150, 200),
                    new ElementOptions { Cursor = null }),
                new ArrangedElement(
                    "root/button",
                    "button",
                    new DrawRect(10, 10, 40, 24),
                    new ElementOptions { Cursor = UiCursor.Pointer }),
                new ArrangedElement(
                    "root/button/label",
                    "button-label",
                    new DrawRect(14, 14, 32, 16),
                    new ElementOptions { Cursor = null })
            ]);

        // Inside button label (null cursor) -> falls through to button's Pointer.
        Assert.Equal(UiCursor.Pointer, frame.ResolveCursor(20, 20));

        // Inside overlay-transparent (null cursor) -> falls through to viewport's Text.
        Assert.Equal(UiCursor.Text, frame.ResolveCursor(100, 100));

        // Outside overlay, inside viewport -> viewport's Text.
        Assert.Equal(UiCursor.Text, frame.ResolveCursor(250, 100));
    }

    [Fact]
    public void ResolveCursor_RespectsRoundedCornersFromInteractionOrBackground()
    {
        var frame = new ElementFrame(
            new DrawRect(0, 0, 200, 200),
            Array.Empty<DrawCommand>(),
            [
                new ArrangedElement(
                    "root/pill",
                    "pill",
                    new DrawRect(0, 0, 100, 100),
                    new ElementOptions
                    {
                        Background = new ElementBackground(new DrawColor(1, 1, 1), Radius: 50),
                        Cursor = UiCursor.Pointer
                    })
            ]);

        // Center of the circle hits Pointer.
        Assert.Equal(UiCursor.Pointer, frame.ResolveCursor(50, 50));

        // Corner (2, 2) is outside the 50px radius circle -> falls back to Default.
        Assert.Equal(UiCursor.Default, frame.ResolveCursor(2, 2));
    }

    [Fact]
    public void ResolveCursorPixels_ScalesByDpiAndRejectsZeroDpi()
    {
        var frame = new ElementFrame(
            new DrawRect(0, 0, 200, 100),
            Array.Empty<DrawCommand>(),
            [
                new ArrangedElement(
                    "root/box",
                    "box",
                    new DrawRect(50, 0, 50, 100),
                    new ElementOptions { Cursor = UiCursor.Move })
            ]);

        // At 192 DPI (2x scale), logical X=50..100 corresponds to pixel X=100..200.
        Assert.Equal(UiCursor.Default, frame.ResolveCursorPixels(99, 50, 192));
        Assert.Equal(UiCursor.Move, frame.ResolveCursorPixels(100, 50, 192));
        Assert.Throws<ArgumentOutOfRangeException>(() => frame.ResolveCursorPixels(10, 10, 0));
    }
}
