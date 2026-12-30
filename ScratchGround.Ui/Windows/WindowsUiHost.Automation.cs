using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

// What ScratchGround.Testing.Windows needs to use a running window: a way onto its thread, input as the messages Windows
// would send, and a picture of the frame on screen. None of it runs unless StartAutomation is called.
public sealed unsafe partial class WindowsUiHost
{
    private const uint AutomationMessageOffset = 4;

    private readonly ConcurrentQueue<(Action Action, TaskCompletionSource Done)> automatedWork = new();
    private TaskCompletionSource? automationReady;
    private Action<ElementFrame>? arrangedWatcher;
    private UiAppearance? automatedAppearance;
    private bool softwareRendering;
    private bool automating;

    internal string AutomationName => options.Title;
    internal ElementFrame? PresentedFrame => frameCore.Frame;
    internal bool IsAnimating => callbacks?.HasActiveAnimations?.Invoke() == true;
    internal bool IsFramePending => Volatile.Read(ref invalidationPosted) != 0 || renderer?.HasPendingAtlasWork == true;
    internal Exception? StoppedBy => callbackFailure;

    internal void WatchArranged(Action<ElementFrame>? arranged) => arrangedWatcher = arranged;

    /// <summary>Hands the window over to a test. Call it before <see cref="Run"/>. From then on the mouse, keyboard and
    /// focus of whoever is at the computer are left out, so a test runs the same on a machine in use.</summary>
    /// <param name="colorScheme">The system's light or dark choice, as the app is to see it.</param>
    /// <returns>A task that completes when the window runs.</returns>
    internal Task StartAutomation(UiColorScheme colorScheme)
    {
        automationReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        automatedAppearance = new UiAppearance(colorScheme);
        softwareRendering = true;
        windowActive = true;
        return automationReady.Task;
    }

    /// <summary>Runs something on the window's thread, from any thread, once the messages already waiting for the window
    /// are handled.</summary>
    /// <returns>A task that completes when it has run. It never completes if the window closes first.</returns>
    internal Task AutomateAsync(Action action)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        automatedWork.Enqueue((action, done));
        HWND hwnd = window;
        if (!hwnd.IsNull)
        {
            PInvoke.PostMessage(hwnd, PInvoke.WM_APP + AutomationMessageOffset, default, default);
        }

