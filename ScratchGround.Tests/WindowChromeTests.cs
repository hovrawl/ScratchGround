using ScratchGround;

namespace ScratchGround.Tests;

public sealed class WindowChromeTests
{
    [Fact]
    public void ChromeNoneEmitsNoShadowOrBorderCommands()
    {
        var shadows = new List<RoundedRectangleCommand>();
        var borders = new List<RoundedBorderCommand>();
        var bounds = new DrawRect(0, 0, 800, 600);

        WindowChromeCommands.AppendShadowCommands(WindowsUiWindowChrome.None, bounds, shadows);
        WindowChromeCommands.AppendBorderCommands(WindowsUiWindowChrome.None, bounds, isActive: true, borders);

        Assert.Empty(shadows);
        Assert.Empty(borders);
        Assert.False(WindowsUiWindowChrome.None.HasFocusAwareBorder);
    }

    [Fact]
    public void FloatingCardPresetsScaleShadowAlphaBetweenDarkAndLightThemes()
    {
        var bounds = new DrawRect(0, 0, 1180, 760);
        WindowsUiWindowChrome dark = WindowsUiWindowChrome.FloatingCardDark(18f);
        WindowsUiWindowChrome light = WindowsUiWindowChrome.FloatingCardLight(18f);

        var darkShadows = new List<RoundedRectangleCommand>();
        var lightShadows = new List<RoundedRectangleCommand>();
        WindowChromeCommands.AppendShadowCommands(dark, bounds, darkShadows);
        WindowChromeCommands.AppendShadowCommands(light, bounds, lightShadows);

        Assert.Equal(WindowChromeCommands.ShadowLayerCount, darkShadows.Count);
        Assert.Equal(WindowChromeCommands.ShadowLayerCount, lightShadows.Count);

        float margin = dark.ShadowMarginDips;
        foreach (RoundedRectangleCommand layer in darkShadows)
        {
            Assert.True(layer.Bounds.X >= -margin);
            Assert.True(layer.Bounds.Y >= -margin);
            Assert.True(layer.Bounds.Right <= bounds.Width + margin);
            Assert.True(layer.Bounds.Bottom <= bounds.Height + margin);
            Assert.Equal(0f, layer.Color.R);
            Assert.Equal(0f, layer.Color.G);
            Assert.Equal(0f, layer.Color.B);
            Assert.True(layer.Color.A > 0f);
        }

        // Innermost layer is darker than outermost layer
        Assert.True(darkShadows[^1].Color.A > darkShadows[0].Color.A);
        // Light theme shadow is softer than dark theme shadow
        Assert.True(lightShadows[^1].Color.A < darkShadows[^1].Color.A);
        Assert.True(lightShadows[0].Color.A > 0f);
    }

