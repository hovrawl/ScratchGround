using ScratchGround.Automation;
using ScratchGround.Testing;
using ScratchGround.Web.Scenes;
using Xunit;

namespace ScratchGround.Testing.Tests;

public class PictureTests
{
    [Fact]
    public void APngComesBackAsItWas()
    {
        Png picture = Noise(37, 23);

        Png read = Png.Decode(picture.Encode());

        Assert.Equal((37, 23), (read.Width, read.Height));
        Assert.Equal(picture.Rgba, read.Rgba);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void EveryRowFilterIsUndone(int filter)
    {
        // Two rows of two RGB pixels, filtered by hand.
        byte[] first = [10, 20, 30, 40, 50, 60], second = [15, 28, 41, 54, 67, 80];
        byte[] rows = [0, .. first, (byte)filter, .. Filtered()];

        Png read = Png.Decode(File(2, 2, rows));

        Assert.Equal([15, 28, 41, 255, 54, 67, 80, 255], read.Rgba[8..]);

        byte[] Filtered() => [.. second.Select((value, at) =>
        {
            int left = at >= 3 ? second[at - 3] : 0, up = first[at], corner = at >= 3 ? first[at - 3] : 0;
            int guess = left + up - corner;
            int paeth = new[] { left, up, corner }.MinBy(option => Math.Abs(guess - option));
            return (byte)(value - filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, _ => paeth });
        })];
    }

    [Fact]
    public void AStrayPixelMatchesAndAMovedBlockDoesNot()
    {
        Png before = Blank(100, 100), stray = Blank(100, 100), moved = Blank(100, 100);
        stray.Rgba[40] = 0;
        for (int at = 0; at < 400; at += 4)
        {
            moved.Rgba[at] = 0;
        }

        Assert.True(PictureDifference.Between(before.Encode(), stray.Encode(), PictureOptions.Default).Matches);
        PictureDifference difference = PictureDifference.Between(before.Encode(), moved.Encode(), PictureOptions.Default);
        Assert.False(difference.Matches);
        Assert.Equal("100 pixels differ (1%), between 0,0 and 99,0", difference.Summary);
        Assert.Equal([230, 20, 20, 255], Png.Decode(difference.Image).Rgba[..4]);
    }

    [Fact]
    public void AnotherSizeNeverMatches()
    {
        PictureDifference difference = PictureDifference.Between(Blank(10, 10).Encode(), Blank(10, 11).Encode(), PictureOptions.Default);

        Assert.False(difference.Matches);
        Assert.Contains("10x11 pixels, not 10x10", difference.Summary);
    }

    [Fact]
    public async Task AHeadlessAppHasNoPicture()
    {
        await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"));

        await Assert.ThrowsAsync<NotSupportedException>(app.PictureAsync);
        await Assert.ThrowsAsync<NotSupportedException>(() => app.AssertPictureAsync("start"));
    }

    [Fact]
    public async Task AFailureLeavesAReportWhenAskedTo()
    {
        string folder = Directory.CreateTempSubdirectory("scratchground-reports").FullName;
        string? before = UiReports.Folder;
        UiReports.Folder = folder;
        try
        {
            await using HeadlessApp app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"));
            await app.Get("increment").TapAsync();
            var failure = await Assert.ThrowsAsync<UiTestException>(() => app.Get("missing").TapAsync());

            string report = Path.GetFullPath(failure.Message[(failure.Message.IndexOf("Report: ") + 8)..]);
            Assert.StartsWith(folder, report);
            string page = System.IO.File.ReadAllText(report);
            Assert.Contains("There is no element for &#39;missing&#39;.", page);
            Assert.Contains("tap &#39;increment&#39;", page);
            Assert.Contains("Clicked 1 time", page);
        }
        finally
        {
            UiReports.Folder = before;
            Directory.Delete(folder, recursive: true);
        }
    }

    private static Png Blank(int width, int height)
    {
        byte[] rgba = new byte[width * height * 4];
        Array.Fill(rgba, (byte)255);
        return new Png(width, height, rgba);
    }

    private static Png Noise(int width, int height)
    {
        byte[] rgba = new byte[width * height * 4];
        new Random(1).NextBytes(rgba);
        return new Png(width, height, rgba);
    }

    // An RGB file, which Png never writes itself but browsers do.
    private static byte[] File(int width, int height, byte[] rows)
    {
        byte[] file = Blank(width, height).Encode();
        file[25] = 2;
        using var packed = new MemoryStream();
        using (var stream = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            stream.Write(rows);
        }

        byte[] data = packed.ToArray();
        byte[] length = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        return [.. file[..33], .. length, .. "IDAT"u8, .. data, 0, 0, 0, 0, 0, 0, 0, 0, .. "IEND"u8, 0, 0, 0, 0];
    }
}
