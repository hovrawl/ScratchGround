using ScratchGround;

namespace ScratchGround.Web.Scenes;

/// <summary>
/// A small scene that exercises the browser host: text and wrapping, interactive elements with hover and click, two
/// text editors (focus, typing, selection, caret blink, clipboard, scrolling), styled text runs, an image, vector
/// shapes, an animation that only runs while it is switched on, and a page that scrolls on small screens. The
/// description itself is <see cref="DemoScene.Describe"/>; this class keeps <see cref="DemoState"/> and handles input.
/// </summary>
public sealed class DemoCanvas : BrowserUiCanvas
{
    private readonly DemoState state;
    private readonly CaretBlinkModel caret = new();
    private string? focusedEditor;
    private float keyboardInset;

    /// <param name="canvasId">The id of the page's canvas.</param>
    /// <param name="runtime">The runtime the scene names in its intro, such as ".NET's WebAssembly runtime".</param>
    public DemoCanvas(string canvasId, string runtime)
        : base(new BrowserUiHostOptions(canvasId) { ClearColor = DemoScene.Page })
    {
        state = new DemoState(runtime);
    }

    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        // The host has set ui.Viewport to the canvas's size; the scene picks its layout from it.
        keyboardInset = ui.Viewport.BottomInset;
        DemoScene.Describe(ui, state);
    }

    protected override ElementFrame PresentFrame(ElementFrame arrangedFrame)
    {
        ITextEditorLayout layout = Host.TextLayout;
        var snapshots = new Dictionary<string, TextEditorSnapshot>(StringComparer.Ordinal);
        ArrangedElement[] elements = arrangedFrame.Elements.Select(element =>
        {
            if (element.Options.EditableText is null || EditorId(element) is not { } id)
            {
                return element;
            }

            TextEditor editor = state.Editors[id];
            editor.SetBounds(element.Bounds, layout);
            TextEditorSnapshot snapshot = editor.Snapshot(focusedEditor == id && caret.Visible);
            snapshots[element.Path] = snapshot;
            return element with { Options = element.Options with { EditableText = snapshot } };
        }).ToArray();

        List<DrawCommand> commands = [.. arrangedFrame.Commands];
        for (int index = 0; index < commands.Count && index < arrangedFrame.CommandSources.Count; index++)
        {
            if (commands[index] is TextEditorCommand editor &&
                snapshots.TryGetValue(arrangedFrame.CommandSources[index].ElementPath, out TextEditorSnapshot? snapshot))
            {
                commands[index] = editor with { Snapshot = snapshot };
            }
        }

        if (elements.FirstOrDefault(element => element.Id == "shapes") is { } shapes)
        {
            commands.AddRange(DemoScene.Shapes(shapes.Bounds, state));
        }

        // The page scrolls: keep its offset in range, and show a thumb when there is more to see. The swatch strip
        // scrolls sideways the same way.
        bool remeasure = state.Page.Measure(arrangedFrame);
        remeasure |= state.SwatchesNarrow.Measure(arrangedFrame);
        remeasure |= state.SwatchesWide.Measure(arrangedFrame);

        // When the on-screen keyboard opens, scroll the focused editor into view above it, once.
        float inset = keyboardInset;
        if (inset != state.KeyboardInset)
        {
            state.KeyboardInset = inset;
            if (inset > 0 && focusedEditor is { } focusedId &&
                elements.FirstOrDefault(element => element.Id == focusedId) is { } focusedElement)
            {
                // The page reaches down behind the keyboard, so ask for that much room below the editor too.
                DrawRect bounds = focusedElement.Bounds;
                remeasure |= state.Page.EnsureVisible(arrangedFrame,
                    focusedElement with { Bounds = bounds with { Height = bounds.Height + inset } });
            }
        }

        if (remeasure)
        {
            Host.Invalidate();
        }

        if (state.Page.ThumbBounds(arrangedFrame, width: 4) is { } thumb)
        {
            commands.Add(new RoundedRectangleCommand(thumb, 2, DemoScene.Muted with { A = 0.5f }));
        }

        return arrangedFrame with { Elements = elements, Commands = commands };
    }

    protected override void OnActivate(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        switch (action)
        {
            case "increment":
                state.Clicks++;
                break;
            case "reset":
                state.Clicks = 0;
                break;
            case "animate":
                state.Animating = !state.Animating;
                break;
            case not null when action.StartsWith("pick:", StringComparison.Ordinal):
                state.Picked = int.Parse(action.AsSpan(5));
                break;
        }
    }

    protected override bool IsTextEditorFocused() => focusedEditor is not null;

    protected override bool OnInput(UiInputEvent input)
    {
        // A finger drags the swatch strip sideways or the page up and down: the strip first, so a sideways drag on it
        // moves the strip and an up-and-down one moves the page. Once a drag has started, nothing else sees it.
        if (state.SwatchesNarrow.HandleTouch(input) || state.SwatchesWide.HandleTouch(input) ||
            state.Page.HandleTouch(input))
        {
            if (focusedEditor is { } dragged)
            {
                state.Editors[dragged].PointerUp();
            }

            return true;
        }

        bool changed = false;
        switch (input.Kind)
        {
            case UiInputKind.PointerMoved:
                if (input.ElementPath != state.Hovered)
                {
                    state.Hovered = input.ElementPath;
                    changed = true;
                }

                break;
            case UiInputKind.PointerLeft:
                changed = state.Hovered is not null;
                state.Hovered = null;
                break;
            case UiInputKind.PointerDown:
                state.LastInput = $"{input.PointerKind} {input.Button} press at {input.X:0}, {input.Y:0}";
                changed = true;
                break;
            case UiInputKind.KeyDown:
                state.LastInput = $"key {Modifiers(input)}{input.Key}{(input.IsRepeat ? " (repeat)" : "")}";
                changed = true;
                break;
            case UiInputKind.Text:
                state.LastInput = $"text \"{input.Text}\"";
                changed = true;
                break;
            case UiInputKind.PointerWheel:
                state.LastInput = $"wheel {input.WheelDelta}{(input.HorizontalWheel ? " horizontal" : "")}";
                changed = true;
                break;
        }

        bool editorChanged = HandleEditors(input);
        if (!editorChanged && input.Kind == UiInputKind.PointerWheel)
        {
            // A sideways wheel (or Shift and the wheel) over the swatches scrolls them; any other wheel the editors
            // didn't take scrolls the page.
            bool overSwatches = IsOver(state.SwatchesNarrow, input) || IsOver(state.SwatchesWide, input);
            bool strip = overSwatches &&
                         (state.SwatchesNarrow.Wheel(input) | state.SwatchesWide.Wheel(input));
            changed |= strip || state.Page.Wheel(input);
        }

        return editorChanged | changed;
    }

    protected override bool HasActiveAnimations() =>
        state.Animating || state.Page.IsFlinging || state.SwatchesNarrow.IsFlinging || state.SwatchesWide.IsFlinging;

    protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
        if (state.Animating)
        {
            state.Phase += deltaSeconds;
        }

        // Flings move on the same clock as input events.
        state.Page.Advance(elapsedSeconds);
        state.SwatchesNarrow.Advance(elapsedSeconds);
        state.SwatchesWide.Advance(elapsedSeconds);
    }

    private static bool IsOver(ScrollArea area, UiInputEvent input) =>
        input.PresentedFrame?.FindElement(area.Viewport)?.Bounds is { } bounds &&
        input.X >= bounds.X && input.X < bounds.Right && input.Y >= bounds.Y && input.Y < bounds.Bottom;

    private bool HandleEditors(UiInputEvent input)
    {
        ITextEditorLayout layout = Host.TextLayout;
        if (input.Kind == UiInputKind.PointerDown && input.Button == UiPointerButton.Primary)
        {
            ArrangedElement? element = input.PresentedFrame?.Elements.FirstOrDefault(e => e.Path == input.ElementPath);
            string? id = element is null ? null : EditorId(element);
            if (id != focusedEditor)
            {
                if (focusedEditor is not null)
                {
                    state.Editors[focusedEditor].SetFocused(false);
                }

                focusedEditor = id;
                if (id is not null)
                {
                    state.Editors[id].SetFocused(true);
                }
            }

            if (id is not null)
            {
                TextEditor editor = state.Editors[id];
                editor.SetBounds(element!.Bounds, layout);
                editor.PointerDown(input.X, input.Y, input.TimeSeconds, layout);
                caret.Reset();
                return true;
            }

            return false;
        }

        if (input.Kind == UiInputKind.PointerWheel)
        {
            ArrangedElement? element = input.PresentedFrame?.Elements.FirstOrDefault(e => e.Path == input.ElementPath);
            if (element is not null && EditorId(element) is { } wheelId && !input.HorizontalWheel)
            {
                return state.Editors[wheelId].Scroll(input.WheelDelta);
            }

            return false;
        }

        if (focusedEditor is not { } focused)
        {
            return false;
        }

        TextEditor active = state.Editors[focused];
        bool changed = input.Kind switch
        {
            UiInputKind.Text => TypeText(active, input.Text!, layout),
            UiInputKind.PointerMoved => active.PointerMove(input.X, input.Y, layout),
            UiInputKind.PointerUp => Release(active),
            UiInputKind.PointerCaptureLost or UiInputKind.FocusLost => Clear(active),
            UiInputKind.CaretBlink => caret.Toggle(),
            UiInputKind.KeyDown when input.Key == UiKey.Escape => Blur(),
            // Shared input sends Enter only as a key, never as a '\r' character, so the app inserts the line break.
            UiInputKind.KeyDown when input.Key == UiKey.Enter => active.Character('\r', layout),
            UiInputKind.KeyDown when EditorKey(input.Key) is { } key =>
                active.KeyDown(key, input.Control || input.Meta, input.Shift, layout, Host.Clipboard),
            _ => false
        };

        if (input.Kind is UiInputKind.KeyDown or UiInputKind.Text)
        {
            caret.Reset();
        }

        return changed;
    }

    private bool Blur()
    {
        if (focusedEditor is { } id)
        {
            state.Editors[id].SetFocused(false);
            focusedEditor = null;
        }

        return true;
    }

    private static bool TypeText(TextEditor editor, string text, ITextEditorLayout layout)
    {
        bool changed = false;
        foreach (char value in text)
        {
            changed |= editor.Character(value == '\n' ? '\r' : value, layout);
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
        return true;
    }

    private static TextEditorKey? EditorKey(UiKey? key) => key switch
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
        _ => null
    };

    private static string Modifiers(UiInputEvent input) =>
        (input.Control ? "Ctrl+" : "") + (input.Meta ? "Meta+" : "") + (input.Alt ? "Alt+" : "") +
        (input.Shift ? "Shift+" : "");

    private static string? EditorId(ArrangedElement element)
    {
        string? action = element.Options.Interaction?.Action;
        return action is not null && action.StartsWith("edit:", StringComparison.Ordinal) ? action[5..] : null;
    }
}
