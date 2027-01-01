namespace ScratchGround.Kit;

/// <summary>
/// The text fields of a scene, by id: which one has focus, the caret's blink, and input routed to the focused one.
/// A field is an element with editable text whose interaction action is <c>edit:</c> and the field's id.
/// </summary>
/// <remarks>
/// <para>The Dock, the Designer, the Library and Passenger Scratch each kept this same dictionary of editors. Create a
/// field with <see cref="Add"/>, describe it with <see cref="Describe"/>, give <see cref="Layout"/> the host's text
/// layout, and pass every input event to <see cref="Update"/> before the scene's own handling. Return
/// <see cref="HasFocus"/> from the scene's caret check so the host sends caret blinks.</para>
/// <para>Enter in a single-line field and Escape in any field end editing; <see cref="Committed"/> then names the
/// field, so the app can save its text.</para>
/// </remarks>
public sealed class KitFields
{
    /// <summary>The action prefix that marks a field.</summary>
    public const string ActionPrefix = "edit:";

    private readonly Dictionary<string, TextEditor> editors = new(StringComparer.Ordinal);
    private readonly CaretBlinkModel caretBlink = new();
    private readonly ITextClipboard? clipboard;
    private bool enterTyped;

    /// <summary>Creates the set of fields.</summary>
    /// <param name="clipboard">The clipboard for cut, copy and paste; null for none.</param>
    public KitFields(ITextClipboard? clipboard = null) => this.clipboard = clipboard;

    /// <summary>The host's text layout; set it before input arrives (Windows: the window's text layout).</summary>
    public ITextEditorLayout? Layout { get; set; }

    /// <summary>The id of the focused field, or null.</summary>
    public string? FocusedId { get; private set; }

    /// <summary>True while a field has focus.</summary>
    public bool HasFocus => FocusedId is not null;

    /// <summary>The field whose editing ended with Enter or Escape at the last <see cref="Update"/>, or whose text
    /// changed there; null otherwise.</summary>
    public string? Committed { get; private set; }

    /// <summary>Adds a field, or replaces one with the same id.</summary>
    /// <param name="id">The field's id.</param>
    /// <param name="text">Its starting text.</param>
    /// <param name="style">The style its text is drawn in.</param>
    /// <param name="multiLine">True for a field of several lines.</param>
    /// <param name="theme">The theme its selection and caret follow; null for the library's default look.</param>
    /// <returns>The field's editor, for its text and its options.</returns>
    public TextEditor Add(string id, string text, TextStyle style, bool multiLine = false, KitTheme? theme = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        var editor = new TextEditor(text ?? string.Empty, style, multiLine, theme?.EditorAppearance());
        if (FocusedId == id)
        {
            FocusedId = null;
        }

        editors[id] = editor;
        return editor;
    }

    /// <summary>Removes a field; returns false when there was none.</summary>
    public bool Remove(string id)
    {
        if (FocusedId == id)
        {
            Blur();
        }

        return editors.Remove(id);
    }

    /// <summary>The field with <paramref name="id"/>, or null.</summary>
    public TextEditor? Find(string id) => editors.GetValueOrDefault(id);

    /// <summary>The text of a field, or an empty string when there is none.</summary>
    public string Text(string id) => editors.TryGetValue(id, out TextEditor? editor) ? editor.Text : string.Empty;

