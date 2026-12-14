using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround.Emoter.Windows;

internal enum EmojiInsertOutcome
{
    Injected,
    CopiedFallback,
    Failed
}

internal readonly record struct UnicodeInputStep(
    ushort ScanCode,
    bool IsKeyUp,
    bool IsUnicode,
    nuint ExtraInfo);

internal static unsafe class EmojiInjector
{
    public static nint CaptureForegroundWindow()
    {
        HWND hwnd = PInvoke.GetForegroundWindow();
        return (nint)hwnd.Value;
    }

    public static INPUT[] BuildUnicodeInputs(string emoji)
    {
        if (string.IsNullOrEmpty(emoji))
        {
            return [];
        }

        INPUT[] inputs = new INPUT[emoji.Length * 2];
        for (int i = 0; i < emoji.Length; i++)
        {
            ushort codeUnit = emoji[i];
            int downIndex = i * 2;
            int upIndex = downIndex + 1;

            inputs[downIndex] = new INPUT
            {
                type = INPUT_TYPE.INPUT_KEYBOARD,
                Anonymous = new INPUT._Anonymous_e__Union
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = codeUnit,
                        dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE,
                        dwExtraInfo = EmojiShortcutHook.InjectedMarker
                    }
                }
            };

            inputs[upIndex] = new INPUT
            {
                type = INPUT_TYPE.INPUT_KEYBOARD,
                Anonymous = new INPUT._Anonymous_e__Union
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = codeUnit,
                        dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE | KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP,
                        dwExtraInfo = EmojiShortcutHook.InjectedMarker
                    }
                }
            };
        }

        return inputs;
    }

    internal static UnicodeInputStep[] DescribeUnicodeInputs(string emoji)
    {
        INPUT[] inputs = BuildUnicodeInputs(emoji);
        UnicodeInputStep[] steps = new UnicodeInputStep[inputs.Length];
        for (int i = 0; i < inputs.Length; i++)
        {
            KEYBDINPUT ki = inputs[i].Anonymous.ki;
            steps[i] = new UnicodeInputStep(
                ScanCode: ki.wScan,
                IsKeyUp: (ki.dwFlags & KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP) != 0,
                IsUnicode: (ki.dwFlags & KEYBD_EVENT_FLAGS.KEYEVENTF_UNICODE) != 0,
                ExtraInfo: ki.dwExtraInfo);
        }

        return steps;
    }

    public static EmojiInsertOutcome TryInsert(
        nint targetWindow,
        string emoji,
        ITextClipboard fallbackClipboard)
    {
        ArgumentNullException.ThrowIfNull(fallbackClipboard);

        if (string.IsNullOrEmpty(emoji))
        {
            return EmojiInsertOutcome.Failed;
        }

        HWND target = new(targetWindow);
        if (!target.IsNull && PInvoke.IsWindow(target) && TryRestoreForeground(target))
        {
            INPUT[] inputs = BuildUnicodeInputs(emoji);
            if (inputs.Length > 0)
            {
                fixed (INPUT* ptr = inputs)
                {
                    uint sent = PInvoke.SendInput((uint)inputs.Length, ptr, sizeof(INPUT));
                    if (sent == (uint)inputs.Length)
                    {
                        return EmojiInsertOutcome.Injected;
                    }
                }
            }
        }

        return fallbackClipboard.TryWriteText(emoji)
            ? EmojiInsertOutcome.CopiedFallback
            : EmojiInsertOutcome.Failed;
    }

    private static bool TryRestoreForeground(HWND target)
    {
        PInvoke.SetForegroundWindow(target);
        if (PInvoke.GetForegroundWindow().Value == target.Value)
        {
            return true;
        }

        HWND current = PInvoke.GetForegroundWindow();
        uint currentThread = current.IsNull ? 0u : PInvoke.GetWindowThreadProcessId(current, null);
        uint thisThread = PInvoke.GetCurrentThreadId();

        if (currentThread != 0 && currentThread != thisThread
            && PInvoke.AttachThreadInput(thisThread, currentThread, true))
        {
            try
            {
                PInvoke.SetForegroundWindow(target);
            }
            finally
            {
                PInvoke.AttachThreadInput(thisThread, currentThread, false);
            }
        }

        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (PInvoke.GetForegroundWindow().Value == target.Value)
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return PInvoke.GetForegroundWindow().Value == target.Value;
    }
}
