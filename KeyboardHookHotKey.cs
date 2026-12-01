using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// A hotkey taken with a low-level keyboard hook (<c>WH_KEYBOARD_LL</c>). It sees every key press before
/// hotkey registrations are processed, so it works (and takes the combination over) even when another
/// program has registered it with <c>RegisterHotKey</c>. Prefer <see cref="GlobalHotKey"/>; use this only
/// when registration fails.
/// </summary>
/// <remarks>
/// Costs: the hook procedure runs for every key press system-wide, so it only does a comparison and
/// returns; real work is posted to a hidden window and done on the UI thread. It does not see keys that
/// go to an elevated window unless this process is elevated. Windows removes a hook whose procedure is
/// too slow. Used on the UI thread only (the hook needs this thread's message loop). One instance at a
/// time. A chord with the Windows key injects a harmless key so releasing it does not open the Start menu.
/// </remarks>
internal sealed unsafe class KeyboardHookHotKey : IDisposable
{
    private const string ClassName = "ScratchGround.HookHotKey";
    private const uint PressedMessage = PInvoke.WM_APP + 2;

    // VK_E8 is an unassigned virtual key: pressing it counts as "another key" without doing anything.
    private const VIRTUAL_KEY MaskKey = (VIRTUAL_KEY)0xE8;

    // Marks the key presses we inject, so the hook can tell them from real ones.
    private static readonly nuint InjectedMarker = 0x53475348; // "SGSH"

    // Retained native callbacks: keep the delegates rooted.
    private static readonly HOOKPROC HookProcedure = HookProc;
    private static readonly WNDPROC WindowProcedure = WndProc;
    private static KeyboardHookHotKey? current;
    private static bool classRegistered;

    private readonly ChordTracker tracker;
    private readonly ChordModifiers required;
    private readonly int triggerKey;
    private readonly Action pressed;
    private HWND window;
    private HHOOK hook;

    public KeyboardHookHotKey(ChordModifiers modifiers, VIRTUAL_KEY key, Action pressed)
    {
        if (current is not null)
        {
            throw new InvalidOperationException("Only one keyboard hook hotkey can exist at a time.");
        }

        required = modifiers;
        triggerKey = (int)key;
        tracker = new ChordTracker(modifiers, triggerKey);
        this.pressed = pressed;

        try
        {
            HMODULE instance = FloatingWindows.Instance();
            EnsureClass(instance);
            window = CreateHiddenWindow(instance);
            current = this;

            hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, HookProcedure, new HINSTANCE(instance.Value), 0);

            if (hook.IsNull)
            {
                throw Native.LastError("Installing the keyboard hook failed.");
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
                lpfnWndProc = WindowProcedure,
                hInstance = instance,
                lpszClassName = className
            };

            if (PInvoke.RegisterClass(in windowClass) == 0)
            {
                throw Native.LastError("Registering the hook window class failed.");
            }
        }

        classRegistered = true;
    }

    /// <summary>A top-level window that is never shown: it only receives the posted "pressed" message.</summary>
    private static HWND CreateHiddenWindow(HMODULE instance)
    {
        fixed (char* className = ClassName)
        fixed (char* title = "ScratchGround keyboard hook")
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
                throw Native.LastError("Creating the hook window failed.");
            }

            return hidden;
        }
    }

    /// <summary>Runs on the UI thread for every key press and release in the session. Must return quickly.</summary>
    private static LRESULT HookProc(int code, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (code >= 0 && current is KeyboardHookHotKey hotKey)
            {
                var data = (KBDLLHOOKSTRUCT*)lParam.Value;

                // Ignore key presses injected by programs (including our own mask key).
                if ((data->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) == 0)
                {
                    uint message = (uint)wParam.Value;
                    bool isDown = message == PInvoke.WM_KEYDOWN || message == PInvoke.WM_SYSKEYDOWN;
                    bool isUp = message == PInvoke.WM_KEYUP || message == PInvoke.WM_SYSKEYUP;

                    if (isDown || isUp)
                    {
                        // The modifier state is only read for the trigger key: every other key returns at once.
                        ChordModifiers held = data->vkCode == (uint)hotKey.triggerKey
                            ? HeldModifiers()
                            : ChordModifiers.None;

                        KeyDecision decision = hotKey.tracker.OnKey((int)data->vkCode, isDown, held);

                        if (decision.Trigger)
                        {
                            if (decision.MaskStartMenu)
                            {
                                InjectMaskKey();
                            }

                            // Real work happens on the UI thread, outside this time-limited callback.
                            PInvoke.PostMessage(hotKey.window, PressedMessage, default, default);
                        }

                        if (decision.Swallow)
                        {
                            return new LRESULT(1);
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            FloatingWindows.ReportFailure(exception);
        }

        return PInvoke.CallNextHookEx(null, code, wParam, lParam);
    }

    private static ChordModifiers HeldModifiers()
    {
        ChordModifiers held = ChordModifiers.None;

        if (IsDown(VIRTUAL_KEY.VK_LWIN) || IsDown(VIRTUAL_KEY.VK_RWIN))
        {
            held |= ChordModifiers.Win;
        }

        if (IsDown(VIRTUAL_KEY.VK_CONTROL))
        {
            held |= ChordModifiers.Control;
        }

        if (IsDown(VIRTUAL_KEY.VK_MENU))
        {
            held |= ChordModifiers.Alt;
        }

        if (IsDown(VIRTUAL_KEY.VK_SHIFT))
        {
            held |= ChordModifiers.Shift;
        }

        return held;

        static bool IsDown(VIRTUAL_KEY key)
        {
            // The high bit is set while the key is down.
            return (PInvoke.GetAsyncKeyState((int)key) & 0x8000) != 0;
        }
    }

    /// <summary>Presses and releases an unassigned key, so a following Windows-key release is not a lone tap.</summary>
    private static void InjectMaskKey()
    {
        var inputs = new INPUT[2];

        for (int i = 0; i < inputs.Length; i++)
        {
            inputs[i].type = INPUT_TYPE.INPUT_KEYBOARD;
            inputs[i].Anonymous.ki = new KEYBDINPUT
            {
                wVk = MaskKey,
                dwFlags = i == 0 ? 0 : KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP,
                dwExtraInfo = InjectedMarker
            };
        }

        PInvoke.SendInput(inputs, sizeof(INPUT));
    }

    private static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (message == PressedMessage && current is KeyboardHookHotKey hotKey)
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
