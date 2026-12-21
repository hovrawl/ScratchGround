using ScratchGround;

namespace ScratchGround.Web.Scenes;

/// <summary>
/// Everything the demo scene shows, kept by the app. <see cref="DemoCanvas"/> changes it from input;
/// <see cref="DemoScene.Describe"/> only reads it, so tests can describe the scene at any size without a browser.
/// </summary>
public sealed class DemoState
{
    /// <param name="runtime">The runtime the intro names, such as ".NET's WebAssembly runtime".</param>
    public DemoState(string runtime)
    {
        Runtime = runtime;
        Editors = new Dictionary<string, TextEditor>(StringComparer.Ordinal)
        {
            ["name"] = new("Type here, then try Ctrl+A, Ctrl+C and Ctrl+V", DemoScene.Body),
            ["notes"] = new(
                "A multi-line editor. It wraps to its width and scrolls with the wheel once the text is taller " +
                "than the box.\n\nEverything you see is drawn by ScratchGround on one canvas: the browser only " +
                "places strings and shapes that the C# side laid out.", DemoScene.Body, multiLine: true)
        };
    }

    /// <summary>The runtime the intro names.</summary>
    public string Runtime { get; }

    /// <summary>The two text editors, by element id.</summary>
    public IReadOnlyDictionary<string, TextEditor> Editors { get; }

    /// <summary>The scrolling page: the root element is its viewport.</summary>
    public ScrollArea Page { get; } = new(ElementAddress.Root("root"));

    /// <summary>The image the scene draws.</summary>
    public PixelImage Gradient { get; } = DemoScene.MakeGradient(96, 96);

    /// <summary>
    /// The width the scene is laid out at, in logical units. The canvas sets it from its own size before each
    /// description; the scene stacks its art when there isn't room for it side by side.
    /// </summary>
    public float ViewportWidth { get; set; } = 1280;

    /// <summary>The path of the element under the pointer, if any.</summary>
    public string? Hovered { get; set; }

    /// <summary>How many times the counter button was pressed.</summary>
    public int Clicks { get; set; }

    /// <summary>The picked swatch.</summary>
    public int Picked { get; set; } = 4;

    /// <summary>Whether the shapes animate.</summary>
    public bool Animating { get; set; }

    /// <summary>The animation's time, in seconds.</summary>
    public double Phase { get; set; }

    /// <summary>The last input, as the status line shows it.</summary>
    public string LastInput { get; set; } = "Nothing yet";
}
