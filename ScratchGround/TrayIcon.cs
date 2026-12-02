using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// A notification-area icon whose right-click menu has a single Close command. Windows (not the
/// application) calls back through a hidden window, so the icon works even when the bar itself is a
/// non-activating, click-through window that cannot take keyboard focus.
/// </summary>
/// <remarks>
/// The icon is the system's generic application icon for now. It is removed on dispose and added
/// again if Explorer restarts. Used on the UI thread only. Keyboard activation of the icon (the
/// context-menu key) is not handled.
/// </remarks>
internal sealed unsafe class TrayIcon : IDisposable
{
    private const string ClassName = "ScratchGround.TrayIcon";
    private const uint IconId = 1;
    private const int CloseCommand = 1;

    // The shell calls back with this message; the low word of lParam is the mouse message.
    private const uint CallbackMessage = PInvoke.WM_APP + 1;

    // Retained native callback: keep the delegate rooted.
    private static readonly WNDPROC Procedure = WndProc;
    private static readonly Dictionary<nint, TrayIcon> Instances = [];
    private static bool classRegistered;
    private static uint taskbarCreatedMessage;

    private readonly string tooltip;
    private readonly Action close;
    private HWND window;
    private bool added;

    public TrayIcon(string tooltip, Action close)
    {
        this.tooltip = tooltip;
        this.close = close;

        try
        {
            HMODULE instance = PInvoke.GetModuleHandle((PCWSTR)null);

            if (instance.IsNull)
            {
                throw Native.LastError("Getting the module handle failed.");
            }

            EnsureClass(instance);
            window = CreateHiddenWindow(instance);
            Instances[(nint)window.Value] = this;
            AddIcon();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        RemoveIcon();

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

        // Explorer broadcasts this when it restarts; the icon must be added again.
        taskbarCreatedMessage = PInvoke.RegisterWindowMessage("TaskbarCreated");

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
                throw Native.LastError("Registering the tray window class failed.");
            }
        }

        classRegistered = true;
    }

    /// <summary>A top-level window that is never shown: it only receives the shell's callbacks.</summary>
    private static HWND CreateHiddenWindow(HMODULE instance)
    {
        fixed (char* className = ClassName)
        fixed (char* title = "ScratchGround tray")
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
                throw Native.LastError("Creating the tray window failed.");
            }

            return hidden;
        }
    }

    private NOTIFYICONDATAW BuildData()
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = window,
            uID = IconId
        };

        return data;
    }

    private void AddIcon()
    {
        NOTIFYICONDATAW data = BuildData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = PInvoke.LoadIcon(default, PInvoke.IDI_APPLICATION);
        tooltip.AsSpan().CopyTo(data.szTip.AsSpan());

        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data))
        {
            throw Native.LastError("Adding the tray icon failed.");
        }

        added = true;
    }

    private void RemoveIcon()
    {
        if (!added)
        {
            return;
        }

        NOTIFYICONDATAW data = BuildData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);
        added = false;
    }

    /// <summary>Shows the Close menu at the cursor and runs the chosen command.</summary>
    private void ShowMenu()
    {
        PInvoke.GetCursorPos(out Point cursor);

        HMENU menu = PInvoke.CreatePopupMenu();

        try
        {
            fixed (char* text = "Close")
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, CloseCommand, text);
            }

            // Without this, the menu does not close when the user clicks elsewhere.
            PInvoke.SetForegroundWindow(window);

            int command = PInvoke.TrackPopupMenuEx(
                menu,
                (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD
                    | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON
                    | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN),
                cursor.X,
                cursor.Y,
                window,
                null).Value;

            // Documented companion to TrackPopupMenu for notification-area menus.
            PInvoke.PostMessage(window, PInvoke.WM_NULL, default, default);

            if (command == CloseCommand)
            {
                close();
            }
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    private static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (Instances.TryGetValue((nint)window.Value, out TrayIcon? icon) && icon is not null)
            {
                if (message == CallbackMessage)
                {
                    uint mouseMessage = (uint)(lParam.Value & 0xFFFF);

                    if (mouseMessage == PInvoke.WM_RBUTTONUP || mouseMessage == PInvoke.WM_CONTEXTMENU)
                    {
                        icon.ShowMenu();
                    }

                    return default;
                }

                if (message == taskbarCreatedMessage)
                {
                    icon.added = false;
                    icon.AddIcon();
                    return default;
                }
            }
        }
        catch (Exception exception)
        {
            // Never let a managed exception escape a native callback; report it and carry on.
            Console.WriteLine($"Tray icon: {exception.Message}");
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
