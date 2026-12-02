using System.ComponentModel;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// A system-wide hotkey registered with <c>RegisterHotKey</c>. Windows posts <c>WM_HOTKEY</c> to a hidden
/// window owned by this object, so no keyboard hook is involved and nothing runs until the key is
/// pressed. Construction throws a <see cref="Win32Exception"/> if the combination cannot be registered
/// (error 1409 means another program or Windows itself already owns it).
/// </summary>
/// <remarks>Used on the UI thread only. Key repeat is suppressed.</remarks>
internal sealed unsafe class GlobalHotKey : IDisposable
{
    private const string ClassName = "ScratchGround.HotKey";
    private const int HotKeyId = 1;

    // Retained native callback: keep the delegate rooted.
    private static readonly WNDPROC Procedure = WndProc;
    private static readonly Dictionary<nint, GlobalHotKey> Instances = [];
    private static bool classRegistered;

    private readonly Action pressed;
    private HWND window;
    private bool registered;

    public GlobalHotKey(HOT_KEY_MODIFIERS modifiers, VIRTUAL_KEY key, Action pressed)
    {
        this.pressed = pressed;

        try
        {
            HMODULE instance = FloatingWindows.Instance();
            EnsureClass(instance);
            window = CreateHiddenWindow(instance);
            Instances[(nint)window.Value] = this;

            if (!PInvoke.RegisterHotKey(window, HotKeyId, modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, (uint)key))
            {
                throw Native.LastError("Registering the global hotkey failed.");
            }

            registered = true;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (registered)
        {
            PInvoke.UnregisterHotKey(window, HotKeyId);
            registered = false;
        }

        if (!window.IsNull)
        {
            Instances.Remove((nint)window.Value);
            PInvoke.DestroyWindow(window);
            window = default;
        }
    }

    private static void EnsureClass(HMODULE instance)
    {
        if (classRegistered)
        {
            return;
        }

        fixed (char* className = ClassName)
        {
            var windowClass = new WNDCLASSW
            {
                lpfnWndProc = Procedure,
                hInstance = instance,
                lpszClassName = className
            };

            if (PInvoke.RegisterClass(in windowClass) == 0)
            {
                throw Native.LastError("Registering the hotkey window class failed.");
            }
        }

        classRegistered = true;
    }

    /// <summary>A top-level window that is never shown: it only receives WM_HOTKEY.</summary>
    private static HWND CreateHiddenWindow(HMODULE instance)
    {
        fixed (char* className = ClassName)
        fixed (char* title = "ScratchGround hotkey")
        {
            HWND hidden = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
                className,
                title,
                WINDOW_STYLE.WS_POPUP,
                0,
                0,
                0,
                0,
                default,
                default,
                instance,
                null);

            if (hidden.IsNull)
            {
                throw Native.LastError("Creating the hotkey window failed.");
            }

            return hidden;
        }
    }

    private static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (message == PInvoke.WM_HOTKEY
                && Instances.TryGetValue((nint)window.Value, out GlobalHotKey? hotKey)
                && hotKey is not null)
            {
                hotKey.pressed();
                return default;
            }
        }
        catch (Exception exception)
        {
            FloatingWindows.ReportFailure(exception);
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
