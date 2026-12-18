using ScratchGround;

namespace ScratchGround.Tests;

public class WordDeletionTests
{
    [Theory]
    [InlineData("one two three", 13, "one two ")]
    [InlineData("one two three", 8, "one three")]
    [InlineData("one two three", 4, "two three")]
    [InlineData("one two  ", 9, "one ")]
    [InlineData("wait... what", 7, "wait what")]
    [InlineData("one", 0, "one")]
    public void BackwardDeletesToThePreviousWordStop(string text, int caret, string expected)
    {
        var buffer = new TextBuffer(text, true);
        buffer.MoveTo(caret, false);

        bool changed = buffer.DeleteWord(forward: false);

        Assert.Equal(expected, buffer.Text);
        Assert.Equal(text != expected, changed);
        Assert.False(buffer.Selection.HasSelection);
    }

    [Theory]
    [InlineData("one two three", 0, "two three")]
    [InlineData("one two three", 4, "one three")]
    [InlineData("one two three", 2, "ontwo three")]
    [InlineData("one", 3, "one")]
    public void ForwardDeletesToTheNextWordStop(string text, int caret, string expected)
    {
        var buffer = new TextBuffer(text, true);
        buffer.MoveTo(caret, false);

        buffer.DeleteWord(forward: true);

        Assert.Equal(expected, buffer.Text);
        Assert.Equal(caret, buffer.Selection.Caret);
    }

    [Fact]
    public void SelectionIsDeletedInsteadOfAWord()
    {
        var buffer = new TextBuffer("one two three", true);
        buffer.MoveTo(4, false);
        buffer.MoveTo(7, true);

        Assert.True(buffer.DeleteWord(forward: false));

        Assert.Equal("one  three", buffer.Text);
        Assert.Equal(4, buffer.Selection.Caret);
    }

    [Fact]
    public void WordDeletionCanBeUndone()
    {
        var buffer = new TextBuffer("one two", true);
        buffer.MoveTo(7, false);

        Assert.True(buffer.DeleteWord(forward: false));
        Assert.Equal("one ", buffer.Text);
        Assert.True(buffer.Undo());
        Assert.Equal("one two", buffer.Text);
    }
}
