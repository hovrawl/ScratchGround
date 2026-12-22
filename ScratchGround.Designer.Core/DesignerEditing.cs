using ScratchGround;

namespace ScratchGround.Designer;

internal sealed class DesignerEditing
{
    public const string ActionPrefix = "edit:";

    private static readonly TextStyle EditorStyle = new("Consolas", 11);

    private readonly Dictionary<string, TextEditor> editors = new(StringComparer.Ordinal);
    private readonly ITextClipboard? clipboard;
    private readonly CaretBlinkModel caretBlink = new();
    private ITextEditorLayout? layout;
    private string? focusedEditorId;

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

        editor.SetBounds(element.Bounds, layout);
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

            editor.SetBounds(element.Bounds, layout);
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
