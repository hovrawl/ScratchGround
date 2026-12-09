using ScratchGround;
using ScratchGround.Browser.Ladybird;
using ScratchGround.Browser.Ladybird.Engine;
using ScratchGround.Browser.Ladybird.Native;

namespace ScratchGround.Tests.Ladybird;

public sealed class LadybirdBridgeTests
{
    [Fact]
    public void InputMapper_MapsNavigationAndModifierKeysToLadybirdCodes()
    {
        Assert.Equal(0x08u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Backspace));
        Assert.Equal(0x09u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Tab));
        Assert.Equal(0x0Du, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Enter));
        Assert.Equal(0x1Bu, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Escape));
        Assert.Equal(0x25u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Left));
        Assert.Equal(0x41u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.A));
        Assert.Equal(0x5Au, LadybirdInputMapper.MapKeyCode(WindowsUiKey.Z));

        Assert.Equal((uint)'A', LadybirdInputMapper.MapCharacterKeyCode('a'));
        Assert.Equal((uint)'9', LadybirdInputMapper.MapCharacterKeyCode('9'));
        Assert.Equal(0x6Eu, LadybirdInputMapper.MapCharacterKeyCode('.'));

        int mods = LadybirdInputMapper.MapModifiers(shift: true, control: true, alt: true);
        Assert.Equal(LadybirdNative.ModShift | LadybirdNative.ModCtrl | LadybirdNative.ModAlt, mods);
    }

    [Theory]
    [InlineData(0, UiCursor.Default)]   // None
    [InlineData(1, UiCursor.None)]      // Hidden
    [InlineData(2, UiCursor.Default)]   // Arrow
    [InlineData(3, UiCursor.Crosshair)] // Crosshair
    [InlineData(4, UiCursor.Text)]      // IBeam
    [InlineData(5, UiCursor.ResizeHorizontal)]
    [InlineData(6, UiCursor.ResizeVertical)]
    [InlineData(7, UiCursor.ResizeNwSe)]
    [InlineData(8, UiCursor.ResizeNeSw)]
    [InlineData(11, UiCursor.Pointer)]  // Hand
    [InlineData(17, UiCursor.Move)]     // Move
    [InlineData(18, UiCursor.Wait)]     // Wait
    [InlineData(19, UiCursor.Progress)] // Progress
    [InlineData(20, UiCursor.NotAllowed)]
    public void InputMapper_MapsLadybirdStandardCursors(int standardCursor, UiCursor expected)
    {
        Assert.Equal(expected, LadybirdInputMapper.MapStandardCursor(standardCursor));
    }

    [Theory]
    [InlineData("", "https://example.com")]
    [InlineData("example.com", "https://example.com")]
    [InlineData("http://example.com/a", "http://example.com/a")]
    [InlineData("https://ladybird.org", "https://ladybird.org")]
    [InlineData("localhost:5000", "http://localhost:5000")]
    [InlineData("about:blank", "about:blank")]
    public void InputMapper_NormalizesUrls(string input, string expected)
    {
        Assert.Equal(expected, LadybirdInputMapper.NormalizeUrl(input));
    }

    [Fact]
    public void PixelFrameConverter_ConvertsRgbaToPremultipliedBgra()
    {
        byte[] rgba =
        [
            30, 64, 175, 255,   // opaque blue (#1e40af)
            200, 100, 50, 128,  // semi-transparent
            255, 255, 255, 0    // fully transparent
        ];

        PixelImage image = PixelFrameConverter.ToPremultipliedBgra(3, 1, rgba);

        Assert.Equal(3, image.Width);
        Assert.Equal(1, image.Height);

        ReadOnlySpan<byte> px = image.Pixels;
        // Pixel 0: BGRA = (175, 64, 30, 255)
        Assert.Equal(175, px[0]);
        Assert.Equal(64, px[1]);
        Assert.Equal(30, px[2]);
        Assert.Equal(255, px[3]);

        // Pixel 1: premultiplied with alpha 128
        Assert.Equal((byte)((50 * 128 + 127) / 255), px[4]);
        Assert.Equal((byte)((100 * 128 + 127) / 255), px[5]);
        Assert.Equal((byte)((200 * 128 + 127) / 255), px[6]);
        Assert.Equal(128, px[7]);

        // Pixel 2: transparent -> zeroed channels
        Assert.Equal(0, px[8]);
        Assert.Equal(0, px[9]);
        Assert.Equal(0, px[10]);
        Assert.Equal(0, px[11]);
    }

    [Fact]
    public void LaunchOptions_ParsesFlagsAndPositionalUrl()
    {
        LaunchOptions opts = LaunchOptions.Parse([
            "ladybird.org",
            "--width=1440",
            "--height=900",
            "--temp-profile"
        ]);

        Assert.Equal("https://ladybird.org", opts.StartUrl);
        Assert.Equal(1440, opts.WidthDips);
        Assert.Equal(900, opts.HeightDips);
        Assert.True(opts.TemporaryProfile);
    }

    [Fact]
    public void ManagedBridge_RendersHtmlAndResizesWhenNativeBinariesPresent()
    {
        if (!LadybirdRuntimePaths.TryResolve(out LadybirdRuntimeConfig config))
        {
            return;
        }

        using var frameSignal = new ManualResetEventSlim(false);
        using var engine = new LadybirdEngineHost(config, temporaryProfile: true);
        using LadybirdView view = engine.CreateView(
            640,
            480,
            1.0,
            onStateChanged: () => frameSignal.Set());

        view.LoadHtml(
            "<!doctype html><html><head><title>Managed Bridge OK</title></head>" +
            "<body style='margin:0;background:#1e40af;color:#fff'><h1>Hello</h1></body></html>");

        var surface = new PixelSurface();
        ulong lastGen = 0;
        PixelImage? initialFrame = null;
        DateTime deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            frameSignal.Wait(TimeSpan.FromMilliseconds(250));
            frameSignal.Reset();

            if (view.TryUpdateFrame(surface, ref lastGen, out PixelImage? candidate) &&
                candidate is { Width: 640, Height: 480 })
            {
                int idx = ((candidate.Height - 10) * candidate.Width + (candidate.Width - 10)) * 4;
                ReadOnlySpan<byte> px = candidate.Pixels;
                // BGRA for #1e40af -> B=175, G=64, R=30, A=255
                if (px[idx] > 140 && px[idx + 2] < 60 && px[idx + 3] == 255)
                {
                    initialFrame = candidate;
                    break;
                }
            }
        }

        Assert.NotNull(initialFrame);
        Assert.Same(surface, initialFrame.CacheKey);
        Assert.Equal("Managed Bridge OK", view.GetState().Title);

        // Live resize to 800x600 (coalesced via lb_view_resize)
        view.Resize(700, 500, 1.0);
        view.Resize(800, 600, 1.0);
        PixelImage? resizedFrame = null;
        DateTime resizeDeadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < resizeDeadline)
        {
            frameSignal.Wait(TimeSpan.FromMilliseconds(250));
            frameSignal.Reset();

            if (view.TryUpdateFrame(surface, ref lastGen, out PixelImage? candidate) &&
                candidate is { Width: 800, Height: 600 })
            {
                resizedFrame = candidate;
                break;
            }
        }

        Assert.NotNull(resizedFrame);
        Assert.Same(surface, resizedFrame.CacheKey);
        Assert.True(resizedFrame.Version > initialFrame.Version);

        // Switch live to zero-copy GPU shared-texture presentation and open the D3D12 handle via Direct2D.
        using var gpuSurface = new SharedTextureSurface();
        view.SetGpuPresentation(true);
        view.Resize(804, 604, 1.0);
        SharedTextureFrame? gpuFrame = null;
        DateTime gpuDeadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < gpuDeadline)
        {
            frameSignal.Wait(TimeSpan.FromMilliseconds(250));
            frameSignal.Reset();

            if (view.TryUpdateGpuFrame(gpuSurface, ref lastGen, out SharedTextureFrame? candidate) &&
                candidate is { Width: 804, Height: 604 })
            {
                gpuFrame = candidate;
                break;
            }
        }

        Assert.NotNull(gpuFrame);
        Assert.Equal(804, gpuFrame.Width);
        Assert.Equal(604, gpuFrame.Height);
        Assert.True(gpuFrame.TextureId > 0);
        Assert.Equal(SharedTextureFormat.R8G8B8A8Premultiplied, gpuFrame.Format);

        using var graphicsDevice = new WindowsGraphicsDevice();
        bool opened = graphicsDevice.TryValidateSharedTextureHandle(
            gpuSurface.SharedHandle,
            gpuFrame.Format,
            out int texWidth,
            out int texHeight,
            out int hr);
        Assert.True(opened, $"Expected Direct2D to open Ladybird's D3D shared handle, got HRESULT 0x{hr:X8}");
        Assert.True(texWidth >= 804, $"Expected backing texture width >= 804, got {texWidth}");
        Assert.True(texHeight >= 604, $"Expected backing texture height >= 604, got {texHeight}");
    }

    [Fact]
    public void SharedTextureCommand_DirtyRegionDetectsVersionChanges()
    {
        using var surface = new SharedTextureSurface();
        var frame1 = new SharedTextureFrame(surface, textureId: 1, width: 640, height: 480, SharedTextureFormat.R8G8B8A8Premultiplied, version: 1);
        var frame2 = new SharedTextureFrame(surface, textureId: 1, width: 640, height: 480, SharedTextureFormat.R8G8B8A8Premultiplied, version: 2);

        DrawRect bounds = new(10, 20, 200, 150);
        DrawCommand[] cmd1 = [new SharedTextureCommand(bounds, frame1)];
        DrawCommand[] cmd1Same = [new SharedTextureCommand(bounds, frame1)];
        DrawCommand[] cmd2 = [new SharedTextureCommand(bounds, frame2)];

        DirtyRegionResult unchanged = FrameDirtyRegion.Compute(cmd1, cmd1Same, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Unchanged, unchanged.Kind);

        DirtyRegionResult changed = FrameDirtyRegion.Compute(cmd1, cmd2, 800, 600, 96);
        Assert.Equal(DirtyRegionKind.Partial, changed.Kind);
        Assert.True(changed.Rect.Width > 0 && changed.Rect.Height > 0);
    }

    [Theory]
    [InlineData(0, 100, WindowResizeEdge.Left, UiCursor.ResizeHorizontal)]
    [InlineData(799, 100, WindowResizeEdge.Right, UiCursor.ResizeHorizontal)]
    [InlineData(100, 0, WindowResizeEdge.Top, UiCursor.ResizeVertical)]
    [InlineData(100, 599, WindowResizeEdge.Bottom, UiCursor.ResizeVertical)]
    [InlineData(2, 2, WindowResizeEdge.TopLeft, UiCursor.ResizeNwSe)]
    [InlineData(798, 2, WindowResizeEdge.TopRight, UiCursor.ResizeNeSw)]
    [InlineData(2, 598, WindowResizeEdge.BottomLeft, UiCursor.ResizeNeSw)]
    [InlineData(798, 598, WindowResizeEdge.BottomRight, UiCursor.ResizeNwSe)]
    [InlineData(400, 300, WindowResizeEdge.None, null)]
    [InlineData(-1, 300, WindowResizeEdge.None, null)]
    public void WindowState_HitTestResizeEdge_IdentifiesAllEdgesAndCursors(
        int clientX,
        int clientY,
        WindowResizeEdge expectedEdge,
        UiCursor? expectedCursor)
    {
        WindowResizeEdge edge = WindowState.HitTestResizeEdge(clientX, clientY, 800, 600, borderPixels: 6);
        Assert.Equal(expectedEdge, edge);
        Assert.Equal(expectedCursor, WindowState.CursorForResizeEdge(edge));
    }

    [Fact]
    public void WindowState_ComputeResizedBounds_AnchorsOppositeEdgesAndClampsMinimum()
    {
        var start = new ScreenPixelRect(100, 200, 800, 600);

        ScreenPixelRect grewRightBottom = WindowState.ComputeResizedBounds(
            start, WindowResizeEdge.BottomRight, deltaScreenX: 50, deltaScreenY: 40, minWidthPixels: 480, minHeightPixels: 320);
        Assert.Equal(new ScreenPixelRect(100, 200, 850, 640), grewRightBottom);

        // Pulling left/top past minimum must clamp at min size while keeping right/bottom anchored.
        ScreenPixelRect clampedLeftTop = WindowState.ComputeResizedBounds(
            start, WindowResizeEdge.TopLeft, deltaScreenX: 600, deltaScreenY: 500, minWidthPixels: 480, minHeightPixels: 320);
        Assert.Equal(new ScreenPixelRect(100 + 800 - 480, 200 + 600 - 320, 480, 320), clampedLeftTop);
        Assert.Equal(start.X + start.Width, clampedLeftTop.X + clampedLeftTop.Width);
        Assert.Equal(start.Y + start.Height, clampedLeftTop.Y + clampedLeftTop.Height);
    }

    [Fact]
    public void InputMapper_MapsMiddleButtonAndZoomKeys()
    {
        Assert.Equal(4, LadybirdInputMapper.MapPointerButton(WindowsUiPointerButton.Middle));
        Assert.Equal(0x6Au, LadybirdInputMapper.MapKeyCode(WindowsUiKey.OemPlus));
        Assert.Equal(0x6Bu, LadybirdInputMapper.MapKeyCode(WindowsUiKey.OemMinus));
        Assert.Equal(0x30u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.D0));
        Assert.Equal(0x39u, LadybirdInputMapper.MapKeyCode(WindowsUiKey.D9));
    }
}