    /// <summary>Describes a field as an element filling its parent's width, in the theme's input look.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="id">The field's id, added with <see cref="Add"/>.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="touch">True to use the touch height (and a 16 px text size, which stops phones zooming).</param>
    /// <param name="height">The field's height; null for the control height, or several lines for a multi-line
    /// field.</param>
    /// <param name="placeholder">Optional muted placeholder text shown while the field is empty.</param>
    /// <param name="cornerRadius">Optional corner radius override (e.g., pill-shaped search or chat composer).</param>
    public void Describe(UiBuilder ui, string id, KitTheme theme, bool touch = false, float? height = null,
        string? placeholder = null, float? cornerRadius = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        if (!editors.TryGetValue(id, out TextEditor? editor))
        {
            throw new ArgumentException($"There is no field '{id}'; add it first.", nameof(id));
        }

        bool focused = FocusedId == id;
        float fieldHeight = height ?? (editor.MultiLine ? editor.LineHeight * 4 + 16 : theme.ControlHeightFor(touch));
        float radius = cornerRadius ?? theme.ControlRadius;
        DrawColor restEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder;
        TextEditorSnapshot snapshot = editor.Snapshot(focused && caretBlink.Visible) with
        {
            Appearance = theme.EditorAppearance(radius) with { BorderColor = restEdge },
        };
        bool showPlaceholder = !string.IsNullOrEmpty(placeholder) && editor.Text.Length == 0;

        if (!showPlaceholder)
        {
            using (ui.OpenElement("field-" + id, new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(fieldHeight) },
                Background = new ElementBackground(theme.Input, radius),
                Border = new ElementBorder(focused ? theme.Focus : restEdge, focused ? 2 : 1, radius),
                EditableText = snapshot,
                Interaction = new ElementInteraction(ActionPrefix + id, radius),
                Cursor = UiCursor.Text,
            }))
            {
            }

