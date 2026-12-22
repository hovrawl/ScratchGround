using ScratchGround;
using ScratchGround.Designer.Source;

namespace ScratchGround.Designer;

internal sealed class DesignerEditing
{
    public const string ActionPrefix = "edit:";

    private static readonly TextStyle EditorStyle = new("Consolas", 11);

    /// <summary>The style of a multi-line code document.</summary>
    internal static readonly TextStyle CodeStyle = new("Cascadia Mono", 12);

    private const string Indent = "    ";

    // Lines Page Up and Page Down move the caret in a code document.
    private const int PageLines = 20;

    private readonly Dictionary<string, TextEditor> editors = new(StringComparer.Ordinal);
    // The bounds each editor was last given. Bounds are set again only when they change, because setting them
    // scrolls the caret back into view (undoing a wheel scroll) and measures the whole text.
    private readonly Dictionary<string, (TextEditor Editor, DrawRect Bounds)> placed = new(StringComparer.Ordinal);
    private readonly ITextClipboard? clipboard;
    private readonly CaretBlinkModel caretBlink = new();
    private ITextEditorLayout? layout;
    private string? focusedEditorId;
    private bool enterTyped;

    internal DesignerEditing(ITextClipboard? clipboard = null)
    {
        this.clipboard = clipboard;
    }

    internal bool HasFocusedEditor => focusedEditorId is not null;

    internal string? FocusedEditorId => focusedEditorId;

    internal void SetLayout(ITextEditorLayout textLayout) =>
        layout = textLayout ?? throw new ArgumentNullException(nameof(textLayout));

    internal void SyncValue(string id, string value)
    {
        string normalized = value ?? string.Empty;
        if (focusedEditorId == id)
        {
            return;
        }

        if (!editors.TryGetValue(id, out TextEditor? existing) || !string.Equals(existing.Text, normalized, StringComparison.Ordinal))
        {
            editors[id] = new TextEditor(normalized, EditorStyle);
        }
    }

    /// <summary>Opens a multi-line code document under <paramref name="id"/>, replacing any editor there.
    /// Enter keeps the line's indent, Tab indents and the wheel scrolls; Escape leaves it.</summary>
    internal void OpenDocument(string id, string text)
    {
        if (focusedEditorId == id)
        {
            Blur();
        }

        editors[id] = new TextEditor(text ?? string.Empty, CodeStyle, multiLine: true);
        placed.Remove(id);
    }

    /// <summary>Drops an editor, for example when its document closes.</summary>
    internal void Close(string id)
    {
        if (focusedEditorId == id)
        {
            Blur();
        }

        editors.Remove(id);
        placed.Remove(id);
    }

    /// <summary>The caret's character offset in an editor, or 0 when there is none.</summary>
    internal int CaretIndex(string id) => editors.TryGetValue(id, out TextEditor? editor) ? editor.CaretIndex : 0;

    /// <summary>Focuses an editor, puts the caret at <paramref name="index"/> and scrolls it into view.</summary>
    internal void Reveal(string id, int index)
    {
        if (!editors.TryGetValue(id, out TextEditor? editor))
        {
            return;
        }

        if (focusedEditorId != id)
        {
            Blur();
            focusedEditorId = id;
            editor.SetFocused(true);
        }

        editor.Select(Math.Clamp(index, 0, editor.Text.Length), 0);
        caretBlink.Reset();
        if (layout is not null && placed.TryGetValue(id, out var last) && ReferenceEquals(last.Editor, editor))
        {
            editor.SetBounds(last.Bounds, layout);
        }
    }

    /// <summary>Scrolls a multi-line editor under the pointer by a wheel turn.</summary>
    internal bool TryScroll(UiInputEvent input)
    {
        if (input.Kind != UiInputKind.PointerWheel || input.HorizontalWheel ||
            FindElement(input.PresentedFrame, input.ElementPath) is not { } element ||
            !TryGetEditor(element, out _, out TextEditor editor) || !editor.MultiLine)
        {
            return false;
        }

        editor.Scroll(input.WheelDelta);
        return true;
    }

    internal string Text(string id) => editors.TryGetValue(id, out TextEditor? editor) ? editor.Text : string.Empty;

