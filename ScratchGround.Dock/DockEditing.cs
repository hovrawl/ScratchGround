using ScratchGround;

namespace ScratchGround.Dock;

internal sealed class DockEditing
{
    private const string ActionPrefix = "edit:";
    private const string SingleLineId = "single-line";

    private readonly Dictionary<string, TextEditor> editors;
    private readonly ITextClipboard clipboard;
    private readonly CaretBlinkModel caretBlink = new();
    private ITextEditorLayout? layout;
    private string? focusedEditorId;

    internal DockEditing(IEnumerable<(string Id, string Text)> tileBodies, TextStyle style, ITextClipboard clipboard)
    {
        ArgumentNullException.ThrowIfNull(tileBodies);
        this.clipboard = clipboard ?? throw new ArgumentNullException(nameof(clipboard));
        editors = tileBodies.ToDictionary(
            item => item.Id,
            item => new TextEditor(item.Text, style, multiLine: true),
            StringComparer.Ordinal);
        editors.Add(SingleLineId, new TextEditor("Type here — a single-line example", style));
    }

    internal bool HasFocusedEditor => focusedEditorId is not null;

    internal TextEditorSnapshot Snapshot(string id) =>
        editors[id].Snapshot(focusedEditorId == id && caretBlink.Visible);

    internal void SetLayout(ITextEditorLayout textLayout) =>
        layout = textLayout ?? throw new ArgumentNullException(nameof(textLayout));

    internal bool TryFocus(WindowsUiInputEvent input)
    {
        if (input.Kind != WindowsUiInputKind.PointerDown || layout is null ||
            FindElement(input.PresentedFrame, input.ElementPath) is not { } element ||
            !TryGetEditor(element, out string? id, out TextEditor? editor))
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

        editor.PointerDown(ToDips(input.ClientX, input.Dpi), ToDips(input.ClientY, input.Dpi),
            input.TimeSeconds, layout);
        return true;
    }

    internal bool TryScroll(WindowsUiInputEvent input)
    {
        if (input.Kind != WindowsUiInputKind.PointerWheel || input.WheelDelta == 0 || layout is null ||
            FindElement(input.PresentedFrame, input.ElementPath) is not { } element ||
            !TryGetEditor(element, out _, out TextEditor? editor))
        {
            return false;
        }

        editor.SetBounds(element.Bounds, layout);
        return editor.Scroll(input.WheelDelta);
    }

    internal bool HandleFocusedInput(WindowsUiInputEvent input)
    {
        if (focusedEditorId is not { } id || layout is null)
        {
            return false;
        }

        TextEditor editor = editors[id];
        bool changed = input.Kind switch
        {
            WindowsUiInputKind.Character => editor.Character(input.Character, layout),
            WindowsUiInputKind.PointerMoved => editor.PointerMove(
                ToDips(input.ClientX, input.Dpi), ToDips(input.ClientY, input.Dpi), layout),
            WindowsUiInputKind.PointerWheel => false,
            WindowsUiInputKind.CaretBlink => caretBlink.Toggle(),
            WindowsUiInputKind.PointerUp => ReleasePointer(editor),
            WindowsUiInputKind.PointerCaptureLost => ClearInteraction(editor),
            WindowsUiInputKind.KeyDown => HandleKeyDown(editor, input, layout),
            _ => false
        };

        if (input.Kind is WindowsUiInputKind.KeyDown or WindowsUiInputKind.Character or
            WindowsUiInputKind.PointerDown or WindowsUiInputKind.PointerMoved)
        {
            caretBlink.Reset();
        }

        return changed || input.Kind is WindowsUiInputKind.CaretBlink or WindowsUiInputKind.Character;
    }

    internal bool Blur()
    {
        if (focusedEditorId is not { } id)
        {
            return false;
        }

        editors[id].SetFocused(false);
        focusedEditorId = null;
        caretBlink.Reset();
        return true;
    }

    internal void ClearInteraction()
    {
        if (focusedEditorId is { } id)
        {
            editors[id].ClearInteraction();
        }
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
            if (element.Options.EditableText is null || !TryGetEditor(element, out string? id, out TextEditor? editor))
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

    private bool HandleKeyDown(TextEditor editor, WindowsUiInputEvent input, ITextEditorLayout textLayout)
    {
        if (input.Key is not WindowsUiKey key || !TryMapKey(key, out TextEditorKey editorKey))
        {
            return false;
        }

        return editor.KeyDown(editorKey, input.Control, input.Shift, textLayout, clipboard);
    }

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

    private static ArrangedElement? FindElement(ElementFrame? frame, string? path) =>
        path is null ? null : frame?.Elements.FirstOrDefault(element => element.Path == path);

    private bool TryGetEditor(ArrangedElement element, out string id, out TextEditor editor)
    {
        string? action = element.Options.Interaction?.Action;
        id = action is not null && action.StartsWith(ActionPrefix, StringComparison.Ordinal)
            ? action[ActionPrefix.Length..]
            : string.Empty;
        editor = null!;
        return element.Options.EditableText is not null && id.Length > 0 && editors.TryGetValue(id, out editor!);
    }

    private static float ToDips(int pixels, uint dpi)
    {
        if (dpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dpi), "DPI must be greater than zero.");
        }

        return pixels * 96f / dpi;
    }

    private static bool TryMapKey(WindowsUiKey key, out TextEditorKey editorKey)
    {
        editorKey = key switch
        {
            WindowsUiKey.A => TextEditorKey.A,
            WindowsUiKey.C => TextEditorKey.C,
            WindowsUiKey.X => TextEditorKey.X,
            WindowsUiKey.V => TextEditorKey.V,
            WindowsUiKey.Z => TextEditorKey.Z,
            WindowsUiKey.Y => TextEditorKey.Y,
            WindowsUiKey.Left => TextEditorKey.Left,
            WindowsUiKey.Right => TextEditorKey.Right,
            WindowsUiKey.Up => TextEditorKey.Up,
            WindowsUiKey.Down => TextEditorKey.Down,
            WindowsUiKey.Home => TextEditorKey.Home,
            WindowsUiKey.End => TextEditorKey.End,
            WindowsUiKey.Backspace => TextEditorKey.Backspace,
            WindowsUiKey.Delete => TextEditorKey.Delete,
            _ => default
        };
        return key is WindowsUiKey.A or WindowsUiKey.C or WindowsUiKey.X or WindowsUiKey.V or
            WindowsUiKey.Z or WindowsUiKey.Y or WindowsUiKey.Left or WindowsUiKey.Right or
            WindowsUiKey.Up or WindowsUiKey.Down or WindowsUiKey.Home or WindowsUiKey.End or
            WindowsUiKey.Backspace or WindowsUiKey.Delete;
    }
}