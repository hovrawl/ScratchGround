using System.ComponentModel;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround.Kit;

/// <summary>One line of a tray icon's menu.</summary>
/// <param name="Text">What it says; null for a separator line.</param>
/// <param name="OnClick">What it does when picked.</param>
/// <param name="IsChecked">Whether it shows a tick, asked each time the menu opens; null for never.</param>
public sealed record KitTrayMenuItem(string? Text, Action? OnClick = null, Func<bool>? IsChecked = null)
{
    /// <summary>A separator line.</summary>
    public static KitTrayMenuItem Separator { get; } = new(Text: null);
}

/// <summary>
/// An icon in the notification area with a menu, for apps that live in the background, such as the Bar, the Dock
/// and the Emoter. It owns a hidden message window, so it also tells the app when the displays or the system's
/// light or dark setting change.
/// </summary>
/// <remarks>
/// <para>Create it and call <see cref="RunMessageLoop"/> on the same thread (the app's main thread, or a thread of
/// its own); <see cref="PostQuit"/> ends the loop from anywhere. It puts the icon back when Explorer restarts.</para>
/// <para>The icon is the app's own (its .exe icon), or Windows' application icon when it has none.</para>
/// </remarks>
public sealed unsafe class KitTrayIcon : IDisposable
{
    private const uint IconId = 1;
    private const uint CallbackMessage = PInvoke.WM_APP + 30;
    private const uint ActivateMessage = PInvoke.WM_APP + 31;
    private const uint QuitMessage = PInvoke.WM_APP + 32;

    private static readonly Dictionary<nint, KitTrayIcon> Instances = [];
    private static uint taskbarCreatedMessage;

    private readonly string className = $"ScratchGround.Kit.Tray.{Guid.NewGuid():N}";
    private readonly string tooltip;
    private readonly IReadOnlyList<KitTrayMenuItem> menu;
    private HMODULE module;
    private HWND window;
    private bool classRegistered;
    private bool iconAdded;
    private bool disposed;

