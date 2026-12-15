using ScratchGround;
using ScratchGround.Browser.Starling;
using ScratchGround.Browser.Starling.Engine;
using Starling.Common.Image;
using Starling.Common.Text;
using Starling.Css.Values;
using Starling.Layout;
using Starling.Layout.Text;
using Starling.Paint.DisplayList;

namespace ScratchGround.Tests.Browser;

public sealed class StarlingDisplayListTranslatorTests
{
    [Fact]
    public void Translate_MapsCoreDisplayItemsAndAppliesScrollOffset()
    {
        var list = new DisplayList();
        list.Add(new FillRect(new Rect(10, 120, 200, 40), new CssColor(255, 0, 0, 255), FillRectPixelAlignment.Preserve));
        list.Add(new FillRoundedRect(new Rect(20, 170, 100, 30), CornerRadii.Uniform(6, 6, 6, 6), new CssColor(0, 128, 255, 255)));
        list.Add(new StrokeRect(new Rect(20, 170, 100, 30), new CssColor(0, 0, 0, 255), 2.0));
        list.Add(new DrawText
        {
            Text = "Hello GPU",
            X = 24,
            BaselineY = 190,
            FontSize = 16,
            Color = new CssColor(17, 17, 17, 255),
            Font = new FontSpec(["sans-serif"], new FontSelection(700f, 100f, FontStyleRequest.Normal), Variations: [])
        });
        list.Add(new DrawTextDecoration
        {
            X = 24,
            Width = 70,
            BaselineY = 190,
            FontSize = 16,
            Color = new CssColor(0, 0, 238, 255),
            Lines = TextDecorationLines.Underline,
            Style = TextDecorationStyleKind.Solid,
            Thickness = 1.5,
            UnderlineOffset = 0,
            Font = new FontSpec(["sans-serif"], FontSelection.Default, Variations: [])
        });
        list.Add(new StrokeSegments(0, 110, 5, 115, 10, 105, new CssColor(0, 0, 0, 255), 1.5));

        var translator = new StarlingDisplayListTranslator();
        IReadOnlyList<DrawCommand> commands = translator.Translate(list, viewportWidth: 800, viewportHeight: 600, scrollX: 0, scrollY: 100);

        // First command is the white canvas backdrop.
        Assert.IsType<RoundedRectangleCommand>(commands[0]);
        Assert.Contains(commands, c => c is RoundedRectangleCommand r && Math.Abs(r.Bounds.Y - 20f) < 0.01f && r.Color.R > 0.99f);
        Assert.Contains(commands, c => c is RoundedRectangleCommand r && Math.Abs(r.Radius - 6f) < 0.01f);
        Assert.Contains(commands, c => c is RoundedBorderCommand b && Math.Abs(b.Width - 2f) < 0.01f);
        Assert.Contains(commands, c => c is TextBoxCommand t && t.Text == "Hello GPU" && t.Style.Family == "Segoe UI" && t.Style.Weight == 700);
        Assert.Equal(3, commands.OfType<LineSegmentCommand>().Count()); // 1 underline + 2 stroke segments
    }

    [Fact]
    public void Translate_AppliesTransformAndOpacityAndCullsOffscreenItems()
    {
        var list = new DisplayList();
        list.Add(new PushTransform(new Matrix2D(1, 0, 0, 1, 50, 25)));
        list.Add(new PushFilter(new Rect(0, 0, 100, 100), [new FilterFunction(FilterFunctionKind.Opacity, 0.5)]));
        list.Add(new FillRect(new Rect(0, 0, 40, 20), new CssColor(255, 255, 255, 255), FillRectPixelAlignment.Preserve));
        list.Add(PopFilter.Instance);
        list.Add(PopTransform.Instance);
        // Far below the viewport — should be culled.
        list.Add(new FillRect(new Rect(0, 5000, 100, 50), new CssColor(0, 255, 0, 255), FillRectPixelAlignment.Preserve));

        var translator = new StarlingDisplayListTranslator();
        IReadOnlyList<DrawCommand> commands = translator.Translate(list, viewportWidth: 400, viewportHeight: 300, scrollX: 0, scrollY: 0);

        RoundedRectangleCommand[] rects = commands.OfType<RoundedRectangleCommand>().ToArray();
        // Canvas backdrop + 1 visible transformed rect (offscreen rect culled).
        Assert.Equal(2, rects.Length);
        Assert.Equal(50f, rects[1].Bounds.X, 2);
        Assert.Equal(25f, rects[1].Bounds.Y, 2);
        Assert.Equal(0.5f, rects[1].Color.A, 2);
    }

    [Fact]
    public void Translate_CachesDecodedImageConversionAndBalancesClips()
    {
        byte[] rgba = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255];
        using DecodedImage img = DecodedImage.FromBuffer(2, 2, rgba);

        var list = new DisplayList();
        list.Add(new PushClip(new Rect(0, 0, 200, 200)));
        list.Add(new DrawImage(new Rect(10, 10, 20, 20), img));
        // Intentionally omit PopClip to verify translator closes dangling clips safely.

        var translator = new StarlingDisplayListTranslator();
        IReadOnlyList<DrawCommand> first = translator.Translate(list, 400, 300, 0, 0);
        IReadOnlyList<DrawCommand> second = translator.Translate(list, 400, 300, 0, 0);

        Assert.Single(first.OfType<PushClipCommand>());
        Assert.Single(first.OfType<PopClipCommand>());

        ImageCommand firstImg = Assert.Single(first.OfType<ImageCommand>());
        ImageCommand secondImg = Assert.Single(second.OfType<ImageCommand>());
        Assert.Same(firstImg.Image, secondImg.Image);
    }

    [Theory]
    [InlineData("monospace", "Consolas")]
    [InlineData("serif", "Georgia")]
    [InlineData("system-ui", "Segoe UI")]
    [InlineData("Fira Code", "Fira Code")]
    public void ResolveFontFamily_MapsCssGenericsToWindowsFonts(string cssFamily, string expected)
    {
        Assert.Equal(expected, StarlingDisplayListTranslator.ResolveFontFamily([cssFamily]));
    }

    [Fact]
    public void TranslateDrawCommand_OffsetsBoundsAndLineCoordinates()
    {
        var rect = new RoundedRectangleCommand(new DrawRect(10, 20, 30, 40), 4, new DrawColor(1, 0, 0));
        var movedRect = Assert.IsType<RoundedRectangleCommand>(BrowserScene.TranslateDrawCommand(rect, 50, 100));
        Assert.Equal(new DrawRect(60, 120, 30, 40), movedRect.Bounds);

        var line = new LineSegmentCommand(1, 2, 3, 4, 2, new DrawColor(0, 1, 0));
        var movedLine = Assert.IsType<LineSegmentCommand>(BrowserScene.TranslateDrawCommand(line, 10, 20));
        Assert.Equal(11, movedLine.StartX);
        Assert.Equal(22, movedLine.StartY);
        Assert.Equal(13, movedLine.EndX);
        Assert.Equal(24, movedLine.EndY);
    }
}
