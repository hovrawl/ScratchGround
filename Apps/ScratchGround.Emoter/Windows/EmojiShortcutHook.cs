using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround.Emoter.Windows;

internal sealed unsafe class EmojiShortcutHook : IDisposable
{
    private const uint TriggerMessage = PInvoke.WM_APP + 10;
    private const VIRTUAL_KEY MaskKey = (VIRTUAL_KEY)0xE8;
    internal const nuint InjectedMarker = 0x5347454D; // "SGEM"

    private static EmojiShortcutHook? current;

    private readonly string className = $"ScratchGround.Emoter.Hook.{Guid.NewGuid():N}";
    private readonly ChordState chordState = new();
    private readonly Action onTriggered;
    private readonly Action<Exception>? onError;
    private HMODULE module;
    private HWND window;
    private HHOOK hook;
    private bool classRegistered;
    private bool disposed;

    public EmojiShortcutHook(Action onTriggered, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(onTriggered);

        if (current is not null)
        {
            throw new InvalidOperationException("Only one EmojiShortcutHook instance can be active at a time.");
        }

        this.onTriggered = onTriggered;
        this.onError = onError;

        try
        {
            module = PInvoke.GetModuleHandle((PCWSTR)null);
            if (module.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Getting module handle failed.");
            }

            RegisterWindowClass();
            window = CreateHiddenWindow();
            current = this;

            hook = PInvoke.SetWindowsHookEx(
                WINDOWS_HOOK_ID.WH_KEYBOARD_LL,
                &HookProc,
                new HINSTANCE(module.Value),
                0);

            if (hook.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Installing WH_KEYBOARD_LL failed.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        if (!hook.IsNull)
        {
            PInvoke.UnhookWindowsHookEx(hook);
            hook = default;
        }

        if (ReferenceEquals(current, this))
        {
            current = null;
        }

        if (!window.IsNull)
        {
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
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Registering hook window class failed.");
            }
        }

        classRegistered = true;
    }

    private HWND CreateHiddenWindow()
    {
        fixed (char* name = className)
        fixed (char* title = "ScratchGround Emoter Hook")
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
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Creating hook hidden window failed.");
            }

            return hidden;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT HookProc(int code, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (code >= 0 && current is { } instance)
            {
                KBDLLHOOKSTRUCT* data = (KBDLLHOOKSTRUCT*)lParam.Value;
                bool isInjected = (data->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0
                    || data->dwExtraInfo == InjectedMarker;

                uint message = (uint)wParam.Value;
                bool isDown = message == PInvoke.WM_KEYDOWN || message == PInvoke.WM_SYSKEYDOWN;
                bool isUp = message == PInvoke.WM_KEYUP || message == PInvoke.WM_SYSKEYUP;

                if (isDown || isUp)
                {
                    int vk = (int)data->vkCode;
                    HookModifiers held = !isInjected && ChordState.IsEmojiTriggerKey(vk)
                        ? QueryHeldModifiers()
                        : HookModifiers.None;

                    ChordDecision decision = instance.chordState.OnKey(vk, isDown, held, isInjected);

                    if (decision.Trigger)
                    {
                        if (decision.MaskStartMenu)
                        {
                            InjectMaskKey();
                        }

                        PInvoke.PostMessage(instance.window, TriggerMessage, default, default);
                    }

                    if (decision.Swallow)
                    {
                        return new LRESULT(1);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            current?.onError?.Invoke(ex);
        }

        return PInvoke.CallNextHookEx(default, code, wParam, lParam);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (message == TriggerMessage && current is { } instance && hwnd.Value == instance.window.Value)
            {
                instance.onTriggered();
                return default;
            }
        }
        catch (Exception ex)
        {
            current?.onError?.Invoke(ex);
            return default;
        }

        return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
    }

    private static HookModifiers QueryHeldModifiers()
    {
        HookModifiers held = HookModifiers.None;

        if (IsKeyDown(VIRTUAL_KEY.VK_LWIN) || IsKeyDown(VIRTUAL_KEY.VK_RWIN))
        {
            held |= HookModifiers.Win;
        }

        if (IsKeyDown(VIRTUAL_KEY.VK_CONTROL))
        {
            held |= HookModifiers.Control;
        }

        if (IsKeyDown(VIRTUAL_KEY.VK_MENU))
        {
            held |= HookModifiers.Alt;
        }

        if (IsKeyDown(VIRTUAL_KEY.VK_SHIFT))
        {
            held |= HookModifiers.Shift;
        }

        return held;
    }

    private static bool IsKeyDown(VIRTUAL_KEY key) =>
        (PInvoke.GetAsyncKeyState((int)key) & 0x8000) != 0;

    private static void InjectMaskKey()
    {
        INPUT* inputs = stackalloc INPUT[2];
        inputs[0] = new INPUT
        {
            type = INPUT_TYPE.INPUT_KEYBOARD,
            Anonymous = new INPUT._Anonymous_e__Union
            {
                ki = new KEYBDINPUT
                {
                    wVk = MaskKey,
                    dwFlags = 0,
                    dwExtraInfo = InjectedMarker
                }
            }
        };
        inputs[1] = new INPUT
        {
            type = INPUT_TYPE.INPUT_KEYBOARD,
            Anonymous = new INPUT._Anonymous_e__Union
            {
                ki = new KEYBDINPUT
                {
                    wVk = MaskKey,
                    dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP,
                    dwExtraInfo = InjectedMarker
                }
            }
        };

        PInvoke.SendInput(2, inputs, sizeof(INPUT));
    }
}
