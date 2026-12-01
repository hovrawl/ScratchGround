using ScratchGround;

namespace ScratchGround.Tests;

public class DockPlacementTests
{
    // Large: 2/3 width, 2/5 height, 12 above the bottom, 40 of window margin for the shadow.
    private static readonly DockPreset Large = new(
        DockPreset.LargeWidthFraction,
        DockPreset.LargeHeightFraction,
        12,
        40);

    [Fact]
    public void Bottom_IsTwoThirdsWideTwoFifthsTallAndCenteredAtBaseDpi()
    {
        var area = new PixelRect(0, 0, 1920, 1040);

        BarLayout layout = DockPlacement.Bottom(area, 96, Large);

        Assert.Equal(new PixelRect(320, 1040 - 12 - 416, 1280, 416), layout.Visual);
    }

    [Fact]
    public void Bottom_WindowIsTheVisualRectanglePlusTheMarginOnEverySide()
    {
        var area = new PixelRect(0, 0, 1920, 1040);

        BarLayout layout = DockPlacement.Bottom(area, 96, Large);

        Assert.Equal(layout.Visual.Inflate(40), layout.Window);
        Assert.Equal(new PixelRect(40, 40, 1280, 416), layout.VisualInWindow);
    }

    [Fact]
    public void Bottom_SizeIsAFractionOfTheAreaSoItDoesNotScaleWithDpi_ButMarginsDo()
    {
        var area = new PixelRect(0, 0, 2880, 1560);

        BarLayout layout = DockPlacement.Bottom(area, 144, Large);

        Assert.Equal(1920, layout.Visual.Width);
        Assert.Equal(624, layout.Visual.Height);
        Assert.Equal(area.Bottom - 18, layout.Visual.Bottom); // 12 units at 144 DPI is 18 pixels
        Assert.Equal(60, layout.VisualInWindow.X); // 40 units at 144 DPI is 60 pixels
    }

    [Fact]
    public void Bottom_FollowsTheWorkAreaOnAMonitorLeftOfAndAbovePrimary()
    {
        var area = new PixelRect(-1920, -1080, 1920, 1040);

        BarLayout layout = DockPlacement.Bottom(area, 96, Large);

        Assert.Equal(-1920 + 320, layout.Visual.X);
        Assert.Equal(-1080 + 1040 - 12, layout.Visual.Bottom);
    }

    [Fact]
    public void Bottom_IsCenteredWithinTheArea()
    {
        var area = new PixelRect(100, 0, 1366, 728);

        BarLayout layout = DockPlacement.Bottom(area, 96, Large);

        int leftGap = layout.Visual.X - area.X;
        int rightGap = area.Right - layout.Visual.Right;

        Assert.InRange(leftGap - rightGap, -1, 1);
    }

    [Fact]
    public void Bottom_VisualStaysInsideTheAreaAndTheWindowContainsTheVisual()
    {
        var area = new PixelRect(0, 0, 1366, 728);

        foreach (uint dpi in new uint[] { 96, 120, 144, 192 })
        {
            BarLayout layout = DockPlacement.Bottom(area, dpi, Large);

            Assert.True(layout.Visual.X >= area.X);
            Assert.True(layout.Visual.Bottom <= area.Bottom);
            Assert.True(layout.Window.X <= layout.Visual.X);
            Assert.True(layout.Window.Bottom >= layout.Visual.Bottom);
        }
    }
}

public class DockVisibilityTests
{

    private static DockVisibilityModel VisibleModel()
    {
        var model = new DockVisibilityModel();
        model.Toggle();
        model.TransitionFinished();
        Assert.Equal(BarState.Visible, model.State);
        return model;
    }

    [Fact]
    public void StartsHidden()
    {
        Assert.Equal(BarState.Hidden, new DockVisibilityModel().State);
    }

    [Fact]
    public void TogglingWhileHiddenSummons()
    {
        var model = new DockVisibilityModel();

        Assert.Equal([DockCommand.Summon], model.Toggle());
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void TogglingWhileVisibleDismissesAndFinishingHides()
    {
        DockVisibilityModel model = VisibleModel();

        Assert.Equal([DockCommand.BeginDismiss], model.Toggle());
        Assert.Equal(BarState.Dismissing, model.State);
        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Hidden, model.State);
    }

    [Fact]
    public void TogglingDuringADismissalRecovers()
    {
        DockVisibilityModel model = VisibleModel();
        model.Toggle();

        Assert.Equal([DockCommand.Recover], model.Toggle());
        Assert.Equal(BarState.Summoning, model.State);
        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void TogglingDuringASummonDismissesWhenItFinishes()
    {
        var model = new DockVisibilityModel();
        model.Toggle();

        Assert.Empty(model.Toggle());
        Assert.Equal(BarState.Summoning, model.State); // not interrupted

        Assert.Equal([DockCommand.BeginDismiss], model.TransitionFinished());
        Assert.Equal(BarState.Dismissing, model.State);
    }

    [Fact]
    public void TogglingTwiceDuringASummonCancelsTheDismissal()
    {
        var model = new DockVisibilityModel();
        model.Toggle();
        model.Toggle();
        model.Toggle();

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void ARecoveryClearsAPendingDismissal()
    {
        DockVisibilityModel model = VisibleModel();
        model.Toggle(); // dismissing
        model.Toggle(); // recover (summoning)
        model.Toggle(); // pending dismissal during the recovery
        model.Toggle(); // cancelled

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }

    [Fact]
    public void TransitionFinishedWhileHiddenOrVisibleDoesNothing()
    {
        var model = new DockVisibilityModel();

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Hidden, model.State);

        model = VisibleModel();

        Assert.Empty(model.TransitionFinished());
        Assert.Equal(BarState.Visible, model.State);
    }
}
