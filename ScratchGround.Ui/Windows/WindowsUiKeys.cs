using System.Collections.Frozen;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround;

/// <summary>
/// The one table between Windows virtual keys and <see cref="WindowsUiKey"/>: key messages are read through it, and global
/// hotkeys are registered through it, so the two always agree on which keys exist.
/// </summary>
internal static class WindowsUiKeys
{
    // Each key's own virtual key comes first; the ones after it also read as that key (the numpad's digits, plus and
    // minus, and the sided Shift, Ctrl and Alt).
    private static readonly (WindowsUiKey Key, VIRTUAL_KEY[] VirtualKeys)[] Table =
    [
        (WindowsUiKey.Tab, [VIRTUAL_KEY.VK_TAB]),
        (WindowsUiKey.Space, [VIRTUAL_KEY.VK_SPACE]),
        (WindowsUiKey.Enter, [VIRTUAL_KEY.VK_RETURN]),
        (WindowsUiKey.Left, [VIRTUAL_KEY.VK_LEFT]),
        (WindowsUiKey.Right, [VIRTUAL_KEY.VK_RIGHT]),
        (WindowsUiKey.Up, [VIRTUAL_KEY.VK_UP]),
        (WindowsUiKey.Down, [VIRTUAL_KEY.VK_DOWN]),
        (WindowsUiKey.Escape, [VIRTUAL_KEY.VK_ESCAPE]),
        (WindowsUiKey.Home, [VIRTUAL_KEY.VK_HOME]),
        (WindowsUiKey.End, [VIRTUAL_KEY.VK_END]),
        (WindowsUiKey.PageUp, [VIRTUAL_KEY.VK_PRIOR]),
        (WindowsUiKey.PageDown, [VIRTUAL_KEY.VK_NEXT]),
        (WindowsUiKey.Backspace, [VIRTUAL_KEY.VK_BACK]),
        (WindowsUiKey.Delete, [VIRTUAL_KEY.VK_DELETE]),
        (WindowsUiKey.Insert, [VIRTUAL_KEY.VK_INSERT]),
        (WindowsUiKey.A, [VIRTUAL_KEY.VK_A]),
        (WindowsUiKey.B, [VIRTUAL_KEY.VK_B]),
        (WindowsUiKey.C, [VIRTUAL_KEY.VK_C]),
        (WindowsUiKey.D, [VIRTUAL_KEY.VK_D]),
        (WindowsUiKey.E, [VIRTUAL_KEY.VK_E]),
        (WindowsUiKey.F, [VIRTUAL_KEY.VK_F]),
        (WindowsUiKey.G, [VIRTUAL_KEY.VK_G]),
        (WindowsUiKey.H, [VIRTUAL_KEY.VK_H]),
        (WindowsUiKey.I, [VIRTUAL_KEY.VK_I]),
        (WindowsUiKey.J, [VIRTUAL_KEY.VK_J]),
        (WindowsUiKey.K, [VIRTUAL_KEY.VK_K]),
        (WindowsUiKey.L, [VIRTUAL_KEY.VK_L]),
        (WindowsUiKey.M, [VIRTUAL_KEY.VK_M]),
        (WindowsUiKey.N, [VIRTUAL_KEY.VK_N]),
        (WindowsUiKey.O, [VIRTUAL_KEY.VK_O]),
        (WindowsUiKey.P, [VIRTUAL_KEY.VK_P]),
        (WindowsUiKey.Q, [VIRTUAL_KEY.VK_Q]),
        (WindowsUiKey.R, [VIRTUAL_KEY.VK_R]),
        (WindowsUiKey.S, [VIRTUAL_KEY.VK_S]),
        (WindowsUiKey.T, [VIRTUAL_KEY.VK_T]),
        (WindowsUiKey.U, [VIRTUAL_KEY.VK_U]),
        (WindowsUiKey.V, [VIRTUAL_KEY.VK_V]),
        (WindowsUiKey.W, [VIRTUAL_KEY.VK_W]),
        (WindowsUiKey.X, [VIRTUAL_KEY.VK_X]),
        (WindowsUiKey.Y, [VIRTUAL_KEY.VK_Y]),
        (WindowsUiKey.Z, [VIRTUAL_KEY.VK_Z]),
        (WindowsUiKey.D0, [VIRTUAL_KEY.VK_0, VIRTUAL_KEY.VK_NUMPAD0]),
        (WindowsUiKey.D1, [VIRTUAL_KEY.VK_1, VIRTUAL_KEY.VK_NUMPAD1]),
        (WindowsUiKey.D2, [VIRTUAL_KEY.VK_2, VIRTUAL_KEY.VK_NUMPAD2]),
        (WindowsUiKey.D3, [VIRTUAL_KEY.VK_3, VIRTUAL_KEY.VK_NUMPAD3]),
        (WindowsUiKey.D4, [VIRTUAL_KEY.VK_4, VIRTUAL_KEY.VK_NUMPAD4]),
        (WindowsUiKey.D5, [VIRTUAL_KEY.VK_5, VIRTUAL_KEY.VK_NUMPAD5]),
        (WindowsUiKey.D6, [VIRTUAL_KEY.VK_6, VIRTUAL_KEY.VK_NUMPAD6]),
        (WindowsUiKey.D7, [VIRTUAL_KEY.VK_7, VIRTUAL_KEY.VK_NUMPAD7]),
        (WindowsUiKey.D8, [VIRTUAL_KEY.VK_8, VIRTUAL_KEY.VK_NUMPAD8]),
        (WindowsUiKey.D9, [VIRTUAL_KEY.VK_9, VIRTUAL_KEY.VK_NUMPAD9]),
        (WindowsUiKey.F1, [VIRTUAL_KEY.VK_F1]),
        (WindowsUiKey.F2, [VIRTUAL_KEY.VK_F2]),
        (WindowsUiKey.F3, [VIRTUAL_KEY.VK_F3]),
        (WindowsUiKey.F4, [VIRTUAL_KEY.VK_F4]),
        (WindowsUiKey.F5, [VIRTUAL_KEY.VK_F5]),
        (WindowsUiKey.F6, [VIRTUAL_KEY.VK_F6]),
        (WindowsUiKey.F7, [VIRTUAL_KEY.VK_F7]),
        (WindowsUiKey.F8, [VIRTUAL_KEY.VK_F8]),
        (WindowsUiKey.F9, [VIRTUAL_KEY.VK_F9]),
        (WindowsUiKey.F10, [VIRTUAL_KEY.VK_F10]),
        (WindowsUiKey.F11, [VIRTUAL_KEY.VK_F11]),
        (WindowsUiKey.F12, [VIRTUAL_KEY.VK_F12]),
        (WindowsUiKey.F13, [VIRTUAL_KEY.VK_F13]),
        (WindowsUiKey.F14, [VIRTUAL_KEY.VK_F14]),
        (WindowsUiKey.F15, [VIRTUAL_KEY.VK_F15]),
        (WindowsUiKey.F16, [VIRTUAL_KEY.VK_F16]),
        (WindowsUiKey.F17, [VIRTUAL_KEY.VK_F17]),
        (WindowsUiKey.F18, [VIRTUAL_KEY.VK_F18]),
        (WindowsUiKey.F19, [VIRTUAL_KEY.VK_F19]),
        (WindowsUiKey.F20, [VIRTUAL_KEY.VK_F20]),
        (WindowsUiKey.F21, [VIRTUAL_KEY.VK_F21]),
        (WindowsUiKey.F22, [VIRTUAL_KEY.VK_F22]),
        (WindowsUiKey.F23, [VIRTUAL_KEY.VK_F23]),
        (WindowsUiKey.F24, [VIRTUAL_KEY.VK_F24]),
        (WindowsUiKey.Shift, [VIRTUAL_KEY.VK_SHIFT, VIRTUAL_KEY.VK_LSHIFT, VIRTUAL_KEY.VK_RSHIFT]),
        (WindowsUiKey.Control, [VIRTUAL_KEY.VK_CONTROL, VIRTUAL_KEY.VK_LCONTROL, VIRTUAL_KEY.VK_RCONTROL]),
        (WindowsUiKey.Alt, [VIRTUAL_KEY.VK_MENU, VIRTUAL_KEY.VK_LMENU, VIRTUAL_KEY.VK_RMENU]),
        (WindowsUiKey.OemPlus, [VIRTUAL_KEY.VK_OEM_PLUS, VIRTUAL_KEY.VK_ADD]),
        (WindowsUiKey.OemMinus, [VIRTUAL_KEY.VK_OEM_MINUS, VIRTUAL_KEY.VK_SUBTRACT]),
        (WindowsUiKey.OemSemicolon, [VIRTUAL_KEY.VK_OEM_1]),
        (WindowsUiKey.OemComma, [VIRTUAL_KEY.VK_OEM_COMMA]),
        (WindowsUiKey.OemPeriod, [VIRTUAL_KEY.VK_OEM_PERIOD]),
        (WindowsUiKey.OemQuestion, [VIRTUAL_KEY.VK_OEM_2]),
        (WindowsUiKey.OemTilde, [VIRTUAL_KEY.VK_OEM_3]),
        (WindowsUiKey.OemOpenBrackets, [VIRTUAL_KEY.VK_OEM_4]),
        (WindowsUiKey.OemPipe, [VIRTUAL_KEY.VK_OEM_5]),
        (WindowsUiKey.OemCloseBrackets, [VIRTUAL_KEY.VK_OEM_6]),
        (WindowsUiKey.OemQuotes, [VIRTUAL_KEY.VK_OEM_7]),
        (WindowsUiKey.OemBackslash, [VIRTUAL_KEY.VK_OEM_102]),
        (WindowsUiKey.Multiply, [VIRTUAL_KEY.VK_MULTIPLY]),
        (WindowsUiKey.Divide, [VIRTUAL_KEY.VK_DIVIDE]),
        (WindowsUiKey.Decimal, [VIRTUAL_KEY.VK_DECIMAL]),
        (WindowsUiKey.ContextMenu, [VIRTUAL_KEY.VK_APPS]),
        (WindowsUiKey.Pause, [VIRTUAL_KEY.VK_PAUSE]),
        (WindowsUiKey.CapsLock, [VIRTUAL_KEY.VK_CAPITAL]),
        (WindowsUiKey.NumLock, [VIRTUAL_KEY.VK_NUMLOCK]),
        (WindowsUiKey.ScrollLock, [VIRTUAL_KEY.VK_SCROLL]),
        (WindowsUiKey.PrintScreen, [VIRTUAL_KEY.VK_SNAPSHOT]),
    ];

