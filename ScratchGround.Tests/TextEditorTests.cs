using ScratchGround;
using ScratchGround.Dock;

namespace ScratchGround.Tests;

public sealed class TextEditorTests
{
    private static readonly TextStyle Style = new("Test", 16);

    [Fact]
    public void SingleLineAcceptsSupplementaryUnicodeAndIgnoresEnter()
    {
        var layout = new TestTextLayout();
        var editor = new TextEditor("A", Style);
        editor.SetBounds(new(0, 0, 100, 40), layout);
        editor.SetFocused(true);
        Assert.True(editor.KeyDown(TextEditorKey.End, false, false, layout));

        Assert.False(editor.Character('\ud83d', layout));
        Assert.True(editor.Character('\ude42', layout));
        Assert.False(editor.Character('\r', layout));

        Assert.Equal("A🙂", editor.Text);
        Assert.Equal(3, editor.CaretIndex);
    }

    [Fact]
    public void ControlBackspaceAndControlDeleteRemoveWholeWords()
    {
        var layout = new TestTextLayout();
        var editor = new TextEditor("one two three", Style);
        editor.SetBounds(new(0, 0, 200, 40), layout);
        editor.SetFocused(true);
        Assert.True(editor.KeyDown(TextEditorKey.End, false, false, layout));

        Assert.True(editor.KeyDown(TextEditorKey.Backspace, control: true, shift: false, layout));
        Assert.Equal("one two ", editor.Text);

        Assert.True(editor.KeyDown(TextEditorKey.Home, false, false, layout));
        Assert.True(editor.KeyDown(TextEditorKey.Delete, control: true, shift: false, layout));
        Assert.Equal("two ", editor.Text);
        Assert.Equal(0, editor.CaretIndex);

        Assert.True(editor.KeyDown(TextEditorKey.Z, control: true, shift: false, layout));
        Assert.Equal("one two ", editor.Text);
    }

    [Fact]
    public void MultilineEditorNormalizesNewlinesScrollsAndSupportsUndoAndSelectAll()
    {
        var layout = new TestTextLayout();
        var editor = new TextEditor("", Style, multiLine: true);
        editor.SetBounds(new(0, 0, 80, 48), layout);
        editor.SetFocused(true);

        foreach (char character in "alpha\rbravo\rc")
        {
            _ = editor.Character(character, layout);
        }

        Assert.Equal("alpha\nbravo\nc", editor.Text);
        Assert.True(editor.VerticalScrollOffset > 0);
        Assert.True(editor.KeyDown(TextEditorKey.Z, control: true, shift: false, layout));
        Assert.Equal("alpha\nbravo\n", editor.Text);

        editor.SelectAll();
        Assert.Equal(editor.Text.Length, editor.SelectionLength);
        Assert.True(editor.KeyDown(TextEditorKey.Backspace, control: false, shift: false, layout));
        Assert.Equal(string.Empty, editor.Text);
        Assert.Equal(0, editor.VerticalScrollOffset);
    }

    [Fact]
    public void CutFailureKeepsSelectionAndSuccessfulClipboardCommandsAreUndoable()
    {
        var layout = new TestTextLayout();
        var editor = new TextEditor("copy me", Style);
        editor.SetBounds(new(0, 0, 120, 40), layout);
        editor.SelectAll();
        var clipboard = new TestClipboard { AllowWrite = false };

        Assert.True(editor.KeyDown(TextEditorKey.X, control: true, shift: false, layout, clipboard));
        Assert.Equal("copy me", editor.Text);
        Assert.Equal("copy me", clipboard.LastWritten);

        clipboard.AllowWrite = true;
        Assert.True(editor.KeyDown(TextEditorKey.X, control: true, shift: false, layout, clipboard));
        Assert.Equal(string.Empty, editor.Text);
        Assert.True(editor.KeyDown(TextEditorKey.Z, control: true, shift: false, layout, clipboard));
        Assert.Equal("copy me", editor.Text);

        editor.SelectAll();
        clipboard.Text = "pasted";
        Assert.True(editor.KeyDown(TextEditorKey.V, control: true, shift: false, layout, clipboard));
        Assert.Equal("pasted", editor.Text);
    }

