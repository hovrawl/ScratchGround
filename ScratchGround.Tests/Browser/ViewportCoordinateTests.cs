using ScratchGround;
using ScratchGround.Browser.Starling.Engine;
using ScratchGround.Browser.Starling.Tabs;
using ScratchGround.Browser.Starling.Viewport;

namespace ScratchGround.Tests.Browser;

public sealed class ViewportCoordinateTests
{
    [Fact]
    public void MapsClientPixelsToViewportCssCoordinatesAtHighDpiWithOffset()
    {
        var controller = new BrowserViewportController();
        // Collapsed rail is 44 DIPs wide, header is 36 DIPs tall
        var bounds = new DrawRect(44f, 36f, 1000f, 700f);
        controller.UpdateViewportBounds(bounds, dpi: 144, activeWorker: null); // 1.5x scale

        // Client pixel (216, 129) at 1.5x -> DIP (144, 86) -> viewport CSS (100, 50)
        bool inside = controller.TryMapClientPixelsToViewportCss(216, 129, dpi: 144, out ViewportPoint point);

        Assert.True(inside);
        Assert.Equal(100.0, point.CssX, precision: 3);
        Assert.Equal(50.0, point.CssY, precision: 3);
    }

    [Fact]
    public void RejectsClientPixelsOutsideViewportBounds()
    {
        var controller = new BrowserViewportController();
        controller.UpdateViewportBounds(new DrawRect(240f, 36f, 800f, 700f), dpi: 96, activeWorker: null);

        // Inside pinned rail (x = 100 < 240)
        Assert.False(controller.TryMapClientPixelsToViewportCss(100, 200, dpi: 96, out _));
        // Inside header (y = 20 < 36)
        Assert.False(controller.TryMapClientPixelsToViewportCss(400, 20, dpi: 96, out _));
    }

    [Fact]
    public async Task SyncViewportGeometryDeduplicatesResizeAndScaleCommands()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(fake, TabLifecycleState.Active);
        var controller = new BrowserViewportController();

        controller.UpdateViewportBounds(new DrawRect(0, 0, 800, 600), dpi: 120, worker);
        controller.UpdateViewportBounds(new DrawRect(0, 0, 800, 600), dpi: 120, worker);
        await worker.FlushAsync();

        Assert.Single(fake.Operations, op => op == "Scale:1.25");
        Assert.Single(fake.Operations, op => op == "Resize:800x600");

        // Now shrink viewport as if rail pinned open
        controller.UpdateViewportBounds(new DrawRect(240, 0, 560, 600), dpi: 120, worker);
        await worker.FlushAsync();

        Assert.Single(fake.Operations, op => op == "Resize:560x600");
    }

    [Fact]
    public async Task SuppressesViewportInputWhenOverlayIsFocused()
    {
        var fake = new FakeBrowserPageSession();
        await using var worker = new TabWorker(fake, TabLifecycleState.Active);
        worker.Navigate("https://example.com/");
        await worker.FlushAsync();

        var controller = new BrowserViewportController();
        controller.UpdateViewportBounds(new DrawRect(0, 0, 800, 600), dpi: 96, worker);

        var keyEvent = new WindowsUiInputEvent(
            WindowsUiInputKind.KeyDown,
            PresentedFrame: null,
            ElementPath: null,
            Key: WindowsUiKey.Enter,
            ClientX: 100,
            ClientY: 100,
            Dpi: 96,
            TimeSeconds: 1.0);

        bool suppressedResult = controller.ForwardInput(keyEvent, worker, inputSuppressed: true);
        await worker.FlushAsync();

        Assert.False(suppressedResult);
        Assert.DoesNotContain("Key:Enter", fake.Operations);

        bool forwardedResult = controller.ForwardInput(keyEvent, worker, inputSuppressed: false);
        await worker.FlushAsync();

        Assert.True(forwardedResult);
        Assert.Contains("Key:Enter", fake.Operations);
    }
}
