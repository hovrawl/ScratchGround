using System.Text.RegularExpressions;
using ScratchGround;

namespace ScratchGround.Tests;

public sealed class TextEditorAtomTests
{
    private static readonly TextStyle Style = new("Test", 16);
    private static readonly DrawColor PillBackground = new(0.2f, 0.3f, 0.5f);

    // "[...]" spans are atoms in these tests.
    private static TextRuns? Brackets(string text) => TextRuns.Create(text.Length,
        Regex.Matches(text, @"\[[^\]]*\]").Select(match =>
            new TextRun(match.Index, match.Length, Background: PillBackground)));

    private static (TextEditor Editor, FixedLayout Layout) Create(string text)
    {
        var layout = new FixedLayout();
        var editor = new TextEditor(text, Style, multiLine: true) { Atoms = Brackets };
        editor.SetBounds(new(0, 0, 400, 80), layout);
        editor.SetFocused(true);
        return (editor, layout);
    }

    [Fact]
    public void ArrowKeysSkipOverAnAtom()
    {
        (TextEditor editor, FixedLayout layout) = Create("a[pill]b");
        editor.Select(1, 0);

        editor.KeyDown(TextEditorKey.Right, control: false, shift: false, layout);
        Assert.Equal(7, editor.CaretIndex);

        editor.KeyDown(TextEditorKey.Left, control: false, shift: false, layout);
        Assert.Equal(1, editor.CaretIndex);
    }

    [Fact]
    public void BackspaceAndDeleteRemoveAWholeAtom()
    {
        (TextEditor editor, FixedLayout layout) = Create("a[pill]b[two]");
        editor.Select(7, 0);
        Assert.True(editor.KeyDown(TextEditorKey.Backspace, control: false, shift: false, layout));
        Assert.Equal("ab[two]", editor.Text);
        Assert.Equal(1, editor.CaretIndex);

        editor.Select(2, 0);
        Assert.True(editor.KeyDown(TextEditorKey.Delete, control: false, shift: false, layout));
        Assert.Equal("ab", editor.Text);

        Assert.True(editor.KeyDown(TextEditorKey.Z, control: true, shift: false, layout));
        Assert.Equal("ab[two]", editor.Text);
    }

    [Fact]
    public void ControlBackspaceRemovesTheAtomBeforeTheCaret()
    {
        (TextEditor editor, FixedLayout layout) = Create("keep [two words]");
        editor.Select(16, 0);
        Assert.True(editor.KeyDown(TextEditorKey.Backspace, control: true, shift: false, layout));
        Assert.Equal("keep ", editor.Text);
    }

    [Fact]
    public void ASelectionThatCutsAnAtomGrowsToCoverIt()
    {
        (TextEditor editor, FixedLayout layout) = Create("ab[pill]cd");
        editor.Select(1, 3);
        Assert.Equal(1, editor.SelectionStart);
        Assert.Equal(7, editor.SelectionLength);

        editor.Select(8, 0);
        editor.KeyDown(TextEditorKey.Left, control: false, shift: true, layout);
        Assert.Equal(2, editor.SelectionStart);
        Assert.Equal(6, editor.SelectionLength);
        Assert.Equal(2, editor.CaretIndex);
    }

    [Fact]
    public void ACaretPlacedInsideAnAtomMovesToTheNearerEdge()
    {
        (TextEditor editor, _) = Create("a[pill]b");
        editor.Select(2, 0);
        Assert.Equal(1, editor.CaretIndex);
        editor.Select(6, 0);
        Assert.Equal(7, editor.CaretIndex);
    }

    [Fact]
    public void TypingOverASelectedAtomReplacesItWhole()
    {
        (TextEditor editor, FixedLayout layout) = Create("a[pill]b");
        editor.Select(3, 1);
        Assert.True(editor.Character('x', layout));
        Assert.Equal("axb", editor.Text);
    }

    [Fact]
    public void PasteTransformRewritesTheClipboardText()
    {
        (TextEditor editor, FixedLayout layout) = Create("a");
        editor.Select(1, 0);
        editor.PasteTransform = text => text.Length > 3 ? "[long]" : text;
        var clipboard = new Clipboard("pasted text");

        Assert.True(editor.KeyDown(TextEditorKey.V, control: true, shift: false, layout, clipboard));
        Assert.Equal("a[long]", editor.Text);
        Assert.Equal(7, editor.CaretIndex);

        editor.PasteTransform = _ => string.Empty;
        Assert.True(editor.KeyDown(TextEditorKey.V, control: true, shift: false, layout, clipboard));
        Assert.Equal("a[long]", editor.Text);
    }

    [Fact]
    public void InsertAddsTextAtTheCaretAsOneUndoableEdit()
    {
        (TextEditor editor, FixedLayout layout) = Create("ab");
        editor.Select(1, 0);
        Assert.True(editor.Insert("[note]", layout));
        Assert.Equal("a[note]b", editor.Text);
        Assert.Equal(7, editor.CaretIndex);

        editor.Select(1, 6);
        Assert.True(editor.Insert(string.Empty, layout));
        Assert.Equal("ab", editor.Text);
        Assert.False(editor.Insert(string.Empty, layout));

        Assert.True(editor.KeyDown(TextEditorKey.Z, control: true, shift: false, layout));
        Assert.Equal("a[note]b", editor.Text);
    }

    [Fact]
    public void SnapshotCarriesTheAtomRuns()
    {
        (TextEditor editor, FixedLayout layout) = Create("a[pill]");
        TextRuns? runs = editor.Snapshot(true).Runs;
        Assert.NotNull(runs);
        Assert.Equal(new TextRun(1, 6, Background: PillBackground), Assert.Single(runs.Runs));

        editor.Atoms = null;
        Assert.Null(editor.Snapshot(true).Runs);
        Assert.Null(new TextEditor("x", Style).Snapshot(true).Runs);
    }

    [Fact]
    public void AtomsThatChangeLayoutAreRefused()
    {
        var editor = new TextEditor("bold", Style)
        {
            Atoms = text => TextRuns.Create(text.Length, [new TextRun(0, 4, Weight: 700)])
        };
        Assert.Throws<InvalidOperationException>(() => editor.Snapshot(true));
    }

    private sealed class Clipboard(string text) : ITextClipboard
    {
        public string? ReadText() => text;
        public bool TryWriteText(string value) => true;
    }

    private sealed class FixedLayout : ITextEditorLayout
    {
        private const float Width = 8;
        private const float Row = 16;

        public TextSize Measure(string text, TextStyle style) => new(text.Length * Width, Row);
        public TextSize Measure(string text, TextStyle style, TextShape shape) => new(text.Length * Width, Row);
        public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
            (Math.Clamp((int)MathF.Round(x / Width), 0, text.Length), false);
        public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) =>
            Math.Clamp((int)(x / Width), 0, Math.Max(0, text.Length - 1));
        public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false) =>
            new(index * Width, 0, Row);
        public (int Index, bool Trailing) VerticalCaretIndex(
            string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
            (index, false);
        public IReadOnlyList<TextRect> RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
            [new(start * Width, 0, length * Width, Row)];
        public float MaxLineHeight(string text, TextStyle style, TextShape shape) => Row;
    }
}