    [Fact]
    public void DualRingBorderEmitsOuterAndInnerStrokesAndRespondsToFocus()
    {
        var bounds = new DrawRect(0, 0, 600, 400);
        WindowsUiWindowChrome chrome = WindowsUiWindowChrome.FloatingCardDark(12f, WindowsUiBorderStyle.DualRing);

        var active = new List<RoundedBorderCommand>();
        var inactive = new List<RoundedBorderCommand>();
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: true, active);
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: false, inactive);

        Assert.Equal(2, active.Count);
        Assert.Equal(2, inactive.Count);

        // Outer ring sits at exact content bounds with full corner radius
        Assert.Equal(bounds, active[0].Bounds);
        Assert.Equal(12f, active[0].Radius);
        Assert.Equal(1f, active[0].Width);

        // Inner ring sits 1 DIP inside with corner radius - 1
        Assert.Equal(new DrawRect(1, 1, 598, 398), active[1].Bounds);
        Assert.Equal(11f, active[1].Radius);
        Assert.Equal(1f, active[1].Width);

        // Focused strokes are stronger than inactive strokes
        Assert.True(active[0].Color.A > inactive[0].Color.A);
        Assert.True(active[1].Color.A > inactive[1].Color.A);
    }

    [Theory]
    [InlineData(WindowsUiBorderStyle.None, 0)]
    [InlineData(WindowsUiBorderStyle.Hairline, 1)]
    [InlineData(WindowsUiBorderStyle.DualRing, 2)]
    [InlineData(WindowsUiBorderStyle.AccentFocus, 1)]
    public void BorderStylePropertySwitchesEmittedStrokeCount(WindowsUiBorderStyle style, int expectedCount)
    {
        var bounds = new DrawRect(0, 0, 500, 300);
        WindowsUiWindowChrome chrome = WindowsUiWindowChrome.FloatingCardDark(18f, style);

        var active = new List<RoundedBorderCommand>();
        var inactive = new List<RoundedBorderCommand>();
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: true, active);
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: false, inactive);

        Assert.Equal(expectedCount, active.Count);
        Assert.Equal(expectedCount, inactive.Count);
        if (expectedCount > 0)
        {
            Assert.NotEqual(active[0].Color, inactive[0].Color);
        }
    }

    [Fact]
    public void StaticBorderIgnoresFocusStateWhenFocusAwareIsFalse()
    {
        var bounds = new DrawRect(0, 0, 500, 300);
        WindowsUiWindowChrome chrome = WindowsUiWindowChrome.FloatingCardDark(18f) with { FocusAware = false };

        Assert.False(chrome.HasFocusAwareBorder);

        var active = new List<RoundedBorderCommand>();
        var inactive = new List<RoundedBorderCommand>();
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: true, active);
        WindowChromeCommands.AppendBorderCommands(chrome, bounds, isActive: false, inactive);

        Assert.Equal(active, inactive);
    }

    [Theory]
    [InlineData(96u, 0f, 0f, false, 0, 0)]
    [InlineData(96u, 0f, 28f, true, 0, 28)]
    [InlineData(144u, 0f, 28f, true, 0, 42)]
    [InlineData(192u, 0f, 28f, true, 0, 56)]
    [InlineData(96u, 192f, 30f, true, 192, 30)]
    [InlineData(144u, 192f, 30f, true, 288, 45)]
    [InlineData(192u, 192f, 30f, true, 384, 60)]
    public void ComputesPresentationAndSurfaceGeometryAcrossDpis(
        uint dpi,
        float presentationPaddingDips,
        float shadowMarginDips,
        bool expectedNeedsPresentation,
        int expectedPresentationPx,
        int expectedShadowPx)
    {
        var content = new ScreenPixelRect(100, 200, 800, 600);
        WindowsUiChromeGeometry geometry = WindowsUiGeometry.ComputeChromeGeometry(
            content,
            presentationPaddingDips,
            shadowMarginDips,
            dpi);

        Assert.Equal(expectedNeedsPresentation, geometry.NeedsPresentationWindow);
        Assert.Equal(expectedPresentationPx, geometry.PresentationPaddingPixels);
        Assert.Equal(expectedShadowPx, geometry.ShadowMarginPixels);

        int totalPad = expectedPresentationPx + expectedShadowPx;
        Assert.Equal(
            new ScreenPixelRect(
                content.X - totalPad,
                content.Y - totalPad,
                content.Width + 2 * totalPad,
                content.Height + 2 * totalPad),
            geometry.PresentationBounds);
        Assert.Equal(
            new PixelSize(
                content.Width + 2 * expectedShadowPx,
                content.Height + 2 * expectedShadowPx),
            geometry.SurfaceSize);
    }

    [Fact]
    public void HostOptionsDefaultsToNoneChromeAndRejectsInvalidChromeValues()
    {
        var bounds = new ScreenPixelRect(0, 0, 400, 300);
        var defaultOptions = new WindowsUiHostOptions("Test", bounds);
        Assert.Equal(WindowsUiWindowChrome.None, defaultOptions.Chrome);

        WindowsUiWindowChrome customChrome = WindowsUiWindowChrome.FloatingCardLight(12f);
        var withChrome = new WindowsUiHostOptions("Test", bounds, chrome: customChrome);
        Assert.Equal(customChrome, withChrome.Chrome);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHostOptions("Test", bounds, chrome: new WindowsUiWindowChrome(CornerRadiusDips: -1f)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHostOptions("Test", bounds, chrome: new WindowsUiWindowChrome(Shadow: new WindowsUiWindowShadow(-5f))));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new WindowsUiHostOptions("Test", bounds, chrome: new WindowsUiWindowChrome(Shadow: new WindowsUiWindowShadow(10f, OpacityScale: float.NaN))));
    }
}
