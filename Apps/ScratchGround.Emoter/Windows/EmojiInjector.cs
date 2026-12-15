using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;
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

internal readonly record struct PasteInputStep(
    ushort VirtualKey,
    bool IsKeyUp,
    nuint ExtraInfo);

internal static unsafe class EmojiInjector
{
    private const uint UnicodeTextFormat = (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT;
    private const int ClipboardRestoreDelayMs = 200;

    private static readonly Lock ClipboardRestoreLock = new();
    private static bool hasPendingRestore;
    private static uint pendingRestoreSequence;
    private static bool hasSavedOriginalText;
    private static string? savedOriginalClipboardText;

    private static uint formatExcludeFromHistory;
    private static uint formatExcludeFromCloud;
    private static uint formatExcludeFromMonitor;
    private static bool exclusionFormatsInitialized;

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

    public static INPUT[] BuildPasteInputs()
    {
        return
        [
            CreateKeyInput(VIRTUAL_KEY.VK_CONTROL, isKeyUp: false),
            CreateKeyInput(VIRTUAL_KEY.VK_V, isKeyUp: false),
            CreateKeyInput(VIRTUAL_KEY.VK_V, isKeyUp: true),
            CreateKeyInput(VIRTUAL_KEY.VK_CONTROL, isKeyUp: true)
        ];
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

    internal static PasteInputStep[] DescribePasteInputs()
    {
        INPUT[] inputs = BuildPasteInputs();
        PasteInputStep[] steps = new PasteInputStep[inputs.Length];
        for (int i = 0; i < inputs.Length; i++)
        {
            KEYBDINPUT ki = inputs[i].Anonymous.ki;
            steps[i] = new PasteInputStep(
                VirtualKey: (ushort)ki.wVk,
                IsKeyUp: (ki.dwFlags & KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP) != 0,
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
            if (TryWriteTransientClipboard(emoji, out uint sequenceNumber, out bool hadPreviousText, out string? previousText))
            {
                lock (ClipboardRestoreLock)
                {
                    if (!hasPendingRestore)
                    {
                        hasSavedOriginalText = hadPreviousText;
                        savedOriginalClipboardText = previousText;
                    }

                    hasPendingRestore = true;
                    pendingRestoreSequence = sequenceNumber;
                }

                INPUT[] inputs = BuildPasteInputs();
                fixed (INPUT* ptr = inputs)
                {
                    uint sent = PInvoke.SendInput((uint)inputs.Length, ptr, sizeof(INPUT));
                    if (sent == (uint)inputs.Length)
                    {
                        ScheduleClipboardRestore(sequenceNumber);
                        return EmojiInsertOutcome.Injected;
                    }
                }

                // SendInput was blocked (e.g. UIPI on an elevated target): keep the emoji on the clipboard for manual Ctrl+V.
                lock (ClipboardRestoreLock)
                {
                    hasPendingRestore = false;
                    hasSavedOriginalText = false;
                    savedOriginalClipboardText = null;
                }

                return EmojiInsertOutcome.CopiedFallback;
            }
        }

        return fallbackClipboard.TryWriteText(emoji)
            ? EmojiInsertOutcome.CopiedFallback
            : EmojiInsertOutcome.Failed;
    }

    private static INPUT CreateKeyInput(VIRTUAL_KEY key, bool isKeyUp) =>
        new()
        {
            type = INPUT_TYPE.INPUT_KEYBOARD,
            Anonymous = new INPUT._Anonymous_e__Union
            {
                ki = new KEYBDINPUT
                {
                    wVk = key,
                    wScan = 0,
                    dwFlags = isKeyUp ? KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP : default,
                    dwExtraInfo = EmojiShortcutHook.InjectedMarker
                }
            }
        };

    private static void ScheduleClipboardRestore(uint expectedSequence)
    {
        _ = Task.Delay(ClipboardRestoreDelayMs).ContinueWith(
            static (_, state) => RestoreClipboardIfUnchanged((uint)state!),
            expectedSequence,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void RestoreClipboardIfUnchanged(uint expectedSequence)
    {
        string? textToRestore = null;
        bool shouldRestore = false;
        lock (ClipboardRestoreLock)
        {
            if (!hasPendingRestore || pendingRestoreSequence != expectedSequence)
            {
                return;
            }

            hasPendingRestore = false;
            shouldRestore = hasSavedOriginalText;
            textToRestore = savedOriginalClipboardText;
            hasSavedOriginalText = false;
            savedOriginalClipboardText = null;
        }

        if (shouldRestore && textToRestore is not null &&
            PInvoke.GetClipboardSequenceNumber() == expectedSequence)
        {
            TryWriteTransientClipboard(textToRestore, out _, out _, out _);
        }
    }

    private static bool TryWriteTransientClipboard(
        string text,
        out uint sequenceNumber,
        out bool hadPreviousText,
        out string? previousText)
    {
        sequenceNumber = 0;
        hadPreviousText = false;
        previousText = null;

        EnsureExclusionFormats();

        if (!TryOpenClipboardWithRetry())
        {
            return false;
        }

        bool written = false;
        try
        {
            hadPreviousText = TryReadClipboardTextLocked(out previousText);

            if (!PInvoke.EmptyClipboard())
            {
                return false;
            }

            if (!TrySetUnicodeTextLocked(text))
            {
                return false;
            }

            TrySetZeroDwordFormatLocked(formatExcludeFromHistory);
            TrySetZeroDwordFormatLocked(formatExcludeFromCloud);
            TrySetZeroDwordFormatLocked(formatExcludeFromMonitor);
            written = true;
        }
        finally
        {
            if (!PInvoke.CloseClipboard())
            {
                written = false;
            }
        }

        if (written)
        {
            sequenceNumber = PInvoke.GetClipboardSequenceNumber();
        }

        return written;
    }

    private static bool TryOpenClipboardWithRetry()
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            if (PInvoke.OpenClipboard(HWND.Null))
            {
                return true;
            }

            Thread.Sleep(5);
        }

        return false;
    }

    private static bool TryReadClipboardTextLocked(out string? text)
    {
        text = null;
        if (!PInvoke.IsClipboardFormatAvailable(UnicodeTextFormat))
        {
            return false;
        }

        HANDLE handle = PInvoke.GetClipboardData(UnicodeTextFormat);
        if (handle.IsNull)
        {
            return false;
        }

        HGLOBAL memory = new(handle.Value);
        nuint capacity = PInvoke.GlobalSize(memory) / sizeof(char);
        if (capacity == 0)
        {
            return false;
        }

        char* source = (char*)PInvoke.GlobalLock(memory);
        if (source is null)
        {
            return false;
        }

        try
        {
            int limit = (int)Math.Min(capacity, (nuint)int.MaxValue);
            int length = new ReadOnlySpan<char>(source, limit).IndexOf('\0');
            if (length >= 0)
            {
                text = new string(source, 0, length);
                return true;
            }

            return false;
        }
        finally
        {
            UnlockGlobal(memory);
        }
    }

    private static bool TrySetUnicodeTextLocked(string text)
    {
        nuint bytes = checked(((nuint)text.Length + 1) * sizeof(char));
        HGLOBAL memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, bytes);
        if (memory.IsNull)
        {
            return false;
        }

        try
        {
            char* destination = (char*)PInvoke.GlobalLock(memory);
            if (destination is null)
            {
                return false;
            }

            try
            {
                text.AsSpan().CopyTo(new Span<char>(destination, text.Length));
                destination[text.Length] = '\0';
            }
            finally
            {
                UnlockGlobal(memory);
            }

            if (PInvoke.SetClipboardData(UnicodeTextFormat, new HANDLE(memory.Value)).IsNull)
            {
                return false;
            }

            memory = default;
            return true;
        }
        finally
        {
            if (!memory.IsNull)
            {
                PInvoke.GlobalFree(memory);
            }
        }
    }

    private static void TrySetZeroDwordFormatLocked(uint format)
    {
        if (format == 0)
        {
            return;
        }

        HGLOBAL memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, sizeof(uint));
        if (memory.IsNull)
        {
            return;
        }

        try
        {
            uint* destination = (uint*)PInvoke.GlobalLock(memory);
            if (destination is null)
            {
                return;
            }

            try
            {
                *destination = 0;
            }
            finally
            {
                UnlockGlobal(memory);
            }

            if (!PInvoke.SetClipboardData(format, new HANDLE(memory.Value)).IsNull)
            {
                memory = default;
            }
        }
        finally
        {
            if (!memory.IsNull)
            {
                PInvoke.GlobalFree(memory);
            }
        }
    }

    private static void EnsureExclusionFormats()
    {
        if (exclusionFormatsInitialized)
        {
            return;
        }

        formatExcludeFromHistory = RegisterFormat("CanIncludeInClipboardHistory");
        formatExcludeFromCloud = RegisterFormat("CanUploadToCloudClipboard");
        formatExcludeFromMonitor = RegisterFormat("ExcludeClipboardContentFromMonitorProcessing");
        exclusionFormatsInitialized = true;
    }

    private static uint RegisterFormat(string name)
    {
        fixed (char* ptr = name)
        {
            return PInvoke.RegisterClipboardFormat(ptr);
        }
    }

    private static void UnlockGlobal(HGLOBAL memory)
    {
        Marshal.SetLastPInvokeError(0);
        _ = PInvoke.GlobalUnlock(memory);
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