    internal TextEditorSnapshot Snapshot(string id)
    {
        if (!editors.TryGetValue(id, out TextEditor? editor))
        {
            editor = new TextEditor(string.Empty, EditorStyle);
            editors[id] = editor;
        }

        return editor.Snapshot(focusedEditorId == id && caretBlink.Visible);
    }

    internal bool TryFocus(UiInputEvent input)
    {
        if (input.Kind != UiInputKind.PointerDown || layout is null ||
            FindElement(input.PresentedFrame, input.ElementPath) is not { } element ||
            !TryGetEditor(element, out string id, out TextEditor editor))
        {
            return false;
        }

        Place(id, editor, element.Bounds, layout);
        if (focusedEditorId != id)
        {
            Blur();
            focusedEditorId = id;
            editor.SetFocused(true);
            caretBlink.Reset();
        }

        editor.PointerDown(input.X, input.Y,
            input.TimeSeconds, layout);
        return true;
    }

    internal bool HandleFocusedInput(UiInputEvent input, out string? committedEditorId)
    {
        committedEditorId = null;
        if (focusedEditorId is not { } id || layout is null || !editors.TryGetValue(id, out TextEditor? editor))
        {
            return false;
        }

        // Windows follows the Enter key with a '\r' character; the key already started the new line.
        if (input.Kind == UiInputKind.Text && enterTyped && input.Text is "\r" or "\n")
        {
            enterTyped = false;
            return true;
        }

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text)
        {
            enterTyped = false;
        }

        if (editor.MultiLine && input.Kind == UiInputKind.KeyDown &&
            HandleDocumentKey(editor, input, layout) is { } documentChanged)
        {
            enterTyped = input.Key == UiKey.Enter;
            caretBlink.Reset();
            if (documentChanged)
            {
                committedEditorId = id;
            }

            return true;
        }

        if (input.Kind == UiInputKind.KeyDown && input.Key == UiKey.Enter)
        {
            committedEditorId = id;
            Blur();
            return true;
        }

        if (input.Kind == UiInputKind.KeyDown && input.Key == UiKey.Escape)
        {
            Blur();
            return true;
        }

