using ScratchGround;

namespace ScratchGround.Browser.Ladybird.Native;

public static class LadybirdInputMapper
{
    public const double WheelPixelsPerNotch = 100.0;

    public static int MapPointerButton(WindowsUiPointerButton button) => button switch
    {
        WindowsUiPointerButton.Primary => LadybirdNative.ButtonPrimary,
        WindowsUiPointerButton.Secondary => LadybirdNative.ButtonSecondary,
        WindowsUiPointerButton.Middle => LadybirdNative.ButtonMiddle,
        _ => LadybirdNative.ButtonNone
    };

    public static int MapModifiers(bool shift, bool control, bool alt)
    {
        int mods = LadybirdNative.ModNone;
        if (alt)
        {
            mods |= LadybirdNative.ModAlt;
        }

        if (control)
        {
            mods |= LadybirdNative.ModCtrl;
        }

        if (shift)
        {
            mods |= LadybirdNative.ModShift;
        }

        return mods;
    }

    /// <summary>
    /// Maps <see cref="WindowsUiKey"/> to Ladybird's <c>Web::UIEvents::KeyCode</c> values
    /// (defined in <c>Libraries/LibWebCommon/UIEvents/KeyCode.h</c>).
    /// </summary>
    public static uint MapKeyCode(WindowsUiKey key) => key switch
    {
        WindowsUiKey.Backspace => 0x08,
        WindowsUiKey.Tab => 0x09,
        WindowsUiKey.Enter => 0x0D,
        WindowsUiKey.Escape => 0x1B,
        WindowsUiKey.Space => 0x20,
        WindowsUiKey.PageUp => 0x21,
        WindowsUiKey.PageDown => 0x22,
        WindowsUiKey.End => 0x23,
        WindowsUiKey.Home => 0x24,
        WindowsUiKey.Left => 0x25,
        WindowsUiKey.Up => 0x26,
        WindowsUiKey.Right => 0x27,
        WindowsUiKey.Down => 0x28,
        WindowsUiKey.Delete => 0x2E,
        WindowsUiKey.A => 0x41,
        WindowsUiKey.B => 0x42,
        WindowsUiKey.C => 0x43,
        WindowsUiKey.F => 0x46,
        WindowsUiKey.G => 0x47,
        WindowsUiKey.K => 0x4B,
        WindowsUiKey.L => 0x4C,
        WindowsUiKey.O => 0x4F,
        WindowsUiKey.P => 0x50,
        WindowsUiKey.R => 0x52,
        WindowsUiKey.T => 0x54,
        WindowsUiKey.V => 0x56,
        WindowsUiKey.W => 0x57,
        WindowsUiKey.X => 0x58,
        WindowsUiKey.Y => 0x59,
        WindowsUiKey.Z => 0x5A,
        WindowsUiKey.D0 => 0x30,
        WindowsUiKey.D1 => 0x31,
        WindowsUiKey.D2 => 0x32,
        WindowsUiKey.D3 => 0x33,
        WindowsUiKey.D4 => 0x34,
        WindowsUiKey.D5 => 0x35,
        WindowsUiKey.D6 => 0x36,
        WindowsUiKey.D7 => 0x37,
        WindowsUiKey.D8 => 0x38,
        WindowsUiKey.D9 => 0x39,
        WindowsUiKey.OemPlus => 0x6A,
        WindowsUiKey.OemMinus => 0x6B,
        _ => 0x00
    };

    public static uint MapCharacterKeyCode(char ch)
    {
        if (ch is >= '0' and <= '9')
        {
            return ch;
        }

        if (ch is >= 'A' and <= 'Z')
        {
            return ch;
        }

        if (ch is >= 'a' and <= 'z')
        {
            return (uint)(ch - 'a' + 'A');
        }

        return ch switch
        {
            ' ' => 0x20,
            ')' => 0x60,
            '!' => 0x61,
            '@' => 0x62,
            '#' => 0x63,
            '$' => 0x64,
            '%' => 0x65,
            '^' => 0x66,
            '&' => 0x67,
            '*' => 0x68,
            '(' => 0x69,
            '+' => 0x6A,
            '-' => 0x6B,
            '/' => 0x6C,
            ',' => 0x6D,
            '.' => 0x6E,
            ':' => 0x6F,
            '"' => 0x7C,
            '\'' => 0x7D,
            ';' => 0x7F,
            _ => 0x00
        };
    }

    /// <summary>
    /// Maps Ladybird's <c>Gfx::StandardCursor</c> enum integer value
    /// (defined in <c>Libraries/LibGfx/Cursor.h</c>) to <see cref="UiCursor"/>.
    /// </summary>
    public static UiCursor MapStandardCursor(int standardCursor) => standardCursor switch
    {
        1 => UiCursor.None,            // Hidden
        3 => UiCursor.Crosshair,       // Crosshair
        4 => UiCursor.Text,            // IBeam
        5 or 9 => UiCursor.ResizeHorizontal, // ResizeHorizontal / ResizeColumn
        6 or 10 => UiCursor.ResizeVertical,  // ResizeVertical / ResizeRow
        7 => UiCursor.ResizeNwSe,      // ResizeDiagonalTLBR
        8 => UiCursor.ResizeNeSw,      // ResizeDiagonalBLTR
        11 or 13 or 14 or 15 or 16 => UiCursor.Pointer, // Hand / OpenHand / Drag*
        12 => UiCursor.Help,           // Help
        17 => UiCursor.Move,           // Move
        18 => UiCursor.Wait,           // Wait
        19 => UiCursor.Progress,       // Progress
        20 => UiCursor.NotAllowed,     // Disallowed
        _ => UiCursor.Default          // None / Arrow / fallback
    };

    public static string NormalizeUrl(string raw)
    {
        string trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            return "https://example.com";
        }

        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (trimmed.StartsWith("localhost", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("127.0.0.1", StringComparison.Ordinal))
        {
            return "http://" + trimmed;
        }

        return "https://" + trimmed;
    }
}
