using ScratchGround.Emoter.Windows;

namespace ScratchGround.Tests.Emoter;

public sealed class EmojiInjectorSequenceTests
{
    [Theory]
    [InlineData("☀")]      // Single BMP code unit
    [InlineData("🔥")]     // Surrogate pair (2 UTF-16 code units)
    [InlineData("👨‍💻")]  // ZWJ sequence (multiple code units + U+200D)
    [InlineData("🇬🇧")]   // Regional indicator flag (4 UTF-16 code units)
    public void BuildUnicodeInputs_EmitsPairedUnicodeDownUpForEveryUtf16CodeUnit(string emoji)
    {
        UnicodeInputStep[] steps = EmojiInjector.DescribeUnicodeInputs(emoji);

        Assert.Equal(emoji.Length * 2, steps.Length);
        for (int i = 0; i < emoji.Length; i++)
        {
            UnicodeInputStep down = steps[i * 2];
            UnicodeInputStep up = steps[i * 2 + 1];

            Assert.Equal((ushort)emoji[i], down.ScanCode);
            Assert.False(down.IsKeyUp);
            Assert.True(down.IsUnicode);
            Assert.Equal(EmojiShortcutHook.InjectedMarker, down.ExtraInfo);

            Assert.Equal((ushort)emoji[i], up.ScanCode);
            Assert.True(up.IsKeyUp);
            Assert.True(up.IsUnicode);
            Assert.Equal(EmojiShortcutHook.InjectedMarker, up.ExtraInfo);
        }
    }

    [Fact]
    public void BuildPasteInputs_EmitsCtrlDownVDownVUpCtrlUpWithInjectedMarker()
    {
        PasteInputStep[] steps = EmojiInjector.DescribePasteInputs();

        Assert.Equal(4, steps.Length);
        Assert.Equal((ushort)0x11, steps[0].VirtualKey); // VK_CONTROL
        Assert.False(steps[0].IsKeyUp);
        Assert.Equal(EmojiShortcutHook.InjectedMarker, steps[0].ExtraInfo);

        Assert.Equal((ushort)'V', steps[1].VirtualKey);
        Assert.False(steps[1].IsKeyUp);
        Assert.Equal(EmojiShortcutHook.InjectedMarker, steps[1].ExtraInfo);

        Assert.Equal((ushort)'V', steps[2].VirtualKey);
        Assert.True(steps[2].IsKeyUp);
        Assert.Equal(EmojiShortcutHook.InjectedMarker, steps[2].ExtraInfo);

        Assert.Equal((ushort)0x11, steps[3].VirtualKey); // VK_CONTROL
        Assert.True(steps[3].IsKeyUp);
        Assert.Equal(EmojiShortcutHook.InjectedMarker, steps[3].ExtraInfo);
    }

    [Fact]
    public void TryInsert_WhenTargetWindowIsInvalid_FallsBackToClipboard()
    {
        FakeClipboard clipboard = new();

        EmojiInsertOutcome outcome = EmojiInjector.TryInsert(0, "🔥", clipboard);

        Assert.Equal(EmojiInsertOutcome.CopiedFallback, outcome);
        Assert.Equal("🔥", clipboard.WrittenText);
    }

    private sealed class FakeClipboard : ITextClipboard
    {
        public string? WrittenText { get; private set; }

        public string? ReadText() => WrittenText;

        public bool TryWriteText(string text)
        {
            WrittenText = text;
            return true;
        }
    }
}
