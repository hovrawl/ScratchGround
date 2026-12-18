using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;

namespace ScratchGround;

/// <summary>Plain-text access to the Windows clipboard, for copy and paste in a <see cref="TextEditor"/> or app
/// code.</summary>
/// <remarks>Apart from a null argument, neither method throws: failures, including the clipboard being held open by
/// another program, come back as null or false.</remarks>
public sealed unsafe class WindowsTextClipboard : ITextClipboard
{
    private const uint UnicodeText = (uint)CLIPBOARD_FORMAT.CF_UNICODETEXT;

    /// <summary>Reads the clipboard's text.</summary>
    /// <returns>The text, with line endings as stored (usually "\r\n"); or null when the clipboard holds no text or
    /// can't be read right now.</returns>
    public string? ReadText()
    {
        try
        {
            if (!PInvoke.OpenClipboard(PInvoke.GetForegroundWindow()))
            {
                return null;
            }

            string? result = null;
            try
            {
                if (!PInvoke.IsClipboardFormatAvailable(UnicodeText))
                {
                    return null;
                }

                HANDLE handle = PInvoke.GetClipboardData(UnicodeText);
                if (handle.IsNull)
                {
                    return null;
                }

                HGLOBAL memory = new(handle.Value);
                nuint capacity = PInvoke.GlobalSize(memory) / sizeof(char);
                if (capacity == 0)
                {
                    return null;
                }

                char* source = (char*)PInvoke.GlobalLock(memory);
                if (source is null)
                {
                    return null;
                }

                try
                {
                    int limit = (int)Math.Min(capacity, (nuint)int.MaxValue);
                    int length = new ReadOnlySpan<char>(source, limit).IndexOf('\0');
                    if (length >= 0)
                    {
                        result = new string(source, 0, length);
                    }
                }
                finally
                {
                    if (!Unlock(memory))
                    {
                        result = null;
                    }
                }
            }
            finally
            {
                if (!PInvoke.CloseClipboard())
                {
                    result = null;
                }
            }

            return result;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Replaces the clipboard's contents with text. Line endings are converted to "\r\n" so other Windows
    /// apps paste it correctly.</summary>
    /// <param name="text">The text to copy; may be empty.</param>
    /// <returns>True when the text is on the clipboard; false when the clipboard couldn't be written right now (for
    /// example another program has it open).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    public bool TryWriteText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        HGLOBAL memory = default;
        try
        {
            string exported = text.ReplaceLineEndings("\r\n");
            nuint bytes = checked(((nuint)exported.Length + 1) * sizeof(char));
            memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, bytes);
            if (memory.IsNull)
            {
                return false;
            }

            char* destination = (char*)PInvoke.GlobalLock(memory);
            if (destination is null)
            {
                return false;
            }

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

            if (!unlocked || !PInvoke.OpenClipboard(PInvoke.GetForegroundWindow()))
            {
                return false;
            }

            bool written = false;
            try
            {
                if (PInvoke.EmptyClipboard() && !PInvoke.SetClipboardData(UnicodeText, new HANDLE(memory.Value)).IsNull)
                {
                    memory = default;
                    written = true;
                }
            }
            finally
            {
                if (!PInvoke.CloseClipboard())
                {
                    written = false;
                }
            }

            return written;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            if (!memory.IsNull)
            {
                PInvoke.GlobalFree(memory);
            }
        }
    }

    private static bool Unlock(HGLOBAL memory)
    {
        Marshal.SetLastPInvokeError(0);
        return PInvoke.GlobalUnlock(memory) || Marshal.GetLastPInvokeError() == 0;
    }
}