    private static readonly FrozenDictionary<VIRTUAL_KEY, WindowsUiKey> Keys =
        Table.SelectMany(row => row.VirtualKeys.Select(vk => KeyValuePair.Create(vk, row.Key))).ToFrozenDictionary();

    private static readonly FrozenDictionary<WindowsUiKey, VIRTUAL_KEY> VirtualKeys =
        Table.ToFrozenDictionary(row => row.Key, row => row.VirtualKeys[0]);

    /// <summary>The key a key message's virtual key stands for; null for one with no <see cref="WindowsUiKey"/> (media and
    /// browser keys, IME keys and the like), which the host leaves to Windows.</summary>
    public static WindowsUiKey? FromVirtualKey(nuint virtualKey) =>
        virtualKey <= ushort.MaxValue && Keys.TryGetValue((VIRTUAL_KEY)virtualKey, out WindowsUiKey key) ? key : null;

    /// <summary>
    /// Whether a typed character is only the control character Windows types after a Ctrl shortcut (Ctrl+S types 0x13,
    /// Ctrl+Backspace 0x7F), which the host drops so text never carries it: the shortcut arrives as its key. Ctrl with Alt
    /// is AltGr on many layouts and types real text, so those characters pass.
    /// </summary>
    public static bool IsShortcutCharacter(char character, bool control, bool alt) =>
        control && !alt && (character < ' ' || character == '\u007f');

    /// <summary>The key's own virtual key, as a global hotkey registers it.</summary>
    public static VIRTUAL_KEY ToVirtualKey(WindowsUiKey key) =>
        VirtualKeys.TryGetValue(key, out VIRTUAL_KEY virtualKey)
            ? virtualKey
            : throw new ArgumentOutOfRangeException(nameof(key), key, "The key has no virtual key.");
}