    [Fact]
    public void FocusedDockEditorConsumesShortcutsUntilTabReturnsToDockPolicy()
    {
        var scene = new DockScene();
        var layout = new TestTextLayout();
        using var adapter = new ClayLayoutAdapter(layout);
        Assert.True(scene.HandleInput(Key(WindowsUiKey.A, 0)));
        Assert.True(scene.Activate("add", 0));
        Assert.True(scene.Activate("add", 0));

        ElementFrame initial = Present(scene, adapter, layout);
        ArrangedElement field = initial.Elements.Single(element =>
            element.Options.Interaction?.Action == "edit:single-line");
        var pointerDown = new WindowsUiInputEvent(WindowsUiInputKind.PointerDown, initial, field.Path, null,
            (int)(field.Bounds.X + field.Bounds.Width / 2), (int)(field.Bounds.Y + field.Bounds.Height / 2), 96, 0);
        Assert.True(scene.HandleInput(pointerDown));
        Assert.True(scene.HasFocusedTextEditor);

        Assert.True(scene.HandleInput(new WindowsUiInputEvent(WindowsUiInputKind.Character,
            initial, field.Path, null, 0, 0, 96, 0, Character: '!')));
        ElementFrame edited = Present(scene, adapter, layout);
        TextEditorCommand editorCommand = Assert.Single(edited.Commands.OfType<TextEditorCommand>(),
            command => !command.Snapshot.MultiLine);
        Assert.Contains('!', editorCommand.Snapshot.Text);

        DrawRect[] tileBounds = TileBounds(edited);
        Assert.True(scene.HandleInput(Key(WindowsUiKey.O, 0.1)));
        Assert.Equal(tileBounds, TileBounds(Present(scene, adapter, layout)));

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Escape, 0.2)));
        Assert.False(scene.HasFocusedTextEditor);
        Assert.False(scene.WantsDismiss);
        Assert.False(scene.HandleInput(new(WindowsUiInputKind.KeyUp, null, null, WindowsUiKey.Escape,
            0, 0, 96, 0.21)));

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Tab, 0.3)));
        Assert.True(scene.HandleInput(Key(WindowsUiKey.Enter, 0.4)));
        Assert.Equal(3, scene.ItemCount);
        Assert.True(scene.HandleInput(Key(WindowsUiKey.Escape, 0.5)));
        Assert.True(scene.WantsDismiss);
    }

    [Fact]
    public void DockFocusLossBlursEditorBeforeTheNextEscapeCommand()
    {
        var scene = new DockScene();
        var layout = new TestTextLayout();
        using var adapter = new ClayLayoutAdapter(layout);
        ElementFrame frame = Present(scene, adapter, layout);
        ArrangedElement field = frame.Elements.Single(element =>
            element.Options.Interaction?.Action == "edit:single-line");
        var pointerDown = new WindowsUiInputEvent(WindowsUiInputKind.PointerDown, frame, field.Path, null,
            (int)(field.Bounds.X + field.Bounds.Width / 2), (int)(field.Bounds.Y + field.Bounds.Height / 2), 96, 0);

        Assert.True(scene.HandleInput(pointerDown));
        Assert.True(scene.HasFocusedTextEditor);
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.FocusLost, frame, null, null, -1, -1, 96, 0.1)));
        Assert.False(scene.HasFocusedTextEditor);

        Assert.True(scene.HandleInput(Key(WindowsUiKey.Escape, 0.2)));
        Assert.True(scene.WantsDismiss);
    }

    [Fact]
    public void MultilineEnterAndFollowingCharacterMessageInsertOneNewline()
    {
        var scene = new DockScene();
        var layout = new TestTextLayout();
        using var adapter = new ClayLayoutAdapter(layout);
        Assert.True(scene.Activate("add", 0));
        ElementFrame initial = Present(scene, adapter, layout);
        ArrangedElement editor = initial.Elements.Single(element =>
            element.Options.Interaction?.Action == "edit:inbox");
        string before = editor.Options.EditableText!.Text;
        var pointerDown = new WindowsUiInputEvent(WindowsUiInputKind.PointerDown, initial, editor.Path, null,
            (int)(editor.Bounds.X + editor.Bounds.Width / 2), (int)(editor.Bounds.Y + editor.Bounds.Height / 2),
            96, 0.1);

        Assert.True(scene.HandleInput(pointerDown));
        Assert.True(scene.HandleInput(Key(WindowsUiKey.Enter, 0.2)));
        Assert.True(scene.HandleInput(new(WindowsUiInputKind.Character, initial, editor.Path, null,
            0, 0, 96, 0.21, Character: '\r')));

        ElementFrame edited = Present(scene, adapter, layout);
        string after = Assert.Single(edited.Commands.OfType<TextEditorCommand>(), command => command.Snapshot.MultiLine)
            .Snapshot.Text;
        Assert.Equal(before.Count(character => character == '\n') + 1,
            after.Count(character => character == '\n'));
    }

    [Fact]
    public void PresentedEditorCommandAndHitTargetShareMappedBounds()
    {
        var scene = new DockScene();
        var layout = new TestTextLayout();
        using var adapter = new ClayLayoutAdapter(layout);
        ElementFrame arranged = Present(scene, adapter, layout);
        ArrangedElement field = arranged.Elements.Single(element =>
            element.Options.Interaction?.Action == "edit:single-line");
        TextEditorCommand original = Assert.Single(arranged.Commands.OfType<TextEditorCommand>(),
            command => !command.Snapshot.MultiLine);
        DrawRect target = field.Bounds with { X = field.Bounds.X + 27, Y = field.Bounds.Y + 13 };

        ElementFrame presented = ElementPresentation.MapSubtreeToBounds(arranged, field.Path, target);
        ArrangedElement mappedField = Assert.Single(presented.Elements, element => element.Path == field.Path);
        TextEditorCommand mappedCommand = Assert.Single(presented.Commands.OfType<TextEditorCommand>(),
            command => !command.Snapshot.MultiLine);

        Assert.Equal(target, mappedField.Bounds);
        Assert.Equal(target, mappedCommand.Bounds);
        Assert.Equal(original.Snapshot, mappedCommand.Snapshot);
        Assert.Equal(field.Path, presented.HitTest(target.X + target.Width / 2, target.Y + target.Height / 2)?.Path);
    }

    private static ElementFrame Present(DockScene scene, ClayLayoutAdapter adapter, ITextEditorLayout layout) =>
        scene.PresentFrame(adapter.Arrange(scene.Describe(layout), 1120, 720));

    private static DrawRect[] TileBounds(ElementFrame frame) =>
        frame.Elements.Where(element => element.Id is "inbox" or "japanese")
            .OrderBy(element => element.Id, StringComparer.Ordinal)
            .Select(element => element.Bounds)
            .ToArray();

    private static WindowsUiInputEvent Key(WindowsUiKey key, double time) =>
        new(WindowsUiInputKind.KeyDown, null, null, key, 0, 0, 96, time);

    private sealed class TestClipboard : ITextClipboard
    {
        public bool AllowWrite { get; set; } = true;
        public string? Text { get; set; }
        public string? LastWritten { get; private set; }

        public string? ReadText() => Text;

        public bool TryWriteText(string text)
        {
            LastWritten = text;
            if (AllowWrite)
            {
                Text = text;
            }

            return AllowWrite;
        }
    }

    private sealed class TestTextLayout : ITextEditorLayout
    {
        private const float CharacterWidth = 8;
        private const float RowHeight = 16;

        public TextSize Measure(string text, TextStyle style) => new(text.Length * CharacterWidth, RowHeight);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            string[] lines = text.Split('\n');
            int rows = lines.Sum(line => shape.Wrap
                ? Math.Max(1, (int)MathF.Ceiling(line.Length * CharacterWidth / Math.Max(1, shape.MaxWidth)))
                : 1);
            float width = lines.Max(line => line.Length * CharacterWidth);
            return new(Math.Min(width, shape.MaxWidth), rows * RowHeight);
        }

        public (int Index, bool Trailing) HitTest(string text, TextStyle style, TextShape shape, float x, float y) =>
            (text.Length, false);

        public int CharacterAt(string text, TextStyle style, TextShape shape, float x, float y) => text.Length;

        public CaretPosition CaretAt(string text, TextStyle style, TextShape shape, int index, bool trailing = false)
        {
            string prefix = text[..Math.Clamp(index, 0, text.Length)];
            int row = prefix.Count(character => character == '\n');
            int lineStart = prefix.LastIndexOf('\n') + 1;
            return new((prefix.Length - lineStart) * CharacterWidth, row * RowHeight, RowHeight);
        }

        public (int Index, bool Trailing) VerticalCaretIndex(
            string text, TextStyle style, TextShape shape, int index, bool trailing, bool down, float preferredX) =>
            (Math.Clamp(index + (down ? 1 : -1), 0, text.Length), false);

        public IReadOnlyList<TextRect>
            RangeRects(string text, TextStyle style, TextShape shape, int start, int length) =>
            [new(start * CharacterWidth, 0, length * CharacterWidth, RowHeight)];

        public float MaxLineHeight(string text, TextStyle style, TextShape shape) => RowHeight;
    }
}