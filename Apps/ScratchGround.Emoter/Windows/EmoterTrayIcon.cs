using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround.Emoter.Windows;

internal sealed unsafe class EmoterTrayIcon : IDisposable
{
    private const uint IconId = 1;
    private const uint CallbackMessage = PInvoke.WM_APP + 20;
    private const uint ExternalSummonMessage = PInvoke.WM_APP + 21;
    private const int OpenCommand = 1;
    private const int SettingsCommand = 2;
    private const int QuitCommand = 3;

    private static readonly Dictionary<nint, EmoterTrayIcon> Instances = [];
    private static uint taskbarCreatedMessage;

    private readonly string className = $"ScratchGround.Emoter.Tray.{Guid.NewGuid():N}";
    private readonly string tooltip;
    private readonly Action onOpen;
    private readonly Action onSettings;
    private readonly Action onQuit;
    private readonly Action<Exception>? onError;
    private HMODULE module;
    private HWND window;
    private bool classRegistered;
    private bool iconAdded;
    private bool disposed;

    public EmoterTrayIcon(
        string tooltip,
        Action onOpen,
        Action onSettings,
        Action onQuit,
        Action<Exception>? onError = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tooltip);
        ArgumentNullException.ThrowIfNull(onOpen);
        ArgumentNullException.ThrowIfNull(onSettings);
        ArgumentNullException.ThrowIfNull(onQuit);

        this.tooltip = tooltip;
        this.onOpen = onOpen;
        this.onSettings = onSettings;
        this.onQuit = onQuit;
        this.onError = onError;

        try
        {
            module = PInvoke.GetModuleHandle((PCWSTR)null);
            if (module.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Getting module handle failed.");
            }

            if (taskbarCreatedMessage == 0)
            {
                fixed (char* msg = "TaskbarCreated")
                {
                    taskbarCreatedMessage = PInvoke.RegisterWindowMessage(msg);
                }
            }

            RegisterWindowClass();
            window = CreateHiddenWindow();
            Instances[(nint)window.Value] = this;
            AddIcon();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void PostExternalSummon()
    {
        HWND target = window;
        if (!disposed && !target.IsNull)
        {
            PInvoke.PostMessage(target, ExternalSummonMessage, default, default);
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        RemoveIcon();

        if (!window.IsNull)
        {
            Instances.Remove((nint)window.Value);
            PInvoke.DestroyWindow(window);
            window = default;
        }

        if (classRegistered && !module.IsNull)
        {
            fixed (char* name = className)
            {
                PInvoke.UnregisterClass(name, new HINSTANCE(module.Value));
            }

            classRegistered = false;
        }
    }

    private void RegisterWindowClass()
    {
        fixed (char* name = className)
        {
            WNDCLASSW wndClass = new()
            {
                lpfnWndProc = &WndProc,
                hInstance = new HINSTANCE(module.Value),
                lpszClassName = name
            };

            if (PInvoke.RegisterClass(&wndClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Registering tray window class failed.");
            }
        }

        classRegistered = true;
    }

    private HWND CreateHiddenWindow()
    {
        fixed (char* name = className)
        fixed (char* title = "ScratchGround Emoter Tray")
        {
            HWND hidden = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_TOOLWINDOW,
                name,
                title,
                WINDOW_STYLE.WS_POPUP,
                0,
                0,
                0,
                0,
                default,
                default,
                new HINSTANCE(module.Value),
                null);

            if (hidden.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Creating tray hidden window failed.");
            }

            return hidden;
        }
    }

    private NOTIFYICONDATAW BuildData() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = window,
        uID = IconId
    };

    private HICON LoadTrayIcon()
    {
        int width = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        int height = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CYSMICON);
        HANDLE handle = PInvoke.LoadImage(
            new HINSTANCE(module.Value),
            PInvoke.IDI_APPLICATION,
            GDI_IMAGE_TYPE.IMAGE_ICON,
            width,
            height,
            IMAGE_FLAGS.LR_SHARED);
        return handle.IsNull
            ? PInvoke.LoadIcon(default, PInvoke.IDI_APPLICATION)
            : new HICON(handle.Value);
    }

    private void AddIcon()
    {
        NOTIFYICONDATAW data = BuildData();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE
            | NOTIFY_ICON_DATA_FLAGS.NIF_ICON
            | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = LoadTrayIcon();

        int maxChars = Math.Min(tooltip.Length, data.szTip.Length - 1);
        tooltip.AsSpan(0, maxChars).CopyTo(data.szTip.AsSpan());
        data.szTip[maxChars] = '\0';

        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Adding system tray icon failed.");
        }

        iconAdded = true;
    }

    private void RemoveIcon()
    {
        if (!iconAdded)
        {
            return;
        }

        NOTIFYICONDATAW data = BuildData();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
        iconAdded = false;
    }

    private void ShowContextMenu()
    {
        Point cursor = default;
        PInvoke.GetCursorPos(&cursor);

        HMENU menu = PInvoke.CreatePopupMenu();
        if (menu.IsNull)
        {
            return;
        }

        try
        {
            fixed (char* openText = "Open")
            fixed (char* settingsText = "Settings")
            fixed (char* quitText = "Quit")
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, OpenCommand, openText);
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, SettingsCommand, settingsText);
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, QuitCommand, quitText);
            }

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

            PInvoke.PostMessage(window, PInvoke.WM_NULL, default, default);

            if (command == OpenCommand)
            {
                onOpen();
            }
            else if (command == SettingsCommand)
            {
                onSettings();
            }
            else if (command == QuitCommand)
            {
                onQuit();
            }
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (Instances.TryGetValue((nint)hwnd.Value, out EmoterTrayIcon? icon))
            {
                if (message == CallbackMessage)
                {
                    uint mouseMessage = (uint)(lParam.Value & 0xFFFF);
                    if (mouseMessage == PInvoke.WM_LBUTTONUP)
                    {
                        icon.onOpen();
                    }
                    else if (mouseMessage == PInvoke.WM_RBUTTONUP || mouseMessage == PInvoke.WM_CONTEXTMENU)
                    {
                        icon.ShowContextMenu();
                    }

                    return default;
                }

                if (message == ExternalSummonMessage)
                {
                    icon.onOpen();
                    return default;
                }

                if (taskbarCreatedMessage != 0 && message == taskbarCreatedMessage)
                {
                    icon.iconAdded = false;
                    icon.AddIcon();
                    return default;
                }
            }
        }
        catch (Exception ex)
        {
            if (Instances.TryGetValue((nint)hwnd.Value, out EmoterTrayIcon? icon))
            {
                icon.onError?.Invoke(ex);
            }

            return default;
        }

        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }
}
