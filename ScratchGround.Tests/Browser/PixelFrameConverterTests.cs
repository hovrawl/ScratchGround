using ScratchGround;
using ScratchGround.Browser;
using ScratchGround.Browser.Engine;

namespace ScratchGround.Tests.Browser;

public sealed class PixelFrameConverterTests
{
    [Fact]
    public void ConvertsOpaqueAndTransparentAndSemiTransparentRgbaToPremultipliedBgra()
    {
        // 3x1 RGBA pixels:
        // Pixel 0: opaque red-orange (R=200, G=100, B=50, A=255) -> BGRA (50, 100, 200, 255)
        // Pixel 1: fully transparent (R=255, G=255, B=255, A=0) -> BGRA (0, 0, 0, 0)
        // Pixel 2: half-alpha (R=200, G=100, B=50, A=128) -> BGRA (25, 50, 100, 128)
        byte[] rgba =
        [
            200, 100, 50, 255,
            255, 255, 255, 0,
            200, 100, 50, 128
        ];

        PixelImage image = PixelFrameConverter.ToPremultipliedBgra(3, 1, rgba);

        Assert.Equal(3, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(12, image.Stride);

        ReadOnlySpan<byte> bgra = image.Pixels;
        Assert.Equal(50, bgra[0]);
        Assert.Equal(100, bgra[1]);
        Assert.Equal(200, bgra[2]);
        Assert.Equal(255, bgra[3]);

        Assert.Equal(0, bgra[4]);
        Assert.Equal(0, bgra[5]);
        Assert.Equal(0, bgra[6]);
        Assert.Equal(0, bgra[7]);

        Assert.Equal((byte)((50 * 128 + 127) / 255), bgra[8]);
        Assert.Equal((byte)((100 * 128 + 127) / 255), bgra[9]);
        Assert.Equal((byte)((200 * 128 + 127) / 255), bgra[10]);
        Assert.Equal(128, bgra[11]);
    }

    [Fact]
    public void ThrowsOnInvalidDimensionsOrMismatchedBufferLength()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelFrameConverter.ToPremultipliedBgra(0, 1, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelFrameConverter.ToPremultipliedBgra(1, -2, []));
        Assert.Throws<ArgumentException>(() => PixelFrameConverter.ToPremultipliedBgra(2, 2, new byte[4]));
    }

    [Fact]
    public void CliDefaultsToBrowserModeAndSupportsMinimalFlag()
    {
        BrowserLaunchOptions defaultOpts = BrowserLaunchOptions.Parse([]);
        Assert.Equal(BrowserSessionMode.Browser, defaultOpts.Mode);
        Assert.Equal(BrowserLaunchOptions.DefaultBrowserUrl, defaultOpts.ResolveStartUrl());

        BrowserLaunchOptions minimalOpts = BrowserLaunchOptions.Parse(["--mode=minimal", "--url=example.com", "--width=900", "--height=700"]);
        Assert.Equal(BrowserSessionMode.Minimal, minimalOpts.Mode);
        Assert.Equal("https://example.com", minimalOpts.ResolveStartUrl());
        Assert.Equal(900f, minimalOpts.WidthDips);
        Assert.Equal(700f, minimalOpts.HeightDips);

        BrowserLaunchOptions singleOpts = BrowserLaunchOptions.Parse(["--single", "https://starling.dev/"]);
        Assert.Equal(BrowserSessionMode.Minimal, singleOpts.Mode);
        Assert.Equal("https://starling.dev/", singleOpts.ResolveStartUrl());
    }
}
