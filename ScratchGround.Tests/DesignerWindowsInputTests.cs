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
