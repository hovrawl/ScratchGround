namespace ScratchGround;

/// <summary>
/// Turns the Windows host's input into the core's types, so a scene written against <see cref="UiInputEvent"/> (and
/// shared with the browser host) can run in a <see cref="WindowsUiWindow"/>, and a Windows key can drive a
/// <see cref="TextEditor"/>.
/// </summary>
public static class WindowsUiInputConversion
{
    private static readonly Dictionary<WindowsUiKey, UiKey> Keys = Enum.GetValues<WindowsUiKey>()
        .ToDictionary(key => key, key => Enum.Parse<UiKey>(key.ToString()));

    /// <summary>
    /// The core event for a Windows input event: client pixels become DIPs with the event's DPI, a typed character
    /// becomes one-character text, and keys map by name.
    /// </summary>
    /// <param name="input">The Windows event.</param>
    /// <returns>The core event, or null for kinds the core has no counterpart for (dropped files and other
    /// Windows-only kinds), which the app handles from the Windows event itself.</returns>
    public static UiInputEvent? ToUiInputEvent(this WindowsUiInputEvent input)
    {
        UiInputKind? kind = input.Kind switch
        {
            WindowsUiInputKind.PointerMoved => UiInputKind.PointerMoved,
            WindowsUiInputKind.PointerLeft => UiInputKind.PointerLeft,
            WindowsUiInputKind.PointerDown => UiInputKind.PointerDown,
            WindowsUiInputKind.PointerUp => UiInputKind.PointerUp,
            WindowsUiInputKind.PointerCaptureLost => UiInputKind.PointerCaptureLost,
            WindowsUiInputKind.KeyDown => UiInputKind.KeyDown,
            WindowsUiInputKind.KeyUp => UiInputKind.KeyUp,
            WindowsUiInputKind.Character => UiInputKind.Text,
            WindowsUiInputKind.PointerWheel => UiInputKind.PointerWheel,
            WindowsUiInputKind.CaretBlink => UiInputKind.CaretBlink,
            WindowsUiInputKind.FocusLost => UiInputKind.FocusLost,
            _ => null
        };
        if (kind is not { } coreKind)
        {
            return null;
        }

        return new UiInputEvent(
            coreKind,
            input.PresentedFrame,
            input.ElementPath,
            input.Key is { } key ? key.ToUiKey() : null,
            ToDips(input.ClientX, input.Dpi),
            ToDips(input.ClientY, input.Dpi),
            input.TimeSeconds,
            input.IsRepeat,
            input.Shift,
            input.Control,
            input.Alt,
            Meta: false,
            Text: input.Kind == WindowsUiInputKind.Character ? input.Character.ToString() : null,
            input.WheelDelta,
            input.HorizontalWheel,
            input.Button switch
            {
                WindowsUiPointerButton.Secondary => UiPointerButton.Secondary,
                WindowsUiPointerButton.Middle => UiPointerButton.Middle,
                _ => UiPointerButton.Primary
            });
    }

    /// <summary>The core key with the same name.</summary>
    /// <param name="key">The Windows key.</param>
    /// <returns>The core key.</returns>
    public static UiKey ToUiKey(this WindowsUiKey key) => Keys[key];

    /// <summary>
    /// The <see cref="TextEditorKey"/> for a Windows key, for passing a key press on to
    /// <see cref="TextEditor.KeyDown"/>; see <see cref="TextEditorKeys.TryFrom"/>.
    /// </summary>
    /// <param name="key">The Windows key.</param>
    /// <param name="editorKey">The editor's key when the method returns true.</param>
    /// <returns>True when the editor handles the key.</returns>
    public static bool TryGetEditorKey(this WindowsUiKey key, out TextEditorKey editorKey) =>
        TextEditorKeys.TryFrom(key.ToUiKey(), out editorKey);

    private static float ToDips(int pixels, uint dpi) => dpi == 0 ? pixels : pixels * 96f / dpi;
}
