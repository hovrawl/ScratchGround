using ScratchGround.Tests.Style;

namespace ScratchGround.Tests;

/// <summary>Fonts an app ships in memory. They need DirectWrite, so anywhere but Windows these check nothing.</summary>
public sealed class WindowsBundledFontTests
{
    private const string Sample = "nnnn";
    private static readonly TextStyle Bundled = new("Fredoka", 20, 600);
    private static readonly TextStyle Installed = new("Segoe UI", 20);

    private static byte[] Fredoka => StyleGallery.ReadFont("Fredoka-SemiBold.ttf");

    [Fact]
    public void ABundledFamily_IsMeasuredInItsOwnFont()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var text = new WindowsTextService(fonts: [Fredoka]);

        // The file's own advance for "n" is 563 of 1000 units.
        Assert.Equal(4 * 0.563f * 20, text.Measure(Sample, Bundled).Width, 0.05f);
        Assert.Equal(text.Measure(Sample, Bundled), text.Measure(Sample, Bundled with { Family = "fredoka" }));
    }

    [Fact]
    public void AFamilyThatIsNotBundled_StillComesFromTheSystem()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var system = new WindowsTextService();
        using var text = new WindowsTextService(fonts: [Fredoka]);

        Assert.Equal(system.Measure(Sample, Installed), text.Measure(Sample, Installed));
        Assert.NotEqual(text.Measure(Sample, Bundled), system.Measure(Sample, Bundled));
    }

    [Fact]
    public void ClosingOneWindow_LeavesAnothersFontsLoaded()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var stays = new WindowsTextService(fonts: [Fredoka]);
        TextSize expected;
        using (var closes = new WindowsTextService(fonts: [Fredoka]))
        {
            expected = closes.Measure(Sample, Bundled);
        }

        Assert.Equal(expected, stays.Measure(Sample, Bundled));
    }

    [Fact]
    public void BytesThatAreNotAFont_AreNamedInTheError()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        ArgumentException error = Assert.Throws<ArgumentException>(
            () => new WindowsTextService(fonts: [Fredoka, new byte[] { 1, 2, 3, 4 }]));
        Assert.Contains("Font 1 ", error.Message);
        Assert.Throws<ArgumentException>(() => new WindowsTextService(fonts: [ReadOnlyMemory<byte>.Empty]));
    }
}
