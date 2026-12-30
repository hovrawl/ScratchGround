using System.Collections.Concurrent;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

// What tests and tools need to use a running window: a way onto its thread, input as the messages Windows would send, and
// a picture of the frame on screen.
public sealed unsafe partial class WindowsUiHost
{
    private const uint AutomationMessageOffset = 4;

    private readonly ConcurrentQueue<(Action Action, TaskCompletionSource Done)> automatedWork = new();
    private TaskCompletionSource? takenOver;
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
    /// focus of whoever is at the computer are left out, and the processor draws rather than the graphics card, so a test
    /// runs the same on every machine and on one in use.</summary>
    /// <param name="colorScheme">The system's light or dark choice, as the app is to see it.</param>
    /// <returns>A task that completes when the window runs.</returns>
    internal Task TakeOver(UiColorScheme colorScheme)
    {
        takenOver = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        automatedAppearance = new UiAppearance(colorScheme);
        softwareRendering = true;
        windowActive = true;
        return takenOver.Task;
    }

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

    internal void Automate(in AutomatedInput input)
    {
        int x = (int)MathF.Round(input.X * dpi / 96f), y = (int)MathF.Round(input.Y * dpi / 96f);
        HoldKeys(input.Shift, input.Control, input.Alt);
        switch (input.Kind)
        {
            case AutomatedInputKind.PointerMove or AutomatedInputKind.PointerDown or AutomatedInputKind.PointerUp
                when input.Pointer == UiPointerKind.Mouse:
                Send(MouseMessage(input.Kind, input.Button), default, Position(x, y));
                break;
            case AutomatedInputKind.Wheel:
                // Windows gives the wheel's place on the desktop.
                Send(input.IsHorizontal ? PInvoke.WM_MOUSEHWHEEL : PInvoke.WM_MOUSEWHEEL,
                    new WPARAM((nuint)(uint)(input.WheelDelta << 16)), Position(bounds.X + x, bounds.Y + y));
                break;
            case AutomatedInputKind.KeyDown or AutomatedInputKind.KeyUp:
                SendKey(input);
                break;
            case AutomatedInputKind.Text:
                // Text no key was pressed for, as an input method enters it.
                foreach (char unit in input.Text ?? "")
                {
                    Send(PInvoke.WM_CHAR, new WPARAM(unit), default);
                }

                break;
            case AutomatedInputKind.Resize:
                SetBounds(new ScreenPixelRect(bounds.X, bounds.Y, x, y), dpi);
                break;
            case AutomatedInputKind.ColorScheme:
                automatedAppearance = new UiAppearance(input.ColorScheme);
                appearance = automatedAppearance.Value;
                Invalidate();
                break;
            default:
                throw new NotSupportedException(
                    "ScratchGround's Windows host takes a mouse: Windows turns fingers and pens into one before it sees them.");
        }
    }

    /// <summary>Draws the frame on screen again into a picture, with the window's border and without its shadow.</summary>
    internal (int Width, int Height, byte[] Rgba) AutomatedPicture()
    {
        do
        {
            // Glyphs are made a few at a time to keep a window smooth; a picture wants all of them.
            if (!renderer!.PrepareEncoded(frameCore.EncodedCommands, dpi))
            {
                throw new InvalidOperationException("The graphics device was lost.");
            }
        } while (renderer.HasPendingAtlasWork);

        (int width, int height) = (bounds.Width, bounds.Height);
        return (width, height, devices!.DrawPicture(width, height, dpi,
            (Devices: devices, Renderer: renderer, FrameCore: frameCore, Dpi: dpi, Chrome: activeChrome,
                ContentBounds: new DrawRect(0, 0, FrameCore.ToDips(width, dpi), FrameCore.ToDips(height, dpi)),
                IsActive: windowActive),
            static (state, context) =>
            {
                state.Renderer.Draw(state.FrameCore.EncodedCommands, context, state.Dpi);
                WindowChromeCommands.DrawBorder(state.Devices, context, state.Chrome, state.ContentBounds, state.IsActive);
            }));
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

    private void Send(uint message, WPARAM wParam, LPARAM lParam) => WindowProcedure(window, message, wParam, lParam);

    // As from a keyboard, Windows turns a press into the text it types, by the current keyboard layout.
    private void SendKey(in AutomatedInput input)
    {
        bool down = input.Kind == AutomatedInputKind.KeyDown, system = input.Alt && !input.Control;
        VIRTUAL_KEY key = WindowsUiKeys.ToVirtualKey(Enum.Parse<WindowsUiKey>(input.Key.ToString()));
        uint scan = PInvoke.MapVirtualKey((uint)key, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC);
        uint details = 1 | scan << 16 | (input.Alt ? 1u << 29 : 0) | (input.IsRepeat || !down ? 1u << 30 : 0) | (down ? 0 : 1u << 31);
        var message = new MSG
        {
            hwnd = window,
            message = down ? system ? PInvoke.WM_SYSKEYDOWN : PInvoke.WM_KEYDOWN
                : system ? PInvoke.WM_SYSKEYUP : PInvoke.WM_KEYUP,
            wParam = new WPARAM((nuint)(uint)key),
            lParam = new LPARAM(unchecked((nint)(int)details))
        };
        PInvoke.TranslateMessage(in message);
        PInvoke.DispatchMessage(in message);
    }

    private ElementFrame PresentWatchedFrame(ElementFrame frame)
    {
        arrangedWatcher?.Invoke(frame);
        return callbacks?.PresentFrame?.Invoke(frame) ?? frame;
    }

    private static uint MouseMessage(AutomatedInputKind kind, UiPointerButton button) => (kind, button) switch
    {
        (AutomatedInputKind.PointerDown, UiPointerButton.Secondary) => PInvoke.WM_RBUTTONDOWN,
        (AutomatedInputKind.PointerUp, UiPointerButton.Secondary) => PInvoke.WM_RBUTTONUP,
        (AutomatedInputKind.PointerDown, UiPointerButton.Middle) => PInvoke.WM_MBUTTONDOWN,
        (AutomatedInputKind.PointerUp, UiPointerButton.Middle) => PInvoke.WM_MBUTTONUP,
        (AutomatedInputKind.PointerDown, _) => PInvoke.WM_LBUTTONDOWN,
        (AutomatedInputKind.PointerUp, _) => PInvoke.WM_LBUTTONUP,
        _ => PInvoke.WM_MOUSEMOVE
    };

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
