namespace ScratchGround;

/// <summary>Maps the core's keys to the keys a <see cref="TextEditor"/> handles.</summary>
public static class TextEditorKeys
{
    /// <summary>
    /// The <see cref="TextEditorKey"/> for a key, for passing a <see cref="UiInputKind.KeyDown"/> on to
    /// <see cref="TextEditor.KeyDown"/>.
    /// </summary>
    /// <param name="key">The key that was pressed.</param>
    /// <param name="editorKey">The editor's key when the method returns true; <c>default</c> otherwise.</param>
    /// <returns>True when the editor handles the key: A, C, X, V, Z and Y (with Ctrl), the arrows, Home, End,
    /// Backspace and Delete.</returns>
    public static bool TryFrom(UiKey key, out TextEditorKey editorKey)
    {
        (bool known, editorKey) = key switch
        {
            UiKey.A => (true, TextEditorKey.A),
            UiKey.C => (true, TextEditorKey.C),
            UiKey.X => (true, TextEditorKey.X),
            UiKey.V => (true, TextEditorKey.V),
            UiKey.Z => (true, TextEditorKey.Z),
            UiKey.Y => (true, TextEditorKey.Y),
            UiKey.Left => (true, TextEditorKey.Left),
            UiKey.Right => (true, TextEditorKey.Right),
            UiKey.Up => (true, TextEditorKey.Up),
            UiKey.Down => (true, TextEditorKey.Down),
            UiKey.Home => (true, TextEditorKey.Home),
            UiKey.End => (true, TextEditorKey.End),
            UiKey.Backspace => (true, TextEditorKey.Backspace),
            UiKey.Delete => (true, TextEditorKey.Delete),
            _ => (false, default(TextEditorKey))
        };
        return known;
    }
}