        bool changed = input.Kind switch
        {
            UiInputKind.Text => TypeText(editor, input.Text, layout),
            UiInputKind.PointerMoved => editor.PointerMove(
                input.X, input.Y, layout),
            UiInputKind.CaretBlink => caretBlink.Toggle(),
            UiInputKind.PointerUp => ReleasePointer(editor),
            UiInputKind.PointerCaptureLost => ClearInteraction(editor),
            UiInputKind.KeyDown => HandleKeyDown(editor, input, layout),
            _ => false
        };

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text or
            UiInputKind.PointerDown or UiInputKind.PointerMoved)
        {
            caretBlink.Reset();
        }

        if (changed && input.Kind is UiInputKind.Text or UiInputKind.KeyDown)
        {
            committedEditorId = id;
        }

        return changed || input.Kind is UiInputKind.CaretBlink or UiInputKind.Text;
    }

    internal bool Blur()
    {
        if (focusedEditorId is not { } id)
        {
            return false;
        }

        if (editors.TryGetValue(id, out TextEditor? editor))
        {
            editor.SetFocused(false);
        }

        focusedEditorId = null;
        caretBlink.Reset();
        return true;
    }

    internal ElementFrame UpdateFrame(ElementFrame frame)
    {
        if (layout is null)
        {
            return frame;
        }

        var snapshots = new Dictionary<string, TextEditorSnapshot>(StringComparer.Ordinal);
        ArrangedElement[] elements = frame.Elements.Select(element =>
        {
            if (element.Options.EditableText is null || !TryGetEditor(element, out string id, out TextEditor editor))
            {
                return element;
            }

            Place(id, editor, element.Bounds, layout);

            TextEditorSnapshot snapshot = editor.Snapshot(focusedEditorId == id && caretBlink.Visible);
            snapshots[element.Path] = snapshot;
            return element with { Options = element.Options with { EditableText = snapshot } };
        }).ToArray();

        DrawCommand[] commands = frame.Commands.ToArray();
        if (frame.CommandSources.Count == commands.Length)
        {
            for (int index = 0; index < commands.Length; index++)
            {
                if (commands[index] is TextEditorCommand editor &&
                    snapshots.TryGetValue(frame.CommandSources[index].ElementPath, out TextEditorSnapshot? snapshot))
                {
                    commands[index] = editor with { Snapshot = snapshot };
                }
            }
        }

        return frame with { Elements = elements, Commands = commands };
    }

    // The keys a code document treats differently from a one-line field. Null leaves the key to the usual
    // handling; otherwise the key was used, and the value says whether the text changed.
    private static bool? HandleDocumentKey(TextEditor editor, UiInputEvent input, ITextEditorLayout textLayout)
    {
        switch (input.Key)
        {
            case UiKey.Enter when !input.Control && !input.Alt:
                string indent = SourceFiles.LeadingWhitespace(editor.Text, editor.SelectionStart);
                return editor.Insert("\n" + indent, textLayout);
            case UiKey.Tab when !input.Control && !input.Alt && !input.Shift:
                return editor.Insert(Indent, textLayout);
            case UiKey.Tab:
                return false;
            case UiKey.PageUp or UiKey.PageDown when !input.Control && !input.Alt:
                for (int i = 0; i < PageLines; i++)
                {
                    editor.KeyDown(input.Key == UiKey.PageUp ? TextEditorKey.Up : TextEditorKey.Down,
                        control: false, input.Shift, textLayout);
                }

                return false;
            default:
                return null;
        }
    }

    private bool HandleKeyDown(TextEditor editor, UiInputEvent input, ITextEditorLayout textLayout)
    {
        if (input.Key is not UiKey key || !TryMapKey(key, out TextEditorKey editorKey))
        {
            return false;
        }

        return editor.KeyDown(editorKey, input.Control, input.Shift, textLayout, clipboard);
    }

    private bool TryGetEditor(ArrangedElement element, out string id, out TextEditor editor)
    {
        string? action = element.Options.Interaction?.Action;
        id = action is not null && action.StartsWith(ActionPrefix, StringComparison.Ordinal)
            ? action[ActionPrefix.Length..]
            : string.Empty;
        editor = null!;
        return element.Options.EditableText is not null && id.Length > 0 && editors.TryGetValue(id, out editor!);
    }

    private void Place(string id, TextEditor editor, DrawRect bounds, ITextEditorLayout textLayout)
    {
        if (!placed.TryGetValue(id, out var last) || !ReferenceEquals(last.Editor, editor) || last.Bounds != bounds)
        {
            editor.SetBounds(bounds, textLayout);
            placed[id] = (editor, bounds);
        }
    }

    private static ArrangedElement? FindElement(ElementFrame? frame, string? path) =>
        path is null ? null : frame?.Elements.FirstOrDefault(element => element.Path == path);

    private static bool ReleasePointer(TextEditor editor)
    {
        editor.PointerUp();
        return false;
    }

    private static bool ClearInteraction(TextEditor editor)
    {
        editor.ClearInteraction();
        return false;
    }

    // A host sends typed text as a string (Windows sends one UTF-16 unit at a time, a browser a whole composed
    // string). Feed it through Character one unit at a time, so line breaks, control characters and surrogate pairs
    // are treated the same as before.
    private static bool TypeText(TextEditor editor, string? text, ITextEditorLayout textLayout)
    {
        bool changed = false;
        foreach (char unit in text ?? string.Empty)
        {
            changed |= editor.Character(unit, textLayout);
        }

        return changed;
    }


    private static bool TryMapKey(UiKey key, out TextEditorKey editorKey)
    {
        editorKey = key switch
        {
            UiKey.A => TextEditorKey.A,
            UiKey.C => TextEditorKey.C,
            UiKey.X => TextEditorKey.X,
            UiKey.V => TextEditorKey.V,
            UiKey.Z => TextEditorKey.Z,
            UiKey.Y => TextEditorKey.Y,
            UiKey.Left => TextEditorKey.Left,
            UiKey.Right => TextEditorKey.Right,
            UiKey.Up => TextEditorKey.Up,
            UiKey.Down => TextEditorKey.Down,
            UiKey.Home => TextEditorKey.Home,
            UiKey.End => TextEditorKey.End,
            UiKey.Backspace => TextEditorKey.Backspace,
            UiKey.Delete => TextEditorKey.Delete,
            _ => default
        };
        return key is UiKey.A or UiKey.C or UiKey.X or UiKey.V or
            UiKey.Z or UiKey.Y or UiKey.Left or UiKey.Right or
            UiKey.Up or UiKey.Down or UiKey.Home or UiKey.End or
            UiKey.Backspace or UiKey.Delete;
    }
}
