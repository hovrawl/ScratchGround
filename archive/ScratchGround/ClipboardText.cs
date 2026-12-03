using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;

namespace ScratchGround;

internal static unsafe class ClipboardText
{
    private const uint UnicodeText = (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT;

    public static bool TryWrite(string text)
    {
        try
        {
            HWND owner = PInvoke.GetForegroundWindow();
            if (owner.IsNull)
            {
                Log("No foreground window for clipboard ownership.");
                return false;
            }

            string exported = text.ReplaceLineEndings("\r\n");
            nuint bytes = checked(((nuint)exported.Length + 1) * sizeof(char));
            HGLOBAL memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, bytes);
            if (memory.IsNull)
                return Failed("GlobalAlloc");

            try
            {
                char* destination = (char*)PInvoke.GlobalLock(memory);
                if (destination is null)
                    return Failed("GlobalLock");

                bool unlocked;
                try
                {
                    exported.AsSpan().CopyTo(new Span<char>(destination, exported.Length));
                    destination[exported.Length] = '\0';
                }
                finally
                {
                    unlocked = Unlock(memory);
                }

                if (!unlocked)
                    return false;

                if (!PInvoke.OpenClipboard(owner))
                    return Failed("OpenClipboard");

                bool written = false;
                try
                {
                    if (!PInvoke.EmptyClipboard())
                        Failed("EmptyClipboard");
                    else if (PInvoke.SetClipboardData(UnicodeText, new HANDLE(memory.Value)).IsNull)
                        Failed("SetClipboardData");
                    else
                    {
                        // The clipboard now owns this allocation, even after CloseClipboard.
                        memory = default;
                        written = true;
                    }
                }
                finally
                {
                    if (!PInvoke.CloseClipboard())
                    {
                        Failed("CloseClipboard");
                        written = false;
                    }
                }

                return written;
            }
            finally
            {
                if (!memory.IsNull && !PInvoke.GlobalFree(memory).IsNull)
                    Failed("GlobalFree");
            }
        }
        catch (Exception exception)
        {
            Log($"Write failed: {exception.Message}");
            return false;
        }
    }

    public static string? Read()
    {
        try
        {
            if (!PInvoke.OpenClipboard(PInvoke.GetForegroundWindow()))
            {
                Failed("OpenClipboard");
                return null;
            }

            string? result = null;
            try
            {
                result = ReadOpened();
            }
            finally
            {
                if (!PInvoke.CloseClipboard())
                {
                    Failed("CloseClipboard");
                    result = null;
                }
            }

            return result;
        }
        catch (Exception exception)
        {
            Log($"Read failed: {exception.Message}");
            return null;
        }
    }

    private static string? ReadOpened()
    {
        if (!PInvoke.IsClipboardFormatAvailable(UnicodeText))
        {
            Log("Unicode text is unavailable.");
            return null;
        }

        HANDLE handle = PInvoke.GetClipboardData(UnicodeText);
        if (handle.IsNull)
        {
            Failed("GetClipboardData");
            return null;
        }

        // Borrowed from the clipboard: unlock after reading, but never free it.
        HGLOBAL memory = new(handle.Value);
        nuint capacity = PInvoke.GlobalSize(memory) / sizeof(char);
        if (capacity == 0)
        {
            Log("Clipboard text has no readable UTF-16 buffer.");
            return null;
        }

        char* source = (char*)PInvoke.GlobalLock(memory);
        if (source is null)
        {
            Failed("GlobalLock");
            return null;
        }

        string? result = null;
        try
        {
            int limit = (int)Math.Min(capacity, (nuint)int.MaxValue);
            int length = new ReadOnlySpan<char>(source, limit).IndexOf('\0');
            if (length < 0)
                Log("Clipboard text is unterminated or too large.");
            else
                result = new string(source, 0, length);
        }
        finally
        {
            if (!Unlock(memory))
                result = null;
        }

        return result;
    }

    private static bool Unlock(HGLOBAL memory)
    {
        // Zero also means success when the lock count reaches zero.
        Marshal.SetLastPInvokeError(0);
        if (PInvoke.GlobalUnlock(memory) || Marshal.GetLastPInvokeError() == 0)
            return true;

        return Failed("GlobalUnlock");
    }

    private static bool Failed(string operation)
    {
        int error = Marshal.GetLastPInvokeError();
        Log($"{operation} failed (Win32 {error}).");
        return false;
    }

    private static void Log(string message)
    {
        try
        {
            Console.Error.WriteLine($"Clipboard: {message}");
        }
        catch (Exception)
        {
            // A closed console must not turn a clipboard failure into an app failure.
        }
    }
}