    /// <summary>Adds the icon.</summary>
    /// <param name="tooltip">What the icon says when hovered; up to 127 characters show.</param>
    /// <param name="menu">The menu a right-click opens, in order.</param>
    /// <exception cref="Win32Exception">Windows refused the window or the icon.</exception>
    public KitTrayIcon(string tooltip, IReadOnlyList<KitTrayMenuItem> menu)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tooltip);
        ArgumentNullException.ThrowIfNull(menu);
        this.tooltip = tooltip;
        this.menu = menu.ToArray();
        try
        {
            module = PInvoke.GetModuleHandle((PCWSTR)null);
            if (module.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Getting the module handle failed.");
            }

            if (taskbarCreatedMessage == 0)
            {
                fixed (char* name = "TaskbarCreated")
                {
                    taskbarCreatedMessage = PInvoke.RegisterWindowMessage(name);
                }
            }

            RegisterClass();
            window = CreateMessageWindow();
            Instances[(nint)window.Value] = this;
            AddIcon();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>A left click on the icon, or <see cref="PostActivate"/>; usually summons the app's window.</summary>
    public Action? OnActivate { get; init; }

    /// <summary>The displays changed: one was added or removed, or a resolution changed.</summary>
    public Action? OnDisplayChanged { get; init; }

    /// <summary>The system's light or dark setting may have changed; read it again with
    /// <c>WindowsUiSystem.ReadAppearance()</c>.</summary>
    public Action? OnAppearanceChanged { get; init; }

    /// <summary>Anything a handler threw; without it the exception is dropped, so the message loop keeps running.</summary>
    public Action<Exception>? OnError { get; init; }

    /// <summary>Runs <see cref="OnActivate"/> on the icon's thread, such as when a second launch asks the running
    /// copy to show itself. Safe from any thread.</summary>
    public void PostActivate() => Post(ActivateMessage);

    /// <summary>Ends <see cref="RunMessageLoop"/>. Safe from any thread.</summary>
    public void PostQuit() => Post(QuitMessage);

    /// <summary>Handles the icon's messages until <see cref="PostQuit"/>; call it on the thread that created the
    /// icon.</summary>
    public void RunMessageLoop()
    {
        MSG message;
        while (PInvoke.GetMessage(&message, default, 0, 0).Value > 0)
        {
            PInvoke.TranslateMessage(&message);
            PInvoke.DispatchMessage(&message);
        }
    }

    /// <summary>Removes the icon and its window. Call it on the thread that created the icon.</summary>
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

    private void Post(uint message)
    {
        HWND target = window;
        if (!disposed && !target.IsNull)
        {
            PInvoke.PostMessage(target, message, default, default);
        }
    }

    private void RegisterClass()
    {
        fixed (char* name = className)
        {
            var windowClass = new WNDCLASSW
            {
                lpfnWndProc = &WindowProc,
                hInstance = new HINSTANCE(module.Value),
                lpszClassName = name,
            };
            if (PInvoke.RegisterClass(&windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Registering the tray window class failed.");
            }
        }

        classRegistered = true;
    }

    private HWND CreateMessageWindow()
    {
        fixed (char* name = className)
        fixed (char* title = tooltip)
        {
            HWND created = PInvoke.CreateWindowEx(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW, name, title, WINDOW_STYLE.WS_POPUP,
                0, 0, 0, 0, default, default, new HINSTANCE(module.Value), null);
            if (created.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Creating the tray window failed.");
            }

            return created;
        }
    }

    private NOTIFYICONDATAW Data() => new()
    {
        cbSize = (uint)sizeof(NOTIFYICONDATAW),
        hWnd = window,
        uID = IconId,
    };

    private void AddIcon()
    {
        NOTIFYICONDATAW data = Data();
        data.uFlags = NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON | NOTIFY_ICON_DATA_FLAGS.NIF_TIP;
        data.uCallbackMessage = CallbackMessage;
        HICON own = PInvoke.LoadIcon(new HINSTANCE(module.Value), PInvoke.IDI_APPLICATION);
        data.hIcon = own.IsNull ? PInvoke.LoadIcon(default, PInvoke.IDI_APPLICATION) : own;
        int length = Math.Min(tooltip.Length, data.szTip.Length - 1);
        tooltip.AsSpan(0, length).CopyTo(data.szTip.AsSpan());
        data.szTip[length] = '\0';
        if (!PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, &data))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Adding the tray icon failed.");
        }

        iconAdded = true;
    }

    private void RemoveIcon()
    {
        if (!iconAdded)
        {
            return;
        }

        NOTIFYICONDATAW data = Data();
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, &data);
        iconAdded = false;
    }

    private void ShowMenu()
    {
        Point cursor = default;
        PInvoke.GetCursorPos(&cursor);
        HMENU popup = PInvoke.CreatePopupMenu();
        if (popup.IsNull)
        {
            return;
        }

        try
        {
            for (int index = 0; index < menu.Count; index++)
            {
                KitTrayMenuItem item = menu[index];
                if (item.Text is null)
                {
                    PInvoke.AppendMenu(popup, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);
                    continue;
                }

                MENU_ITEM_FLAGS flags = MENU_ITEM_FLAGS.MF_STRING |
                                        (item.IsChecked?.Invoke() == true ? MENU_ITEM_FLAGS.MF_CHECKED : MENU_ITEM_FLAGS.MF_UNCHECKED);
                fixed (char* text = item.Text)
                {
                    PInvoke.AppendMenu(popup, flags, (nuint)(index + 1), text);
                }
            }

            // The menu closes on a click elsewhere only while the icon's window is in the foreground.
            PInvoke.SetForegroundWindow(window);
            int picked = PInvoke.TrackPopupMenuEx(popup,
                (uint)(TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD | TRACK_POPUP_MENU_FLAGS.TPM_RIGHTBUTTON | TRACK_POPUP_MENU_FLAGS.TPM_BOTTOMALIGN),
                cursor.X, cursor.Y, window, null).Value;
            PInvoke.PostMessage(window, PInvoke.WM_NULL, default, default);
            if (picked > 0 && picked <= menu.Count)
            {
                menu[picked - 1].OnClick?.Invoke();
            }
        }
        finally
        {
            PInvoke.DestroyMenu(popup);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (!Instances.TryGetValue((nint)hwnd.Value, out KitTrayIcon? icon))
        {
            return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }

        try
        {
            if (message == CallbackMessage)
            {
                uint mouse = (uint)(lParam.Value & 0xFFFF);
                if (mouse == PInvoke.WM_LBUTTONUP)
                {
                    icon.OnActivate?.Invoke();
                }
                else if (mouse is PInvoke.WM_RBUTTONUP or PInvoke.WM_CONTEXTMENU)
                {
                    icon.ShowMenu();
                }

                return default;
            }

            switch (message)
            {
                case ActivateMessage:
                    icon.OnActivate?.Invoke();
                    return default;
                case QuitMessage:
                    PInvoke.PostMessage(hwnd, PInvoke.WM_QUIT, default, default);
                    return default;
                case PInvoke.WM_DISPLAYCHANGE:
                    icon.OnDisplayChanged?.Invoke();
                    return default;
                case PInvoke.WM_SETTINGCHANGE:
                    if (WindowsUiSystem.IsColorSchemeChange(lParam.Value))
                    {
                        icon.OnAppearanceChanged?.Invoke();
                    }

                    return default;
            }

            if (taskbarCreatedMessage != 0 && message == taskbarCreatedMessage)
            {
                icon.iconAdded = false;
                icon.AddIcon();
                return default;
            }
        }
        catch (Exception problem)
        {
            icon.OnError?.Invoke(problem);
            return default;
        }

        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }
}
