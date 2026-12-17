extern alias ScratchUi;

using ScratchGround;
using ScratchUi::Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround.Tests;

public sealed class WindowsUiKeysTests
{
    [Fact]
    public void EveryKeyHasAVirtualKeyThatReadsBackAsIt()
    {
        foreach (WindowsUiKey key in Enum.GetValues<WindowsUiKey>())
        {
            Assert.Equal(key, WindowsUiKeys.FromVirtualKey((nuint)WindowsUiKeys.ToVirtualKey(key)));
        }
    }

    [Theory]
    [InlineData((int)VIRTUAL_KEY.VK_F1, WindowsUiKey.F1)]
    [InlineData((int)VIRTUAL_KEY.VK_F12, WindowsUiKey.F12)]
    [InlineData((int)VIRTUAL_KEY.VK_F24, WindowsUiKey.F24)]
    [InlineData((int)VIRTUAL_KEY.VK_S, WindowsUiKey.S)]
    [InlineData((int)VIRTUAL_KEY.VK_NUMPAD7, WindowsUiKey.D7)]
    [InlineData((int)VIRTUAL_KEY.VK_ADD, WindowsUiKey.OemPlus)]
    [InlineData((int)VIRTUAL_KEY.VK_CONTROL, WindowsUiKey.Control)]
    [InlineData((int)VIRTUAL_KEY.VK_RCONTROL, WindowsUiKey.Control)]
    [InlineData((int)VIRTUAL_KEY.VK_MENU, WindowsUiKey.Alt)]
    [InlineData((int)VIRTUAL_KEY.VK_OEM_1, WindowsUiKey.OemSemicolon)]
    [InlineData((int)VIRTUAL_KEY.VK_INSERT, WindowsUiKey.Insert)]
    public void ReadsKeyMessages(int virtualKey, WindowsUiKey key) =>
        Assert.Equal(key, WindowsUiKeys.FromVirtualKey((nuint)virtualKey));

    [Fact]
    public void LeavesKeysWithNoNameToWindows()
    {
        Assert.Null(WindowsUiKeys.FromVirtualKey((nuint)VIRTUAL_KEY.VK_VOLUME_UP));
        Assert.Null(WindowsUiKeys.FromVirtualKey((nuint)VIRTUAL_KEY.VK_PROCESSKEY));
        Assert.Null(WindowsUiKeys.FromVirtualKey(0x1_0000));
    }

    [Fact]
    public void KeepsTheNumbersOfTheKeysThatCameFirst()
    {
        // Apps may store or switch on these; keys added later go after D9.
        Assert.Equal(0, (int)WindowsUiKey.Tab);
        Assert.Equal(30, (int)WindowsUiKey.F5);
        Assert.Equal(42, (int)WindowsUiKey.D9);
    }

    [Theory]
    [InlineData('\u0013', true, false, true)]   // Ctrl+S
    [InlineData('\u007f', true, false, true)]   // Ctrl+Backspace
    [InlineData('\n', true, false, true)]       // Ctrl+Enter
    [InlineData('\r', false, false, false)]     // Enter, which a multi-line editor types
    [InlineData('\t', false, false, false)]     // Tab
    [InlineData('s', true, false, false)]
    [InlineData('\u0013', true, true, false)]   // Ctrl+Alt is AltGr on many layouts
    [InlineData('@', true, true, false)]
    public void DropsOnlyTheControlCharactersOfCtrlShortcuts(char character, bool control, bool alt, bool dropped) =>
        Assert.Equal(dropped, WindowsUiKeys.IsShortcutCharacter(character, control, alt));
}