        return done.Task;
    }

    /// <summary>Moves, presses or releases the mouse at a point in the window, in physical pixels.</summary>
    /// <param name="down">Whether the button goes down or up, or null to move.</param>
    internal void AutomateMouse(int x, int y, UiPointerButton button, bool? down, bool shift, bool control, bool alt)
    {
        HoldKeys(shift, control, alt);
        uint message = (button, down) switch
        {
            (_, null) => PInvoke.WM_MOUSEMOVE,
            (UiPointerButton.Secondary, true) => PInvoke.WM_RBUTTONDOWN,
            (UiPointerButton.Secondary, false) => PInvoke.WM_RBUTTONUP,
            (UiPointerButton.Middle, true) => PInvoke.WM_MBUTTONDOWN,
            (UiPointerButton.Middle, false) => PInvoke.WM_MBUTTONUP,
            (_, true) => PInvoke.WM_LBUTTONDOWN,
            _ => PInvoke.WM_LBUTTONUP
        };
        WindowProcedure(window, message, default, Position(x, y));
    }

    internal void AutomateWheel(int x, int y, int delta, bool horizontal, bool shift, bool control, bool alt)
    {
        HoldKeys(shift, control, alt);
        // Windows gives the wheel's place on the desktop.
        WindowProcedure(window, horizontal ? PInvoke.WM_MOUSEHWHEEL : PInvoke.WM_MOUSEWHEEL,
            new WPARAM((nuint)(uint)(delta << 16)), Position(bounds.X + x, bounds.Y + y));
    }

    /// <summary>Presses or releases a key. As from a keyboard, Windows turns a press into the text it types, by the
    /// current keyboard layout.</summary>
    internal void AutomateKey(UiKey key, bool down, bool repeat, bool shift, bool control, bool alt)
    {
        HoldKeys(shift, control, alt);
        VIRTUAL_KEY virtualKey = WindowsUiKeys.ToVirtualKey(Enum.Parse<WindowsUiKey>(key.ToString()));
        uint scan = PInvoke.MapVirtualKey((uint)virtualKey, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC);
        uint details = 1 | scan << 16 | (alt ? 1u << 29 : 0) | (repeat || !down ? 1u << 30 : 0) | (down ? 0 : 1u << 31);
        bool system = alt && !control;
        var message = new MSG
        {
            hwnd = window,
            message = down ? system ? PInvoke.WM_SYSKEYDOWN : PInvoke.WM_KEYDOWN
                : system ? PInvoke.WM_SYSKEYUP : PInvoke.WM_KEYUP,
            wParam = new WPARAM((nuint)(uint)virtualKey),
            lParam = new LPARAM(unchecked((nint)(int)details))
        };
        PInvoke.TranslateMessage(in message);
        PInvoke.DispatchMessage(in message);
    }

    /// <summary>Enters text no key was pressed for, as an input method does.</summary>
    internal void AutomateText(string text)
    {
        HoldKeys(false, false, false);
        foreach (char unit in text)
        {
            WindowProcedure(window, PInvoke.WM_CHAR, new WPARAM(unit), default);
        }
    }

    internal void AutomateAppearance(UiColorScheme colorScheme)
    {
        automatedAppearance = new UiAppearance(colorScheme);
        appearance = automatedAppearance.Value;
        Invalidate();
    }

    /// <summary>Draws the frame on screen again into a picture, with the window's border and without its shadow.</summary>
    /// <returns>Rows of RGBA bytes.</returns>
    internal byte[] AutomatedPicture(out int width, out int height)
    {
        (width, height) = (bounds.Width, bounds.Height);
        do
        {
            // Glyphs are made a few at a time to keep a window smooth; a picture wants all of them.
            if (!renderer!.PrepareEncoded(frameCore.EncodedCommands, dpi))
            {
                throw new InvalidOperationException("The graphics device was lost.");
            }
        } while (renderer.HasPendingAtlasWork);

        return devices!.DrawPicture(width, height, dpi,
            (Devices: devices, Renderer: renderer, FrameCore: frameCore, Dpi: dpi, Chrome: activeChrome,
                ContentBounds: new DrawRect(0, 0, FrameCore.ToDips(width, dpi), FrameCore.ToDips(height, dpi)),
                IsActive: windowActive),
            static (state, context) =>
            {
                state.Renderer.Draw(state.FrameCore.EncodedCommands, context, state.Dpi);
                WindowChromeCommands.DrawBorder(state.Devices, context, state.Chrome, state.ContentBounds, state.IsActive);
            });
    }

    private void RunAutomatedWork()
    {
        if (!automatedWork.TryDequeue(out (Action Action, TaskCompletionSource Done) work))
        {
            return;
        }

        automating = true;
        try
        {
            work.Action();
            work.Done.TrySetResult();
        }
        catch (Exception exception)
        {
            work.Done.TrySetException(exception);
        }
        finally
        {
            automating = false;
        }
    }

    private ElementFrame PresentWatchedFrame(ElementFrame frame)
    {
        arrangedWatcher?.Invoke(frame);
        return callbacks?.PresentFrame?.Invoke(frame) ?? frame;
    }

    // Input and focus from the person at the computer. Typed characters aren't here: they are how a test's own key presses
    // come back.
    private static bool IsDeskInput(uint message) => message is
        PInvoke.WM_MOUSEMOVE or PInvoke.WM_MOUSELEAVE or PInvoke.WM_MOUSEWHEEL or PInvoke.WM_MOUSEHWHEEL or
        PInvoke.WM_LBUTTONDOWN or PInvoke.WM_LBUTTONUP or PInvoke.WM_MBUTTONDOWN or PInvoke.WM_MBUTTONUP or
        PInvoke.WM_RBUTTONDOWN or PInvoke.WM_RBUTTONUP or PInvoke.WM_KEYDOWN or PInvoke.WM_KEYUP or
        PInvoke.WM_SYSKEYDOWN or PInvoke.WM_SYSKEYUP or PInvoke.WM_KILLFOCUS or PInvoke.WM_ACTIVATE or
        PInvoke.WM_SETTINGCHANGE;

    // This thread's own view of the keyboard, which is what GetKeyState and TranslateMessage read.
    private static void HoldKeys(bool shift, bool control, bool alt)
    {
        byte* keys = stackalloc byte[256];
        new Span<byte>(keys, 256).Clear();
        keys[(int)VIRTUAL_KEY.VK_SHIFT] = shift ? (byte)0x80 : (byte)0;
        keys[(int)VIRTUAL_KEY.VK_CONTROL] = control ? (byte)0x80 : (byte)0;
        keys[(int)VIRTUAL_KEY.VK_MENU] = alt ? (byte)0x80 : (byte)0;
        PInvoke.SetKeyboardState(keys);
    }

    private static LPARAM Position(int x, int y) => new(unchecked((nint)(int)((uint)(ushort)y << 16 | (ushort)x)));
}