            return;
        }

        using (ui.OpenElement("field-wrap-" + id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row)
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Fixed(fieldHeight),
            },
        }))
        {
            using (ui.OpenElement("field-" + id, new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(fieldHeight) },
                Background = new ElementBackground(theme.Input, radius),
                Border = new ElementBorder(focused ? theme.Focus : restEdge, focused ? 2 : 1, radius),
                EditableText = snapshot,
                Interaction = new ElementInteraction(ActionPrefix + id, radius),
                Cursor = UiCursor.Text,
            }))
            {
            }

            using (ui.OpenElement("placeholder-" + id, new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Row)
                {
                    Width = ElementSize.Grow with { Shrink = true },
                    Height = ElementSize.Fixed(fieldHeight),
                    Sides = new ElementPadding(radius > 14 ? 14 : 12, 0, 12, 0),
                    AlignY = ElementAlign.Center,
                },
                Floating = new ElementFloating(FloatingAttach.Parent, CapturesPointer: false),
            }))
            {
                KitText.Label(ui, "text", placeholder!, theme.Type.Body, theme.Muted);
            }
        }
    }

    /// <summary>Focuses a field and selects its text, as when a dialog opens on it.</summary>
    public void Focus(string id, bool selectAll = true)
    {
        if (!editors.TryGetValue(id, out TextEditor? editor))
        {
            return;
        }

        if (FocusedId != id)
        {
            Blur();
            FocusedId = id;
            editor.SetFocused(true);
        }

        if (selectAll)
        {
            editor.SelectAll();
        }

        caretBlink.Reset();
    }

    /// <summary>Takes focus from the field that has it; returns true when one had it.</summary>
    public bool Blur()
    {
        if (FocusedId is not { } id)
        {
            return false;
        }

        if (editors.TryGetValue(id, out TextEditor? editor))
        {
            editor.SetFocused(false);
        }

        FocusedId = null;
        caretBlink.Reset();
        return true;
    }

    /// <summary>
    /// Routes an input event to the fields: a press on a field focuses it, a press elsewhere takes focus away, and
    /// keys, text, drags and caret blinks go to the focused field. Returns true when the event was a field's, so the
    /// scene should describe again and handle it no further.
    /// </summary>
    public bool Update(in UiInputEvent input)
    {
        Committed = null;
        // Windows follows the Enter key with a '\r' character; the key already did its work.
        if (input.Kind == UiInputKind.Text && enterTyped && input.Text is "\r" or "\n")
        {
            enterTyped = false;
            return true;
        }

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text)
        {
            enterTyped = false;
        }

        switch (input.Kind)
        {
            case UiInputKind.PointerDown:
                return PointerDown(input);
            case UiInputKind.PointerWheel:
                return Scroll(input);
            case UiInputKind.FocusLost:
                if (FocusedId is { } id && editors.TryGetValue(id, out TextEditor? editor))
                {
                    editor.ClearInteraction();
                }

                return false;
        }

        return FocusedId is not null && FocusedInput(input);
    }

    private bool PointerDown(in UiInputEvent input)
    {
        if (Layout is not { } layout || FieldAt(input) is not { } hit)
        {
            Blur();
            return false;
        }

        (string id, TextEditor editor, DrawRect bounds) = hit;
        editor.SetBounds(bounds, layout);
        if (FocusedId != id)
        {
            Blur();
            FocusedId = id;
            editor.SetFocused(true);
        }

        caretBlink.Reset();
        editor.PointerDown(input.X, input.Y, input.TimeSeconds, layout);
        return true;
    }

    private bool Scroll(in UiInputEvent input)
    {
        if (Layout is not { } layout || input.WheelDelta == 0 || input.HorizontalWheel ||
            FieldAt(input) is not { } hit || !hit.Editor.MultiLine)
        {
            return false;
        }

        hit.Editor.SetBounds(hit.Bounds, layout);
        return hit.Editor.Scroll(input.WheelDelta);
    }

    private bool FocusedInput(in UiInputEvent input)
    {
        if (Layout is not { } layout || FocusedId is not { } id || !editors.TryGetValue(id, out TextEditor? editor))
        {
            return false;
        }

        if (input.Kind == UiInputKind.KeyDown && (input.Key == UiKey.Escape || input.Key == UiKey.Enter && !editor.MultiLine))
        {
            enterTyped = input.Key == UiKey.Enter;
            Committed = id;
            Blur();
            return true;
        }

        bool changed = input.Kind switch
        {
            UiInputKind.Text => Type(editor, input.Text, layout),
            UiInputKind.PointerMoved => editor.PointerMove(input.X, input.Y, layout),
            UiInputKind.CaretBlink => caretBlink.Toggle(),
            UiInputKind.PointerUp => Release(editor),
            UiInputKind.PointerCaptureLost => Clear(editor),
            UiInputKind.KeyDown => KeyDown(editor, input, layout),
            _ => false,
        };

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text)
        {
            caretBlink.Reset();
            if (changed)
            {
                Committed = id;
            }
        }

        // A key the editor knows is the field's even when nothing changed (an arrow at the end); any other key, such
        // as Tab or a shortcut, goes on to the scene.
        bool editorKey = input.Kind == UiInputKind.KeyDown && input.Key is UiKey key &&
            (key == UiKey.Enter || TextEditorKeys.TryFrom(key, out _));
        return changed || editorKey || input.Kind is UiInputKind.CaretBlink or UiInputKind.Text;
    }

    private bool KeyDown(TextEditor editor, in UiInputEvent input, ITextEditorLayout layout)
    {
        // A browser sends Enter only as a key; Windows sends the key and then a '\r', which is skipped.
        if (input.Key == UiKey.Enter && editor.MultiLine)
        {
            enterTyped = true;
            return editor.Insert("\n", layout);
        }

        if (input.Key is not UiKey key || !TextEditorKeys.TryFrom(key, out TextEditorKey editorKey))
        {
            return false;
        }

        return editor.KeyDown(editorKey, input.Control, input.Shift, layout, clipboard);
    }

    private (string Id, TextEditor Editor, DrawRect Bounds)? FieldAt(in UiInputEvent input)
    {
        if (input.ElementPath is not { } path || input.PresentedFrame?.FindElement(path) is not { } element ||
            element.Options.EditableText is null ||
            element.Options.Interaction?.Action is not { } action ||
            !action.StartsWith(ActionPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        string id = action[ActionPrefix.Length..];
        return editors.TryGetValue(id, out TextEditor? editor) ? (id, editor, element.Bounds) : null;
    }

    private static bool Type(TextEditor editor, string? text, ITextEditorLayout layout)
    {
        bool changed = false;
        foreach (char unit in text ?? string.Empty)
        {
            changed |= editor.Character(unit, layout);
        }

        return changed;
    }

    private static bool Release(TextEditor editor)
    {
        editor.PointerUp();
        return false;
    }

    private static bool Clear(TextEditor editor)
    {
        editor.ClearInteraction();
        return false;
    }
}
