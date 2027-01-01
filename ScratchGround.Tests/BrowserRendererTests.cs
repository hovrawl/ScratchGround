using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ScratchGround;

namespace ScratchGround.Tests;

/// <summary>
/// The browser host's two renderers replay the same op buffer, so their opcodes, and the event numbers the module
/// sends, must match the C# constants.
/// </summary>
public class BrowserRendererTests
{
    [Theory]
    [InlineData("scratchground.js")]
    [InlineData("scratchground-webgl.js")]
    public void BothRenderersUseTheEncodersOpcodes(string module)
    {
        Dictionary<string, double> js = Constants(module, "OP_");
        var expected = new Dictionary<string, double>
        {
            ["FILL_ROUND_RECT"] = BrowserCommandEncoder.FillRoundRect,
            ["ROUND_BORDER"] = BrowserCommandEncoder.RoundBorder,
            ["LINE"] = BrowserCommandEncoder.Line,
            ["ELLIPSE"] = BrowserCommandEncoder.Ellipse,
            ["PATH"] = BrowserCommandEncoder.Path,
            ["PUSH_CLIP"] = BrowserCommandEncoder.PushClip,
            ["POP_CLIP"] = BrowserCommandEncoder.PopClip,
            ["IMAGE"] = BrowserCommandEncoder.Image,
            ["TEXT"] = BrowserCommandEncoder.Text,
            ["FILL_RECT"] = BrowserCommandEncoder.FillRect,
            ["PUSH_TRANSFORM"] = BrowserCommandEncoder.PushTransform,
            ["POP_TRANSFORM"] = BrowserCommandEncoder.PopTransform,
            ["LINEAR_GRADIENT_RECT"] = BrowserCommandEncoder.LinearGradientRect,
            ["GRADIENT_BORDER"] = BrowserCommandEncoder.GradientBorder,
            ["BOX_SHADOW"] = BrowserCommandEncoder.BoxShadow,
            ["PUSH_ROUNDED_CLIP"] = BrowserCommandEncoder.PushRoundedClip,
            ["SURFACE"] = BrowserCommandEncoder.Surface
        };

        Assert.Equal(expected.OrderBy(pair => pair.Key), js.OrderBy(pair => pair.Key));
    }

    [Fact]
    public void TheModulesEventNumbersMatchTheHost()
    {
        Dictionary<string, double> js = Constants("scratchground.js", "EVENT_");
        Assert.Equal(BrowserEvents.Resize, js["RESIZE"]);
        Assert.Equal(BrowserEvents.Appearance, js["APPEARANCE"]);
        Assert.Equal(BrowserEvents.Redraw, js["REDRAW"]);
        Assert.False(BrowserEvents.HasArguments(BrowserEvents.Redraw));
    }

    [Fact]
    public void CanvasTwoDIsTheDefaultRenderer()
    {
        var options = new BrowserUiHostOptions("app");
        Assert.Equal(BrowserRenderer.Canvas2D, options.Renderer);
        Assert.Equal(BrowserRenderer.WebGL, (options with { Renderer = BrowserRenderer.WebGL }).Renderer);
    }

    private static Dictionary<string, double> Constants(string module, string prefix)
    {
        string source = File.ReadAllText(Path.Combine(RepositoryRoot(), "ScratchGround.Ui.Browser", "wwwroot", module));
        var constants = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(source, $@"\b{prefix}([A-Z_]+)\s*=\s*(\d+)"))
        {
            constants[match.Groups[1].Value] = double.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        return constants;
    }

    private static string RepositoryRoot([CallerFilePath] string path = "") =>
        Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
}
