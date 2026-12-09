using System.Buffers.Binary;
using ScratchGround;

namespace ScratchGround.Tests;

public class LibraryImageTests
{
    [Fact]
    public void PixelImageCopiesPackedPremultipliedPixels()
    {
        byte[] source = [10, 20, 30, 40];
        var image = new PixelImage(1, 1, source);
        source[0] = 0;

        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(4, image.Stride);
        Assert.Equal(new byte[] { 10, 20, 30, 40 }, image.Pixels.ToArray());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    [InlineData(int.MaxValue, int.MaxValue)]
    public void PixelImageRejectsInvalidDimensions(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PixelImage(width, height, []));
    }

    [Fact]
    public void PixelImageRejectsWrongLengthAndNonPremultipliedChannels()
    {
        Assert.Throws<ArgumentException>(() => new PixelImage(1, 1, [0, 0, 0]));
        Assert.Throws<ArgumentException>(() => new PixelImage(1, 1, [11, 0, 0, 10]));
        Assert.Throws<ArgumentException>(() => new PixelImage(1, 1, [0, 11, 0, 10]));
        Assert.Throws<ArgumentException>(() => new PixelImage(1, 1, [0, 0, 11, 10]));
    }

    [Fact]
    public void WicDecodesBmpIntoPackedBgraAndEnforcesPixelBudget()
    {
        byte[] bmp = new byte[62];
        bmp[0] = (byte)'B';
        bmp[1] = (byte)'M';
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(2), bmp.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(10), 54);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(14), 40);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(18), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(22), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(26), 1);
        BinaryPrimitives.WriteInt16LittleEndian(bmp.AsSpan(28), 24);
        BinaryPrimitives.WriteInt32LittleEndian(bmp.AsSpan(34), 8);
        bmp[54] = 10;
        bmp[55] = 20;
        bmp[56] = 30;

        PixelImage image = WindowsImageDecoder.Decode(bmp);

        Assert.Equal(2, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal(new byte[] { 10, 20, 30, 255, 0, 0, 0, 255 }, image.Pixels.ToArray());
        Assert.Throws<ArgumentException>(() => WindowsImageDecoder.Decode(bmp, maximumPixelCount: 1));
        Assert.Throws<ArgumentException>(() => WindowsImageDecoder.Decode([]));
    }

    [Fact]
    public void ImageUnderlayFollowsPresentationWithoutCopyingPixelsOrChangingRestingBounds()
    {
        var image = new PixelImage(1, 1, [10, 20, 30, 255]);
        var bounds = new DrawRect(-10, 20, 100, 50);
        var element = new ArrangedElement("cover", "cover", bounds, new() { Image = new(image) });
        IReadOnlyList<DrawCommand> commands = new ElementAspectRenderer().CreateUnderlayCommands(element);
        var original = Assert.IsType<ImageCommand>(Assert.Single(commands));
        Assert.Equal(bounds, original.Bounds);
        Assert.Same(image, original.Image);
        var frame = new ElementFrame(new(0, 0, 400, 300), commands, [element])
        {
            CommandSources = [new("cover")]
        };

        ElementFrame translated = ElementPresentation.TranslateSubtree(frame, "cover", -5, 7);
        var translatedImage = Assert.IsType<ImageCommand>(Assert.Single(translated.Commands));
        Assert.Equal(new DrawRect(-15, 27, 100, 50), translatedImage.Bounds);
        Assert.Same(image, translatedImage.Image);

        var target = new DrawRect(30, 40, 200, 25);
        ElementFrame mapped = ElementPresentation.MapSubtreeToBounds(frame, "cover", target);
        var mappedImage = Assert.IsType<ImageCommand>(Assert.Single(mapped.Commands));
        Assert.Equal(target, mappedImage.Bounds);
        Assert.Same(image, mappedImage.Image);
        Assert.Equal(bounds, original.Bounds);
        Assert.Equal(bounds, Assert.Single(frame.Elements).Bounds);
    }

    [Fact]
    public void PixelSurfaceReusesBackingStoreAndSignalsDirtyRegionsOnCommit()
    {
        var surface = new PixelSurface();
        Assert.Throws<InvalidOperationException>(() => surface.Commit());

        Span<byte> firstWrite = surface.BeginWrite(2, 2);
        firstWrite.Fill(255);
        PixelImage first = surface.Commit();

        Assert.Equal(2, first.Width);
        Assert.Equal(2, first.Height);
        Assert.Equal(16, first.Pixels.Length);
        Assert.Equal(1ul, first.Version);
        Assert.Same(surface, first.CacheKey);

        // Same frame reference -> FrameDirtyRegion reports Unchanged.
        var bounds = new DrawRect(0, 0, 100, 100);
        IReadOnlyList<DrawCommand> frame1 = [new ImageCommand(bounds, first)];
        DirtyRegionResult unchanged = FrameDirtyRegion.Compute(frame1, [new ImageCommand(bounds, first)], 200, 200, 96);
        Assert.Equal(DirtyRegionKind.Unchanged, unchanged.Kind);

        // New commit on the same PixelSurface -> same CacheKey, incremented Version, FrameDirtyRegion detects change.
        Span<byte> secondWrite = surface.BeginWrite(2, 2);
        secondWrite[0] = 10;
        secondWrite[1] = 20;
        secondWrite[2] = 30;
        secondWrite[3] = 255;
        PixelImage second = surface.Commit();

        Assert.Same(surface, second.CacheKey);
        Assert.Equal(2ul, second.Version);
        Assert.NotSame(first, second);
        Assert.Equal(10, second.Pixels[0]);

        DirtyRegionResult changed = FrameDirtyRegion.Compute(frame1, [new ImageCommand(bounds, second)], 200, 200, 96);
        Assert.Equal(DirtyRegionKind.Partial, changed.Kind);

        // Shrinking reuses the buffer and exposes only the active byte slice.
        Span<byte> shrunkWrite = surface.BeginWrite(1, 1);
        Assert.Equal(4, shrunkWrite.Length);
        shrunkWrite[0] = 42;
        shrunkWrite[1] = 43;
        shrunkWrite[2] = 44;
        shrunkWrite[3] = 255;
        PixelImage shrunk = surface.Commit();

        Assert.Equal(1, shrunk.Width);
        Assert.Equal(1, shrunk.Height);
        Assert.Equal(4, shrunk.Pixels.Length);
        Assert.Equal(42, shrunk.Pixels[0]);
        Assert.Equal(3ul, shrunk.Version);
    }
}