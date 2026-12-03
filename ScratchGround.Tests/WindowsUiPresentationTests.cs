using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowsUiPresentationTests
{
    [Fact]
    public void SurfacePresentationAcceptsValidValuesAndRejectsInvalidOnes()
    {
        var presentation = new WindowsUiSurfacePresentation(2, 24, 0.94f, 0.5f, true, false);

        Assert.Equal(2, presentation.OffsetXDips);
        Assert.Equal(24, presentation.OffsetYDips);
        Assert.Equal(0.94f, presentation.Scale);
        Assert.Equal(0.94f, presentation.ScaleX);
        Assert.Equal(0.94f, presentation.ScaleY);
        Assert.Equal(0.5f, presentation.Opacity);
        Assert.False(presentation.AcceptsInput);

        var nonUniform = new WindowsUiSurfacePresentation(0, -60, 0.7f, 1.35f, 0.8f, true, false);
        Assert.Equal(0.7f, nonUniform.Scale);
        Assert.Equal(0.7f, nonUniform.ScaleX);
        Assert.Equal(1.35f, nonUniform.ScaleY);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiSurfacePresentation(float.NaN, 0, 1, 1, true, true));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiSurfacePresentation(0, float.PositiveInfinity, 1, 1, true, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsUiSurfacePresentation(0, 0, 0, 1, true, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsUiSurfacePresentation(0, 0, 1, 0, 1, true, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new WindowsUiSurfacePresentation(0, 0, 1, 1.1f, true, true));
        Assert.Throws<ArgumentException>(() => new WindowsUiSurfacePresentation(0, 0, 1, 0, false, true));
    }

    [Fact]
    public void GlobalHotKeyRequiresSupportedKeyAndAtLeastOneModifier()
    {
        var hotKey = new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true);

        Assert.Equal(WindowsUiKey.Space, hotKey.Key);
        Assert.True(hotKey.Control);
        Assert.True(hotKey.Alt);
        Assert.True(hotKey.NoRepeat);
        Assert.Throws<ArgumentException>(() => new WindowsUiHotKey(WindowsUiKey.Space));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHotKey((WindowsUiKey)int.MaxValue, control: true));
    }
}