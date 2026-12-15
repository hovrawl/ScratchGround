using ScratchGround;
using ScratchGround.Browser.Starling;
using ScratchGround.Browser.Starling.Tabs;

namespace ScratchGround.Tests.Browser;

public sealed class TabRailStateTests
{
    [Fact]
    public void HoverExpandOverlaysWithoutChangingLayoutWidth()
    {
        var rail = new TabRailState(transitionDurationSeconds: 0.10, hoverExitGraceSeconds: 0.20);
        var body = new DrawRect(0, 36, 1200, 764);

        Assert.Equal(TabRailMode.Collapsed, rail.Mode);
        Assert.Equal(TabRailState.CollapsedWidthDips, rail.LayoutWidthDips);
        Assert.Equal(1156f, rail.ComputeViewportWidth(1200f));

        // Pointer moves into collapsed rail
        rail.UpdatePointer(dipX: 20f, dipY: 120f, body, nowSeconds: 1.0);
        Assert.Equal(TabRailMode.HoverExpanded, rail.Mode);
        Assert.Equal(TabRailState.CollapsedWidthDips, rail.LayoutWidthDips);
        Assert.True(rail.IsOverlayVisible);

        // Advance past transition duration
        rail.Advance(1.15);
        Assert.Equal(TabRailState.ExpandedWidthDips, rail.VisualWidthDips, precision: 2);
        Assert.Equal(TabRailState.CollapsedWidthDips, rail.LayoutWidthDips);
        Assert.Equal(1156f, rail.ComputeViewportWidth(1200f));
    }

    [Fact]
    public void PointerLeaveCollapsesAfterGraceDelay()
    {
        var rail = new TabRailState(transitionDurationSeconds: 0.10, hoverExitGraceSeconds: 0.20);
        var body = new DrawRect(0, 36, 1200, 764);

        rail.UpdatePointer(20f, 120f, body, nowSeconds: 1.0);
        rail.Advance(1.15);
        Assert.Equal(TabRailMode.HoverExpanded, rail.Mode);

        // Pointer leaves rail at t=1.20
        rail.UpdatePointer(400f, 120f, body, nowSeconds: 1.20);
        rail.Advance(1.30); // Still inside 0.20s grace delay
        Assert.Equal(TabRailMode.HoverExpanded, rail.Mode);

        // Past grace delay (t=1.41) + transition duration (t=1.55)
        rail.Advance(1.41);
        Assert.Equal(TabRailMode.Collapsed, rail.Mode);
        rail.Advance(1.55);
        Assert.Equal(TabRailState.CollapsedWidthDips, rail.VisualWidthDips, precision: 2);
        Assert.False(rail.IsOverlayVisible);
    }

    [Fact]
    public void ClickToPinChangesLayoutWidthAndResizesViewportCleanly()
    {
        var rail = new TabRailState(transitionDurationSeconds: 0.10, hoverExitGraceSeconds: 0.20);

        rail.TogglePin(nowSeconds: 1.0);
        Assert.Equal(TabRailMode.PinnedExpanded, rail.Mode);
        Assert.True(rail.IsPinned);
        Assert.False(rail.IsOverlayVisible);
        Assert.Equal(TabRailState.ExpandedWidthDips, rail.LayoutWidthDips);
        Assert.Equal(960f, rail.ComputeViewportWidth(1200f));

        rail.TogglePin(nowSeconds: 2.0);
        Assert.Equal(TabRailMode.Collapsed, rail.Mode);
        Assert.False(rail.IsPinned);
        Assert.Equal(TabRailState.CollapsedWidthDips, rail.LayoutWidthDips);
        Assert.Equal(1156f, rail.ComputeViewportWidth(1200f));
    }

    [Fact]
    public async Task ClickInsideHoverExpandedOverlayDoesNotLeakToWebViewport()
    {
        var fake = new FakeBrowserPageSession();
        using var scene = new BrowserScene(
            new BrowserLaunchOptions(BrowserSessionMode.Browser, "https://example.com/"),
            sessionFactory: (_, _, _) => fake);

        await scene.ActiveTab!.Worker!.FlushAsync();

        // Simulate a presented frame with body [0,36,1200,764] and viewport [44,36,1156,764]
        var arranged = new ElementFrame(
            new DrawRect(0, 0, 1200, 800),
            [],
            [
                new ArrangedElement("root", "root", new DrawRect(0, 0, 1200, 800), new ElementOptions()),
                new ArrangedElement("root/body", "body", new DrawRect(0, 36, 1200, 764), new ElementOptions()),
                new ArrangedElement("root/body/web-viewport", "web-viewport", new DrawRect(44, 36, 1156, 764), new ElementOptions())
            ]);
        scene.PresentFrame(arranged);

        // Hover over collapsed rail to expand overlay
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerMoved, null, null, null, ClientX: 20, ClientY: 120, Dpi: 96, TimeSeconds: 1.0));
        scene.AdvanceAnimations(1.20);
        Assert.True(scene.TabRail.IsOverlayVisible);

        // Click at x=150 (over the expanded overlay, which overlaps viewport x>=44)
        scene.HandleInput(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, null, null, null, ClientX: 150, ClientY: 120, Dpi: 96, TimeSeconds: 1.25));
        await scene.ActiveTab.Worker.FlushAsync();

        Assert.DoesNotContain(fake.Operations, op => op.StartsWith("MouseDown:", StringComparison.Ordinal));
    }
}
