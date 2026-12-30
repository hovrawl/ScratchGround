using System.Collections.Frozen;

namespace ScratchGround;

/// <summary>Maps a DOM <c>KeyboardEvent.code</c> (the physical key, whatever the layout) to a <see cref="UiKey"/>.</summary>
internal static class BrowserKeys
{
    private static readonly FrozenDictionary<string, UiKey> Codes = Build().ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>The key for a <c>code</c> value, or null for keys ScratchGround doesn't name (media keys, IME
    /// keys).</summary>
    internal static UiKey? FromCode(string? code) =>
        code is not null && Codes.TryGetValue(code, out UiKey key) ? key : null;

    /// <summary>The <c>code</c> of the main key that gives <paramref name="key"/>: the first one listed below.</summary>
    internal static string ToCode(UiKey key) =>
        Build().First(pair => pair.Value == key).Key;

    /// <summary>What a key types, for the keys that type the same on every keyboard with Latin letters; otherwise
    /// null.</summary>
    internal static string? TextFor(UiKey key, bool shift) => key switch
    {
        UiKey.Space => " ",
        >= UiKey.A and <= UiKey.Z => ((char)((shift ? 'A' : 'a') + (key - UiKey.A))).ToString(),
        // Shift and a digit type a sign that depends on the keyboard's layout, so leave it to TypeAsync.
        >= UiKey.D0 and <= UiKey.D9 when !shift => ((char)('0' + (key - UiKey.D0))).ToString(),
        _ => null
    };

    private static IEnumerable<KeyValuePair<string, UiKey>> Build()
    {
        for (char letter = 'A'; letter <= 'Z'; letter++)
        {
            yield return new($"Key{letter}", Enum.Parse<UiKey>(letter.ToString()));
        }

        for (int digit = 0; digit <= 9; digit++)
        {
            UiKey key = UiKey.D0 + digit;
            yield return new($"Digit{digit}", key);
            yield return new($"Numpad{digit}", key);
        }

        for (int number = 1; number <= 24; number++)
        {
            yield return new($"F{number}", UiKey.F1 + (number - 1));
        }

        (string Code, UiKey Key)[] named =
        [
            ("Tab", UiKey.Tab), ("Space", UiKey.Space), ("Enter", UiKey.Enter), ("NumpadEnter", UiKey.Enter),
            ("Escape", UiKey.Escape), ("Backspace", UiKey.Backspace), ("Delete", UiKey.Delete),
            ("Insert", UiKey.Insert), ("ArrowLeft", UiKey.Left), ("ArrowRight", UiKey.Right),
            ("ArrowUp", UiKey.Up), ("ArrowDown", UiKey.Down), ("Home", UiKey.Home), ("End", UiKey.End),
            ("PageUp", UiKey.PageUp), ("PageDown", UiKey.PageDown),
            ("ShiftLeft", UiKey.Shift), ("ShiftRight", UiKey.Shift),
            ("ControlLeft", UiKey.Control), ("ControlRight", UiKey.Control),
            ("AltLeft", UiKey.Alt), ("AltRight", UiKey.Alt),
            ("MetaLeft", UiKey.Meta), ("MetaRight", UiKey.Meta), ("OSLeft", UiKey.Meta), ("OSRight", UiKey.Meta),
            ("ContextMenu", UiKey.ContextMenu), ("CapsLock", UiKey.CapsLock), ("NumLock", UiKey.NumLock),
            ("ScrollLock", UiKey.ScrollLock), ("Pause", UiKey.Pause), ("PrintScreen", UiKey.PrintScreen),
            ("Equal", UiKey.OemPlus), ("NumpadAdd", UiKey.OemPlus), ("Minus", UiKey.OemMinus),
            ("NumpadSubtract", UiKey.OemMinus), ("Semicolon", UiKey.OemSemicolon), ("Comma", UiKey.OemComma),
            ("Period", UiKey.OemPeriod), ("Slash", UiKey.OemQuestion), ("Backquote", UiKey.OemTilde),
            ("BracketLeft", UiKey.OemOpenBrackets), ("Backslash", UiKey.OemPipe),
            ("BracketRight", UiKey.OemCloseBrackets), ("Quote", UiKey.OemQuotes),
            ("IntlBackslash", UiKey.OemBackslash), ("NumpadMultiply", UiKey.Multiply),
            ("NumpadDivide", UiKey.Divide), ("NumpadDecimal", UiKey.Decimal)
        ];
        foreach ((string code, UiKey key) in named)
        {
            yield return new(code, key);
        }
    }
}
