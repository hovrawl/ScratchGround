using ScratchGround.Kit;
using ScratchGround.Style;

namespace ScratchGround.Tests;

public sealed class LiveSurfaceTests
{
    [Fact]
    public void SurfaceAspect_EmitsLiveSurfaceCommandThroughDefaultAspectRenderer()
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        var ui = new UiBuilder();
        SurfaceStyle style = KitSurfaces.CraftedCard(KitThemes.Dark);

        using (ui.OpenElement("panel", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(240), Height = ElementSize.Fixed(140) },
                   PaintAspects = [new SurfaceAspect(style)],
               }))
        {
        }

        ElementFrame frame = layout.Arrange(ui, 400, 300);
        SurfaceCommand cmd = Assert.IsType<SurfaceCommand>(Assert.Single(frame.Commands));
        Assert.Equal(style, cmd.Style);
        Assert.Equal(240, cmd.Bounds.Width);
        Assert.Equal(140, cmd.Bounds.Height);
        Assert.True(cmd.ComputePaintBounds().Height > cmd.Bounds.Height);

        ElementFrame moved = ElementPresentation.TranslateSubtree(frame, frame.Elements[0].Path, 15, 25);
        SurfaceCommand movedCmd = Assert.IsType<SurfaceCommand>(Assert.Single(moved.Commands));
        Assert.Equal(15, movedCmd.Bounds.X);
        Assert.Equal(25, movedCmd.Bounds.Y);

        var buffer = new RenderCommandBuffer();
        buffer.Encode(moved.Commands);
        Assert.Equal(1, buffer.Count);
    }

    [Fact]
    public void StyleSurfaces_TranslatesStyleRecipesToLiveSurfaceStyles()
    {
        StyleTheme theme = StyleTheme.Storybook;

        SurfaceStyle button = StyleSurfaces.Create(StyleRecipeKind.Button, StyleRole.AccentGreen, StyleState.Normal, theme);
        Assert.Equal(SurfaceShapeKind.Pill, button.Shape);
        Assert.Equal(DrawBrushKind.LinearGradient, button.Fill.Kind);
        Assert.True(button.OutlineWidth > 0);
        Assert.True(button.GlossColor.A > 0);
        Assert.Equal(SurfacePatternKind.HalftoneDots, button.Pattern);
        Assert.True(button.HasShadow);

        SurfaceStyle panel = StyleSurfaces.Create(StyleRecipeKind.Panel, StyleRole.NeutralDark, StyleState.Normal, theme);
        Assert.Equal(SurfaceShapeKind.RoundedBox, panel.Shape);
        Assert.Equal(1f, panel.RimFadeFraction);

        SurfaceStyle tab = StyleSurfaces.Create(StyleRecipeKind.Tab, StyleRole.Water, StyleState.Selected, theme);
        Assert.Equal(SurfaceShapeKind.ChamferedBox, tab.Shape);
        Assert.True(tab.Chamfer > 0);

        SurfaceStyle bar = StyleSurfaces.Create(StyleRecipeKind.BarBody, StyleRole.Wind, StyleState.Normal, theme);
        Assert.Equal(SurfaceShapeKind.SlantedBox, bar.Shape);
    }

    [Fact]
    public void BrowserCommandEncoder_EncodesLiveSurfaceWithExactStride()
    {
        var text = new TextLineService(new FixedMeasure());
        var encoder = new BrowserCommandEncoder(text, new DummyImages());
        SurfaceStyle style = KitSurfaces.StorybookButton(
            new DrawColor(1f, 0.85f, 0.35f), new DrawColor(0.95f, 0.6f, 0.15f), new DrawColor(0.1f, 0.08f, 0.12f));

        encoder.Encode([new SurfaceCommand(new DrawRect(10, 20, 180, 48), style)]);
        double[] ops = encoder.Ops.ToArray();
        Assert.Equal(58, ops.Length);
        Assert.Equal(BrowserCommandEncoder.Surface, ops[0]);
        Assert.Equal((double)SurfaceShapeKind.Pill, ops[5]);
        Assert.Equal((double)SurfacePatternKind.HalftoneDots, ops[42]);
    }

    [Fact]
    public void WindowsGraphicsDevice_RendersAllLiveSurfaceShapesAndPatternsOnWarp()
    {
        using var devices = new WindowsGraphicsDevice(software: true);
        using var text = new WindowsTextService();
        using var renderer = new WindowsCommandRenderer(devices, text);

        DrawCommand[] commands =
        [
            new SurfaceCommand(new DrawRect(10, 10, 140, 60), KitSurfaces.CraftedCard(KitThemes.Dark)),
            new SurfaceCommand(new DrawRect(160, 10, 140, 44), KitSurfaces.SoftTactileButton(KitThemes.Light, accent: true)),
            new SurfaceCommand(new DrawRect(10, 85, 140, 48), KitSurfaces.StorybookButton(
                new DrawColor(1f, 0.85f, 0.35f), new DrawColor(0.95f, 0.6f, 0.15f), new DrawColor(0.1f, 0.08f, 0.12f))),
            new SurfaceCommand(new DrawRect(160, 75, 140, 60), StyleSurfaces.Create(StyleRecipeKind.Tab, StyleRole.Water, StyleState.Selected, StyleTheme.Storybook)),
            new SurfaceCommand(new DrawRect(10, 145, 290, 28), StyleSurfaces.Create(StyleRecipeKind.BarBody, StyleRole.AccentGreen, StyleState.Normal, StyleTheme.Storybook) with
            {
                Pattern = SurfacePatternKind.MicroGrain,
                PatternColor = new DrawColor(1, 1, 1, 0.18f),
            }),
        ];

        byte[] rgba = renderer.RenderToRgba(commands, 320, 190);
        Assert.Equal(320 * 190 * 4, rgba.Length);
        Assert.Contains(rgba, b => b > 0);
    }

    [Fact]
    public void MetalQuadBuilder_EmitsShadowAndSurfaceQuadsForLiveSurface()
    {
        var images = new MetalImages(new FakeTextures());
        var builder = new MetalQuadBuilder(images, new TextLineService(new FixedMeasure()), new FakeInk());
        SurfaceStyle button = KitSurfaces.StorybookButton(
            new DrawColor(1f, 0.85f, 0.35f), new DrawColor(0.95f, 0.6f, 0.15f), new DrawColor(0.1f, 0.08f, 0.12f));

        builder.Build([new SurfaceCommand(new DrawRect(10, 10, 160, 44), button)], 200, 100, 2);
        Assert.True(builder.Quads.Length >= 4);
        Assert.Equal(MetalQuadKind.Shadow, builder.Quads[0].Kind);
        Assert.Contains(builder.Quads.ToArray(), q => q.Kind == MetalQuadKind.Fill && q.Shape.W > 0.5f);
        Assert.Contains(builder.Quads.ToArray(), q => q.Kind == MetalQuadKind.Ring);
    }

    private sealed class FixedMeasure : ITextRunMeasure
    {
        public float Width(TextStyle style, string text) => text.Length * style.Size * 0.5f;
        public (float Ascent, float Descent) Metrics(TextStyle style) => (style.Size * 0.8f, style.Size * 0.2f);
    }

    private sealed class DummyImages : IBrowserImageCache
    {
        public int Prepare(PixelImage image) => 1;
    }

    private sealed class FakeTextures : IMetalTextures
    {
        public int Create(int width, int height) => 1;
        public void Write(int texture, int x, int y, PixelImage image) { }
        public void Release(int texture) { }
    }

    private sealed class FakeInk : IMetalInk
    {
        public InkPicture Text(TextStyle style, string content, float scale, DrawColor color) =>
            new(new PixelImage(4, 4, new byte[64]), 0, 0, false);

        public InkPicture Path(PathOutline outline, float strokeWidth, PathFillRule fillRule) =>
            new(new PixelImage(4, 4, new byte[64]), 0, 0, false);
    }
}
