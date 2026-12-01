using ScratchGround;

namespace ScratchGround.Tests;

public class WordSelectionTests
{
    private static string Select(string text, int position)
    {
        (int start, int length) = WordSelection.WordAt(text, position);
        return text.Substring(start, length);
    }

    [Theory]
    [InlineData(0, "Hello")]
    [InlineData(4, "Hello")]
    [InlineData(6, "world")]
    [InlineData(10, "world")]
    public void SelectsALatinWord(int position, string expected)
    {
        Assert.Equal(expected, Select("Hello world", position));
    }

    [Fact]
    public void ASpaceBetweenWordsSelectsTheWhiteSpaceRun()
    {
        Assert.Equal("   ", Select("one   two", 4));
    }

    [Fact]
    public void PunctuationIsSelectedAsARunOfItsOwn()
    {
        Assert.Equal("...", Select("wait... what", 5));
        Assert.Equal("wait", Select("wait... what", 2));
    }

    [Fact]
    public void DigitsAndUnderscoresBelongToTheWord()
    {
        Assert.Equal("item_42", Select("add item_42 now", 8));
    }

    [Fact]
    public void AnApostropheBetweenLettersStaysInsideTheWord()
    {
        Assert.Equal("don't", Select("I don't know", 4));
        Assert.Equal("don’t", Select("I don’t know", 4));
    }

    [Fact]
    public void AnApostropheNotBetweenLettersDoesNotJoin()
    {
        Assert.Equal("dogs", Select("dogs' bones", 1));
    }

    [Fact]
    public void JapaneseIsSplitByScript()
    {
        const string text = "日本語のテキストとカタカナ";

        Assert.Equal("日本語", Select(text, 1));
        Assert.Equal("の", Select(text, 3));
        Assert.Equal("テキスト", Select(text, 5));
        Assert.Equal("と", Select(text, 8));
        Assert.Equal("カタカナ", Select(text, 10));
    }

    [Fact]
    public void TheProlongedSoundMarkStaysInAKatakanaWord()
    {
        Assert.Equal("コーヒー", Select("コーヒーと", 1));
    }

    [Fact]
    public void OtherScriptsFormWordsBySpaces()
    {
        Assert.Equal("Ελληνικά", Select("Ελληνικά, Кириллица", 3));
        Assert.Equal("Кириллица", Select("Ελληνικά, Кириллица", 14));
        Assert.Equal("مرحبا", Select("مرحبا بالعالم", 2));
    }

    [Fact]
    public void AnEmojiIsSelectedAloneIncludingItsSurrogatePair()
    {
        const string text = "go 🙂🎉 now";

        Assert.Equal("🙂", Select(text, 3));
        Assert.Equal("🙂", Select(text, 4)); // the second half of the pair
        Assert.Equal("🎉", Select(text, 5));
    }

    [Fact]
    public void AnEmojiSequenceWithAJoinerIsOneSelection()
    {
        const string family = "👨\u200D👩\u200D👧";

        Assert.Equal(family, Select("a " + family + " b", 2));
    }

    [Fact]
    public void AnEmojiWithASkinToneOrVariationSelectorIsOneSelection()
    {
        Assert.Equal("👍🏽", Select("ok 👍🏽 ok", 3));
        Assert.Equal("❤\uFE0F", Select("x ❤\uFE0F x", 2));
    }

    [Fact]
    public void AFlagIsOneSelection()
    {
        const string flag = "\U0001F1EF\U0001F1F5"; // two regional indicators

        Assert.Equal(flag, Select("a " + flag + " b", 2));
    }

    [Fact]
    public void ACombiningMarkStaysWithItsLetter()
    {
        const string word = "cafe\u0301"; // e + combining acute

        Assert.Equal(word, Select("a " + word + " b", 4));
        Assert.Equal(word, Select("a " + word + " b", 6)); // on the mark itself (index 6)
        Assert.Equal(" ", Select("a " + word + " b", 7)); // the space after the word
    }

    [Fact]
    public void PositionsOutsideTheTextAreClamped()
    {
        Assert.Equal("end", Select("the end", 99));
        Assert.Equal("the", Select("the end", -5));
    }

    [Fact]
    public void EmptyTextSelectsNothing()
    {
        Assert.Equal((0, 0), WordSelection.WordAt(string.Empty, 0));
    }

    [Fact]
    public void ALoneSurrogateDoesNotThrow()
    {
        string text = "ab\uD83Dcd";

        (int start, int length) = WordSelection.WordAt(text, 2);

        Assert.InRange(start, 0, text.Length);
        Assert.InRange(start + length, start, text.Length);
    }

    [Fact]
    public void TheSelectionAlwaysCoversThePositionOnWholeUnits()
    {
        const string text = "Add 日本語 and 🙂🎉 cafe\u0301 don't";

        for (int position = 0; position < text.Length; position++)
        {
            (int start, int length) = WordSelection.WordAt(text, position);

            Assert.True(start <= position && position < start + length, $"position {position}");
            Assert.False(start > 0 && char.IsLowSurrogate(text[start]), $"position {position} starts inside a pair");
        }
    }
}

public class ClickCounterTests
{
    private static ClickCounter Counter() => new(0.5, 2, 2);

    [Fact]
    public void RapidClicksCountUpToThree()
    {
        ClickCounter clicks = Counter();

        Assert.Equal(1, clicks.Register(10.0, 100, 50));
        Assert.Equal(2, clicks.Register(10.2, 100, 50));
        Assert.Equal(3, clicks.Register(10.4, 101, 51));
    }

    [Fact]
    public void AFourthQuickClickStartsAgainAtOne()
    {
        ClickCounter clicks = Counter();
        clicks.Register(0.0, 0, 0);
        clicks.Register(0.1, 0, 0);
        clicks.Register(0.2, 0, 0);

        Assert.Equal(1, clicks.Register(0.3, 0, 0));
        Assert.Equal(2, clicks.Register(0.4, 0, 0));
    }

    [Fact]
    public void ASlowClickStartsANewSequence()
    {
        ClickCounter clicks = Counter();
        clicks.Register(0.0, 0, 0);

        Assert.Equal(1, clicks.Register(0.6, 0, 0));
    }

    [Fact]
    public void TheIntervalIsMeasuredFromThePreviousClickNotTheFirst()
    {
        ClickCounter clicks = Counter();
        clicks.Register(0.0, 0, 0);
        clicks.Register(0.4, 0, 0);

        Assert.Equal(3, clicks.Register(0.8, 0, 0));
    }

    [Fact]
    public void AClickTooFarAwayStartsANewSequence()
    {
        ClickCounter clicks = Counter();
        clicks.Register(0.0, 100, 50);

        Assert.Equal(1, clicks.Register(0.1, 110, 50));
        Assert.Equal(1, clicks.Register(0.2, 110, 60));
    }

    [Fact]
    public void ResetForgetsTheSequence()
    {
        ClickCounter clicks = Counter();
        clicks.Register(0.0, 0, 0);

        clicks.Reset();

        Assert.Equal(1, clicks.Register(0.1, 0, 0));
    }
}
