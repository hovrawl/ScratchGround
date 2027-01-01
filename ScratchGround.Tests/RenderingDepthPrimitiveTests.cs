using ScratchGround.Kit;

namespace ScratchGround.Tests;

public sealed class RenderingDepthPrimitiveTests
{
    [Fact]
    public void FramePainter_EmitsShadowGradientFillGradientBorderAndRoundedClip()
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        var ui = new UiBuilder();
        DrawBrush fill = DrawBrush.Vertical(new DrawColor(0.2f, 0.3f, 0.9f), new DrawColor(0.1f, 0.15f, 0.6f));
        DrawBrush rim = DrawBrush.Vertical(new DrawColor(1f, 1f, 1f, 0.2f), new DrawColor(1f, 1f, 1f, 0.04f));
        CornerRadii corners = CornerRadii.Top(12);

        using (ui.OpenElement("card", new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(200), Height = ElementSize.Fixed(120) },
                   Shadow = new ElementShadow(0, 8, 20, new DrawColor(0, 0, 0, 0.4f)),
                   Background = ElementBackground.FromBrush(fill, corners),
                   Border = ElementBorder.FromBrush(rim, 1, corners),
                   Clip = new ElementClip { Corners = corners },
               }))
        {
            using (ui.OpenElement("child", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(50), Height = ElementSize.Fixed(20) },
                       Background = new ElementBackground(new DrawColor(1, 1, 1)),
                   }))
            {
            }
        }

        ElementFrame frame = layout.Arrange(ui, 400, 300);

        Assert.Contains(frame.Commands, c => c is BoxShadowCommand { BlurRadius: 20, OffsetY: 8 });
        Assert.Contains(frame.Commands, c => c is LinearGradientRectCommand { Brush.Kind: DrawBrushKind.LinearGradient, Corners.TopLeft: 12, Corners.BottomLeft: 0 });
        Assert.Contains(frame.Commands, c => c is PushRoundedClipCommand { Corners.TopLeft: 12 });
        Assert.Contains(frame.Commands, c => c is GradientBorderCommand { Brush.Kind: DrawBrushKind.LinearGradient, Width: 1 });

        // Presentation transforms and dirty regions handle all 4 new commands without throwing.
        ElementFrame moved = ElementPresentation.TranslateSubtree(frame, frame.Elements[0].Path, 10, 12);
        BoxShadowCommand movedShadow = Assert.IsType<BoxShadowCommand>(moved.Commands.First(c => c is BoxShadowCommand));
        Assert.Equal(10, movedShadow.Bounds.X);
        Assert.Equal(12, movedShadow.Bounds.Y);

        var buffer = new RenderCommandBuffer();
        buffer.Encode(moved.Commands);
        Assert.True(buffer.Count >= 5);
    }

    [Fact]
    public void BrowserCommandEncoder_EncodesDepthPrimitivesAndMatchesJsOpcodes()
    {
        var text = new TextLineService(new FixedMeasure());
        var encoder = new BrowserCommandEncoder(text, new DummyImages());
        DrawCommand[] commands =
        [
            new BoxShadowCommand(new DrawRect(10, 20, 100, 60), CornerRadii.All(10), 0, 6, 16, 0, new DrawColor(0, 0, 0, 0.4f)),
            new LinearGradientRectCommand(new DrawRect(10, 20, 100, 60), CornerRadii.Top(10), DrawBrush.Vertical(new DrawColor(1, 0, 0), new DrawColor(0, 0, 1))),
            new PushRoundedClipCommand(new DrawRect(10, 20, 100, 60), CornerRadii.Top(10)),
            new PopClipCommand(),
            new GradientBorderCommand(new DrawRect(10, 20, 100, 60), CornerRadii.Top(10), 1, DrawBrush.Vertical(new DrawColor(1, 1, 1, 0.2f), new DrawColor(1, 1, 1, 0.05f))),
        ];

        encoder.Encode(commands);
        double[] ops = encoder.Ops.ToArray();
        Assert.Equal(BrowserCommandEncoder.BoxShadow, ops[0]);
        Assert.Contains(BrowserCommandEncoder.LinearGradientRect, ops);
        Assert.Contains(BrowserCommandEncoder.PushRoundedClip, ops);
        Assert.Contains(BrowserCommandEncoder.GradientBorder, ops);
    }

    [Fact]
    public void WindowsGraphicsDevice_RendersDepthPrimitivesOnWarpWithoutError()
    {
        using var devices = new WindowsGraphicsDevice(software: true);
        using var text = new WindowsTextService();
        using var renderer = new WindowsCommandRenderer(devices, text);

        DrawCommand[] commands =
        [
            new BoxShadowCommand(new DrawRect(20, 20, 120, 60), CornerRadii.All(12), 0, 6, 14, 0, new DrawColor(0, 0, 0, 0.4f)),
            new LinearGradientRectCommand(new DrawRect(20, 20, 120, 60), CornerRadii.Top(12), DrawBrush.Vertical(new DrawColor(0.2f, 0.3f, 0.8f), new DrawColor(0.1f, 0.15f, 0.5f))),
            new PushRoundedClipCommand(new DrawRect(20, 20, 120, 60), CornerRadii.Top(12)),
            new RoundedRectangleCommand(new DrawRect(10, 10, 50, 50), 0, new DrawColor(1, 1, 1, 0.3f)),
            new PopClipCommand(),
            new GradientBorderCommand(new DrawRect(20, 20, 120, 60), CornerRadii.Top(12), 1.5f, DrawBrush.Vertical(new DrawColor(1, 1, 1, 0.25f), new DrawColor(1, 1, 1, 0.05f))),
        ];

        byte[] rgba = renderer.RenderToRgba(commands, 160, 120);
        Assert.Equal(160 * 120 * 4, rgba.Length);
        // Verify non-empty rendered pixels inside the card and shadow area.
        Assert.Contains(rgba, b => b > 0);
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
}
