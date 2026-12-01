using ScratchGround;

namespace ScratchGround.Tests;

public class ButtonModelTests
{
    [Fact]
    public void StartsNormal()
    {
        Assert.Equal(ButtonVisual.Normal, new ButtonModel().Visual);
    }

    [Fact]
    public void HoveringAndLeavingChangesTheAppearance()
    {
        var button = new ButtonModel();

        ButtonResult enter = button.PointerMoved(true);

        Assert.True(enter.Changed);
        Assert.Equal(ButtonVisual.Hover, button.Visual);

        ButtonResult leave = button.PointerMoved(false);

        Assert.True(leave.Changed);
        Assert.Equal(ButtonVisual.Normal, button.Visual);
    }

    [Fact]
    public void MovingWithinTheSameStateRequestsNoRedraw()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);

        Assert.False(button.PointerMoved(true).Changed);
        Assert.False(new ButtonModel().PointerMoved(false).Changed);
    }

    [Fact]
    public void PointerLeftClearsHover()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);

        Assert.True(button.PointerLeft().Changed);
        Assert.Equal(ButtonVisual.Normal, button.Visual);
    }

    [Fact]
    public void PressingInsideLooksPressedAndWantsCapture()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);

        ButtonResult down = button.ButtonDown(true);

        Assert.True(down.Changed);
        Assert.True(down.CaptureWanted);
        Assert.False(down.Activated);
        Assert.Equal(ButtonVisual.Pressed, button.Visual);
    }

    [Fact]
    public void ReleasingInsideActivatesAndReturnsToHover()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);

        ButtonResult up = button.ButtonUp(true);

        Assert.True(up.Activated);
        Assert.True(up.Changed);
        Assert.Equal(ButtonVisual.Hover, button.Visual);
        Assert.False(button.IsPressed);
    }

    [Fact]
    public void DraggingOutWhilePressedShowsNormalAndDraggingBackShowsPressedAgain()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);

        Assert.True(button.PointerMoved(false).Changed);
        Assert.Equal(ButtonVisual.Normal, button.Visual);
        Assert.True(button.IsPressed); // still armed

        Assert.True(button.PointerMoved(true).Changed);
        Assert.Equal(ButtonVisual.Pressed, button.Visual);
    }

    [Fact]
    public void ReleasingOutsideDoesNotActivate()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);
        button.PointerMoved(false);

        ButtonResult up = button.ButtonUp(false);

        Assert.False(up.Activated);
        Assert.False(up.Changed); // it already looked normal
        Assert.Equal(ButtonVisual.Normal, button.Visual);
        Assert.False(button.IsPressed);
    }

    [Fact]
    public void LosingCaptureCancelsThePress()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);

        ButtonResult lost = button.CaptureLost();

        Assert.False(lost.Activated);
        Assert.True(lost.Changed);
        Assert.Equal(ButtonVisual.Normal, button.Visual);
        Assert.False(button.IsPressed);
    }

    [Fact]
    public void CaptureLostAfterARelease_IsHarmless()
    {
        // The window releases capture after delivering the button-up, which then reports capture lost.
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);
        button.ButtonUp(true);

        Assert.Equal(default, button.CaptureLost());
        Assert.Equal(ButtonVisual.Hover, button.Visual);
    }

    [Fact]
    public void PressingOutsideTheButtonDoesNothingAndWantsNoCapture()
    {
        var button = new ButtonModel();

        ButtonResult down = button.ButtonDown(false);

        Assert.False(down.CaptureWanted);
        Assert.False(down.Changed);
        Assert.False(button.IsPressed);

        // Releasing over the button afterwards (dragged in from the background) must not activate it.
        Assert.False(button.ButtonUp(true).Activated);
    }

    [Fact]
    public void ReleaseWithoutAPressDoesNotActivate()
    {
        Assert.False(new ButtonModel().ButtonUp(true).Activated);
    }

    [Fact]
    public void ASecondPressWhileHeldIsIgnored()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);

        Assert.Equal(default, button.ButtonDown(true));
    }

    [Fact]
    public void ResetForgetsEverything()
    {
        var button = new ButtonModel();
        button.PointerMoved(true);
        button.ButtonDown(true);

        button.Reset();

        Assert.Equal(ButtonVisual.Normal, button.Visual);
        Assert.False(button.IsPressed);
        Assert.False(button.ButtonUp(true).Activated);
    }
}

public class DockContentLayoutTests
{
    [Fact]
    public void ButtonIsRightAlignedAndCenteredInTheHeaderAtBaseDpi()
    {
        PixelRect button = DockContentLayout.Button(1280, 96);

        Assert.Equal(new PixelRect(1280 - 152, 14, 128, 36), button);
    }

    [Fact]
    public void LayoutScalesWithDpi()
    {
        PixelRect button = DockContentLayout.Button(1920, 144);
        PixelRect header = DockContentLayout.Header(1920, 144);

        Assert.Equal(new PixelRect(1920 - 228, 21, 192, 54), button);
        Assert.Equal(new PixelRect(0, 0, 1920, 96), header);
    }

    [Fact]
    public void TheButtonIsInsideTheHeader()
    {
        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            PixelRect header = DockContentLayout.Header(1280, dpi);
            PixelRect button = DockContentLayout.Button(1280, dpi);

            Assert.True(button.X >= header.X);
            Assert.True(button.Y >= header.Y);
            Assert.True(button.Right <= header.Right);
            Assert.True(button.Bottom <= header.Bottom);
        }
    }
}
