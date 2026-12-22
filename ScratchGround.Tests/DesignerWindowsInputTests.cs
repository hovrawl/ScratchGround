using ScratchGround.Designer;
using Xunit;

namespace ScratchGround.Tests;

/// <summary>
/// Lets the Designer tests keep sending Windows input: the desktop Designer converts it to the core's
/// <see cref="UiInputEvent"/> before the shared engine sees it, so these go through the same conversion.
/// </summary>
internal static class DesignerWindowsInputExtensions
{
    internal static bool HandleInput(this DesignerScene scene, WindowsUiInputEvent input) =>
        DesignerInput.FromWindows(input) is { } coreInput && scene.HandleInput(coreInput);
}

public sealed class DesignerWindowsInputTests
{
    [Fact]
    public void EveryWindowsKeyHasACoreKeyOfTheSameName()
    {
        foreach (WindowsUiKey key in Enum.GetValues<WindowsUiKey>())
        {
            UiInputEvent? converted = DesignerInput.FromWindows(new WindowsUiInputEvent(
                WindowsUiInputKind.KeyDown, null, null, key, 0, 0, 96, 0));
            Assert.Equal(key.ToString(), converted!.Value.Key.ToString());
        }
    }

    [Fact]
    public void PositionsBecomeDipsAndCharactersBecomeText()
    {
        UiInputEvent pointer = DesignerInput.FromWindows(new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, null, "a", null, 300, 150, 144, 1.5, Shift: true,
            Button: WindowsUiPointerButton.Secondary))!.Value;
        Assert.Equal(UiInputKind.PointerDown, pointer.Kind);
        Assert.Equal(200f, pointer.X, 3);
        Assert.Equal(100f, pointer.Y, 3);
        Assert.Equal(UiPointerButton.Secondary, pointer.Button);
        Assert.True(pointer.Shift);

        UiInputEvent typed = DesignerInput.FromWindows(new WindowsUiInputEvent(
            WindowsUiInputKind.Character, null, null, null, 0, 0, 96, 2, Character: 'q'))!.Value;
        Assert.Equal(UiInputKind.Text, typed.Kind);
        Assert.Equal("q", typed.Text);

        Assert.Null(DesignerInput.FromWindows(new WindowsUiInputEvent(
            WindowsUiInputKind.FilesDropped, null, null, null, 0, 0, 96, 3, Paths: ["x"])));
    }

    [Theory]
    [InlineData(96u)]
    [InlineData(120u)]
    [InlineData(144u)]
    [InlineData(168u)]
    [InlineData(192u)]
    public void ADipDeltaComesBackAsTheExactPixelDelta(uint dpi)
    {
        for (int from = -40; from <= 40; from += 7)
        {
            for (int to = -40; to <= 40; to += 3)
            {
                float delta = DesignerInput.ToDips(to, dpi) - DesignerInput.ToDips(from, dpi);
                Assert.Equal(to - from, DesignerInput.ToPixels(delta, dpi));
            }
        }
    }
}

public sealed class DesignerShellOptionsTests
{
    [Fact]
    public void AShellWithNoWindowLeavesOutTheWindowButtons()
    {
        var measurer = new StubMeasurer();
        using var layout = new UiLayout(measurer);
        using var desktop = new DesignerScene();
        using var browser = new DesignerScene(windowControls: false);

        static IEnumerable<string?> Actions(ElementFrame frame) =>
            frame.Elements.Select(element => element.Options.Interaction?.Action);

        ElementFrame withButtons = layout.Arrange(desktop.Describe(false, measurer), 1280, 780);
        ElementFrame without = layout.Arrange(browser.Describe(true, measurer), 1280, 780);
        Assert.Contains("close", Actions(withButtons));
        Assert.DoesNotContain("close", Actions(without));
        Assert.DoesNotContain("minimize", Actions(without));
        Assert.DoesNotContain("maximize", Actions(without));
        Assert.Contains("file-save", Actions(without));
    }

    [Fact]
    public void AShellCanMarkARestoredSceneUnsavedAndShowItsOwnStatus()
    {
        using var scene = new DesignerScene();
        Assert.False(scene.IsDirty);
        scene.MarkUnsaved();
        scene.ShowStatus("Restored.");
        Assert.True(scene.IsDirty);
        Assert.Equal("Restored.", scene.StatusMessage);
    }

    private sealed class StubMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape) => Measure(text, style);
    }
}
