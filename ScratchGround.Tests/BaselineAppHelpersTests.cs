using ScratchGround;

namespace ScratchGround.Tests;

public class BaselineAppHelpersTests
{
    [Fact]
    public void ANewBuilderHasNoAppearanceUntilOneIsSet()
    {
        var ui = new UiBuilder();
        Assert.False(ui.Appearance.IsKnown);
        Assert.False(ui.Appearance.IsDark);
        Assert.False(ui.Appearance.IsLight);

        ui.Appearance = UiAppearance.Dark;
        Assert.True(ui.Appearance.IsDark);
        ui.Reset();
        Assert.Equal(UiAppearance.Dark, ui.Appearance);
    }

    [Fact]
    public void TheHostSetsTheAppearanceAndDescribeCanOnlyReadIt()
    {
        var ui = new UiBuilder();
        ui.BeginHostPass(new UiViewport(800, 600), UiAppearance.Light);
        Assert.True(ui.Appearance.IsLight);
        Assert.Throws<InvalidOperationException>(() => ui.Appearance = UiAppearance.Dark);
        ui.EndHostPass();
        Assert.Throws<InvalidOperationException>(() => ui.Appearance = UiAppearance.Dark);
    }

    [Fact]
    public void AnUndefinedColourSchemeIsRefused()
    {
        var ui = new UiBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => ui.Appearance = new UiAppearance((UiColorScheme)7));
    }

    [Theory]
    [InlineData(UiKey.A, TextEditorKey.A)]
    [InlineData(UiKey.Left, TextEditorKey.Left)]
    [InlineData(UiKey.Delete, TextEditorKey.Delete)]
    [InlineData(UiKey.Backspace, TextEditorKey.Backspace)]
    public void EditorKeysMapByName(UiKey key, TextEditorKey expected)
    {
        Assert.True(TextEditorKeys.TryFrom(key, out TextEditorKey editorKey));
        Assert.Equal(expected, editorKey);
    }

    [Fact]
    public void KeysTheEditorDoesNotHandleAreRefused()
    {
        Assert.False(TextEditorKeys.TryFrom(UiKey.Tab, out TextEditorKey editorKey));
        Assert.Equal(default, editorKey);
    }

    [Fact]
    public void EveryWindowsKeyHasACoreKeyAndTheSameEditorKey()
    {
        foreach (WindowsUiKey key in Enum.GetValues<WindowsUiKey>())
        {
            UiKey core = key.ToUiKey();
            Assert.Equal(key.ToString(), core.ToString());
            Assert.Equal(TextEditorKeys.TryFrom(core, out TextEditorKey fromCore), key.TryGetEditorKey(out TextEditorKey fromWindows));
            Assert.Equal(fromCore, fromWindows);
        }
    }

    [Fact]
    public void WindowsInputBecomesCoreInputInDips()
    {
        UiInputEvent? converted = new WindowsUiInputEvent(
            WindowsUiInputKind.PointerDown, null, "root/save", null, 300, 150, 192, 1.5, Control: true,
            Button: WindowsUiPointerButton.Secondary).ToUiInputEvent();
        Assert.NotNull(converted);
        Assert.Equal(UiInputKind.PointerDown, converted.Value.Kind);
        Assert.Equal(150, converted.Value.X);
        Assert.Equal(75, converted.Value.Y);
        Assert.True(converted.Value.Control);
        Assert.Equal(UiPointerButton.Secondary, converted.Value.Button);
        Assert.Equal("root/save", converted.Value.ElementPath);

        Assert.Null(new WindowsUiInputEvent(WindowsUiInputKind.FilesDropped, null, null, null, 0, 0, 96, 0,
            Paths: ["C:\\a.txt"]).ToUiInputEvent());
    }

    private sealed class CharacterWidthMeasurer : ITextMeasurer
    {
        // Ten DIPs per text element, so widths are easy to reason about.
        public TextSize Measure(string text, TextStyle style) =>
            new(System.Globalization.StringInfo.ParseCombiningCharacters(text).Length * 10, 14);
    }

    private static readonly TextStyle Body = new("Segoe UI", 12);

    [Fact]
    public void TextThatFitsComesBackWhole()
    {
        Assert.Equal("Saved", TextFit.Ellipsize(new CharacterWidthMeasurer(), "Saved", Body, 50));
        Assert.Equal("two lines", TextFit.Ellipsize(new CharacterWidthMeasurer(), "two\nlines", Body, 200));
    }

    [Fact]
    public void LongTextIsCutWithAnEllipsisWithinTheWidth()
    {
        string cut = TextFit.Ellipsize(new CharacterWidthMeasurer(), "Build finished with warnings", Body, 80);
        Assert.Equal("Build f" + TextFit.Ellipsis, cut);
        Assert.True(new CharacterWidthMeasurer().Measure(cut, Body).Width <= 80);
    }

    [Fact]
    public void SpacesBeforeTheEllipsisAreDropped()
    {
        Assert.Equal("Build" + TextFit.Ellipsis, TextFit.Ellipsize(new CharacterWidthMeasurer(), "Build finished", Body, 70));
    }

    [Fact]
    public void AnEmojiIsNeverSplit()
    {
        string cut = TextFit.Ellipsize(new CharacterWidthMeasurer(), "ab\U0001F600\U0001F600cd", Body, 40);
        Assert.Equal("ab\U0001F600" + TextFit.Ellipsis, cut);
    }

    [Fact]
    public void NoRoomGivesTheEllipsisAloneOrNothing()
    {
        Assert.Equal(TextFit.Ellipsis, TextFit.Ellipsize(new CharacterWidthMeasurer(), "Anything", Body, 15));
        Assert.Equal(string.Empty, TextFit.Ellipsize(new CharacterWidthMeasurer(), "Anything", Body, 5));
        Assert.Equal(string.Empty, TextFit.Ellipsize(new CharacterWidthMeasurer(), "Anything", Body, 0));
    }
}
