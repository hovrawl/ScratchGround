using ScratchGround.Emoter.Windows;

namespace ScratchGround.Tests.Emoter;

public sealed class CursorPlacementAndChordTests
{
    [Fact]
    public void AnchorNearCursor_PrimaryMonitor_PlacesBelowRightWithOffset()
    {
        ScreenPixelRect workArea = new(0, 0, 1920, 1040);
        PixelPoint cursor = new(500, 400);
        PixelSize popup = new(360, 340);

        ScreenPixelRect placed = CursorPlacement.AnchorNearCursor(cursor, workArea, popup, offsetPixels: 12);

        Assert.Equal(512, placed.X);
        Assert.Equal(412, placed.Y);
        Assert.Equal(360, placed.Width);
        Assert.Equal(340, placed.Height);
    }

    [Fact]
    public void AnchorNearCursor_NearBottomRightEdge_FlipsAndClampsInsideWorkArea()
    {
        ScreenPixelRect workArea = new(0, 0, 1920, 1040);
        PixelPoint cursor = new(1900, 1020);
        PixelSize popup = new(360, 340);

        ScreenPixelRect placed = CursorPlacement.AnchorNearCursor(cursor, workArea, popup, offsetPixels: 12);

        Assert.True(placed.X >= workArea.X);
        Assert.True(placed.Y >= workArea.Y);
        Assert.True(placed.Right <= workArea.Right);
        Assert.True(placed.Bottom <= workArea.Bottom);
        Assert.Equal(1900 - 12 - 360, placed.X);
        Assert.Equal(1020 - 12 - 340, placed.Y);
    }

    [Fact]
    public void AnchorNearCursor_NegativeSecondaryMonitor_PreservesSignedCoordinates()
    {
        ScreenPixelRect workArea = new(-1920, -200, 1920, 1080);
        PixelPoint cursor = new(-1915, -195);
        PixelSize popup = new(360, 340);

        ScreenPixelRect placed = CursorPlacement.AnchorNearCursor(cursor, workArea, popup, offsetPixels: 12);

        Assert.Equal(-1903, placed.X);
        Assert.Equal(-183, placed.Y);
        Assert.True(placed.X >= workArea.X && placed.Right <= workArea.Right);
        Assert.True(placed.Y >= workArea.Y && placed.Bottom <= workArea.Bottom);
    }

    [Theory]
    [InlineData(ChordState.VkOemPeriod)]
    [InlineData(ChordState.VkOem1)]
    public void ChordState_WinPlusTrigger_SwallowsTriggersMasksOnceAndSwallowsAutoRepeatAndKeyUp(int triggerVk)
    {
        ChordState state = new();

        ChordDecision firstDown = state.OnKey(triggerVk, isDown: true, HookModifiers.Win, isInjected: false);
        Assert.True(firstDown.Swallow);
        Assert.True(firstDown.Trigger);
        Assert.True(firstDown.MaskStartMenu);

        ChordDecision repeatDown = state.OnKey(triggerVk, isDown: true, HookModifiers.Win, isInjected: false);
        Assert.True(repeatDown.Swallow);
        Assert.False(repeatDown.Trigger);
        Assert.False(repeatDown.MaskStartMenu);

        ChordDecision keyUp = state.OnKey(triggerVk, isDown: false, HookModifiers.Win, isInjected: false);
        Assert.True(keyUp.Swallow);
        Assert.False(keyUp.Trigger);

        ChordDecision afterRelease = state.OnKey(triggerVk, isDown: true, HookModifiers.None, isInjected: false);
        Assert.Equal(ChordDecision.PassThrough, afterRelease);
    }

    [Fact]
    public void ChordState_IgnoresInjectedEventsAndUnrelatedChords()
    {
        ChordState state = new();

        Assert.Equal(
            ChordDecision.PassThrough,
            state.OnKey(ChordState.VkOemPeriod, isDown: true, HookModifiers.Win, isInjected: true));

        Assert.Equal(
            ChordDecision.PassThrough,
            state.OnKey('E', isDown: true, HookModifiers.Win, isInjected: false));

        Assert.Equal(
            ChordDecision.PassThrough,
            state.OnKey(ChordState.VkOemPeriod, isDown: true, HookModifiers.Win | HookModifiers.Shift, isInjected: false));
    }
}
