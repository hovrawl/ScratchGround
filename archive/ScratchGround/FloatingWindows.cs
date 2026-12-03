using System.Runtime.ExceptionServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>What an invisible input window reports. Tracking is true while the cursor is over it.</summary>
internal sealed class InputRegion
{
    public Action? Entered { get; init; }

    public Action? Left { get; init; }

    public Action? Clicked { get; init; }

    /// <summary>The pointer moved over the window; client pixel coordinates (signed).</summary>
    public Action<int, int>? PointerMoved { get; init; }

    /// <summary>Tests signed client pixel coordinates: true selects the I-beam; false or no callback selects the arrow.</summary>
    public Func<int, int, bool>? TextCursor { get; init; }

    /// <summary>The left button went down; return true to capture the pointer so the release is seen anywhere.</summary>
    public Func<int, int, bool>? ButtonDown { get; init; }

    /// <summary>The left button was released (over the window or, with capture, anywhere).</summary>
    public Action<int, int>? ButtonUp { get; init; }

    /// <summary>
    /// The mouse wheel turned: the delta (120 per notch, positive away from the user) and the pointer position
    /// in client pixels.
    /// </summary>
    public Action<int, int, int>? Wheel { get; init; }

    /// <summary>The pointer capture ended, including after our own release.</summary>
    public Action? CaptureLost { get; init; }

    /// <summary>The window was activated (true) or lost activation (false). Only an activating window receives it.</summary>
    public Action<bool>? ActivationChanged { get; init; }

    /// <summary>Keyboard focus arrived or left; native text-input state follows actual focus, not just activation.</summary>
    public Action<bool>? KeyboardFocusChanged { get; init; }

    /// <summary>A key went down (the virtual-key code). Only a window that has the keyboard receives it.</summary>
    public Action<int>? KeyDown { get; init; }

    /// <summary>A key went down, including the native auto-repeat bit (the virtual-key code).</summary>
    public Action<int, bool>? KeyDownWithRepeat { get; init; }

    /// <summary>A key went up (the virtual-key code). Only a window that has the keyboard receives it.</summary>
    public Action<int>? KeyUp { get; init; }

    /// <summary>A translated UTF-16 code unit from WM_CHAR; supplementary characters arrive as a pair.</summary>
    public Action<char>? Character { get; init; }

    /// <summary>The window's timer (see <c>FloatingPanel.StartInputTimer</c>) fired.</summary>
    public Action? Timer { get; init; }

    public bool Tracking { get; set; }
}

/// <summary>
/// Window plumbing shared by the floating windows (the status bar and the dock): the two window
/// classes, the visual window, the invisible input windows, the click-through restyling, and the
/// message loop. Everything runs on the single UI thread.
/// </summary>
internal static unsafe class FloatingWindows
{
    private const string VisualClassName = "ScratchGround.FloatingVisual";
    private const string InputClassName = "ScratchGround.FloatingInput";

    // Retained native callbacks: keep the delegates rooted.
    private static readonly WNDPROC VisualProcedure = VisualWndProc;
    private static readonly WNDPROC InputProcedure = InputWndProc;
    private static bool classesRegistered;

    // A failure in a native callback is captured here and rethrown after the loop, because managed
    // exceptions must not escape a native callback.
    private static Exception? callbackFailure;

    private static readonly Dictionary<nint, InputRegion> Regions = [];

    public static HMODULE Instance()
    {
        HMODULE instance = PInvoke.GetModuleHandle((PCWSTR)null);

        if (instance.IsNull)
        {
            throw Native.LastError("Getting the module handle failed.");
        }

        return instance;
    }

    /// <summary>Records a failure from a native callback and ends the message loop.</summary>
    public static void ReportFailure(Exception exception)
    {
        callbackFailure ??= exception;
        PInvoke.PostQuitMessage(1);
    }

    /// <summary>
    /// A composition-only window (no redirection bitmap), hidden from the taskbar and Alt+Tab, never
    /// activated, and always on top. Make it layered and click-through after showing it
    /// (<see cref="MakeClickThrough"/>); one created that way did not appear.
    /// </summary>
    public static HWND CreateVisualWindow(PixelRect rect, string title)
    {
        HMODULE instance = Instance();
        EnsureClasses(instance);

        fixed (char* className = VisualClassName)
        fixed (char* titleText = title)
        {
            HWND window = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
                | WINDOW_EX_STYLE.WS_EX_TOPMOST,
                className,
                titleText,
                WINDOW_STYLE.WS_POPUP,
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height,
                default,
                default,
                instance,
                null);

            if (window.IsNull)
            {
                throw Native.LastError($"Creating the {title} window failed.");
            }

            return window;
        }
    }

    /// <summary>
    /// Makes a window layered and transparent to input, so every click passes through it (an input
    /// window above it captures clicks on the shape itself).
    /// </summary>
    public static void MakeClickThrough(HWND window)
    {
        // The extended style is 32 bits wide, so the non-Ptr accessors are sufficient.
        int style = PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        style |= (int)WINDOW_EX_STYLE.WS_EX_LAYERED | (int)WINDOW_EX_STYLE.WS_EX_TRANSPARENT;
        PInvoke.SetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);

        // A layered window shows nothing until its attributes are set; fully opaque here.
        PInvoke.SetLayeredWindowAttributes(window, default, 255, LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);

        PInvoke.SetWindowPos(
            window,
            default,
            0,
            0,
            0,
            0,
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED);
    }

    /// <summary>
    /// An invisible, non-activating, topmost window with no composition target, so it draws nothing but
    /// receives input. Optionally limited to a rounded rectangle (<paramref name="cornerDiameter"/> is
    /// the ellipse size, twice the corner radius).
    /// </summary>
    public static HWND CreateInputWindow(
        string title,
        PixelRect rect,
        InputRegion region,
        int cornerDiameter,
        bool activating = false)
    {
        HMODULE instance = Instance();
        EnsureClasses(instance);

        // An activating window takes the keyboard when clicked or activated; the others never do.
        WINDOW_EX_STYLE activation = activating ? 0 : WINDOW_EX_STYLE.WS_EX_NOACTIVATE;

        fixed (char* className = InputClassName)
        fixed (char* titleText = title)
        {
            HWND window = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                | activation
                | WINDOW_EX_STYLE.WS_EX_TOPMOST,
                className,
                titleText,
                WINDOW_STYLE.WS_POPUP,
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height,
                default,
                default,
                instance,
                null);

            if (window.IsNull)
            {
                throw Native.LastError($"Creating the {title} window failed.");
            }

            if (cornerDiameter > 0)
            {
                HRGN shape = PInvoke.CreateRoundRectRgn(0, 0, rect.Width + 1, rect.Height + 1, cornerDiameter, cornerDiameter);

                // On success the window owns the region; on failure we must delete it.
                if (PInvoke.SetWindowRgn(window, shape, true) == 0)
                {
                    PInvoke.DeleteObject(new HGDIOBJ(shape.Value));
                    PInvoke.DestroyWindow(window);
                    throw Native.LastError($"Setting the {title} region failed.");
                }
            }

            Regions[(nint)window.Value] = region;
            PInvoke.ShowWindow(window, activating ? SHOW_WINDOW_CMD.SW_SHOW : SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
            return window;
        }
    }

    /// <summary>
    /// Makes a window the foreground window, so it has the keyboard. Windows only lets a process do that in
    /// some situations; if the plain request is refused, briefly sharing input state with the current
    /// foreground window's thread is the usual workaround. Returns whether the window ended up in front.
    /// </summary>
    public static bool TryActivate(HWND window)
    {
        PInvoke.SetForegroundWindow(window);

        if (IsForeground(window))
        {
            return true;
        }

        HWND current = PInvoke.GetForegroundWindow();
        uint currentThread = PInvoke.GetWindowThreadProcessId(current);
        uint thisThread = PInvoke.GetCurrentThreadId();

        if (currentThread != 0 && currentThread != thisThread && PInvoke.AttachThreadInput(thisThread, currentThread, true))
        {
            try
            {
                PInvoke.SetForegroundWindow(window);
            }
            finally
            {
                PInvoke.AttachThreadInput(thisThread, currentThread, false);
            }
        }

        return IsForeground(window);
    }

    private static bool IsForeground(HWND window)
    {
        return PInvoke.GetForegroundWindow().Value == window.Value;
    }

    public static void DestroyInputWindow(ref HWND window)
    {
        if (!window.IsNull)
        {
            Regions.Remove((nint)window.Value);
            PInvoke.DestroyWindow(window);
            window = default;
        }
    }

    /// <summary>
    /// Runs the message loop until the application quits. While <paramref name="isAnimating"/> is true it
    /// drains messages without blocking, calls <paramref name="tick"/> for one frame, and waits for the
    /// next display refresh (not a busy loop: <c>DwmFlush</c> blocks until DWM has composed); otherwise it
    /// blocks in <c>GetMessage</c> and produces no frames. Rethrows a failure captured from a callback.
    /// </summary>
    public static int RunLoop(Func<bool> isAnimating, Action tick)
    {
        MSG message = default;
        bool quit = false;

        while (!quit)
        {
            if (isAnimating())
            {
                while (PInvoke.PeekMessage(&message, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE))
                {
                    if (message.message == PInvoke.WM_QUIT)
                    {
                        quit = true;
                        break;
                    }

                    PInvoke.TranslateMessage(in message);
                    PInvoke.DispatchMessage(in message);
                }

                if (quit)
                {
                    break;
                }

                tick();

                // If DWM composition is unavailable DwmFlush fails immediately; sleep instead of spinning.
                if (PInvoke.DwmFlush().Failed)
                {
                    Thread.Sleep(8);
                }

                continue;
            }

            int result = PInvoke.GetMessage(&message, default, 0, 0).Value;

            if (result == -1)
            {
                throw Native.LastError("Reading the message queue failed.");
            }

            if (result == 0)
            {
                break;
            }

            PInvoke.TranslateMessage(in message);
            PInvoke.DispatchMessage(in message);
        }

        if (callbackFailure is not null)
        {
            ExceptionDispatchInfo.Capture(callbackFailure).Throw();
        }

        return unchecked((int)message.wParam.Value);
    }

    private static void EnsureClasses(HMODULE instance)
    {
        if (classesRegistered)
        {
            return;
        }

        Register(VisualClassName, VisualProcedure, instance);
        Register(InputClassName, InputProcedure, instance);
        classesRegistered = true;

        static void Register(string name, WNDPROC procedure, HMODULE instance)
        {
            fixed (char* className = name)
            {
                // No background brush: none of these windows has GDI-drawn content.
                var windowClass = new WNDCLASSW
                {
                    lpfnWndProc = procedure,
                    hInstance = instance,
                    lpszClassName = className,
                    hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW)
                };

                if (PInvoke.RegisterClass(in windowClass) == 0)
                {
                    throw Native.LastError($"Registering the window class {name} failed.");
                }
            }
        }
    }

    // Client coordinates in a mouse message are signed 16-bit values (negative while the pointer is
    // captured and outside the window).
    private static int X(LPARAM lParam) => unchecked((short)(lParam.Value & 0xFFFF));

    private static int Y(LPARAM lParam) => unchecked((short)((lParam.Value >> 16) & 0xFFFF));

    private static void UpdateCursor(InputRegion region, int x, int y)
    {
        bool textCursor = region.TextCursor?.Invoke(x, y) ?? false;
        HCURSOR cursor = PInvoke.LoadCursor(default, textCursor ? PInvoke.IDC_IBEAM : PInvoke.IDC_ARROW);

        if (cursor.IsNull)
        {
            throw Native.LastError("Loading the shared mouse cursor failed.");
        }

        // LoadCursor returns a system-owned cursor; SetCursor returns the previous cursor, possibly null.
        PInvoke.SetCursor(cursor);
    }

    private static LRESULT VisualWndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>
    /// The window procedure of every invisible input window: it captures input over its region and
    /// reports hover entering and leaving.
    /// </summary>
    private static LRESULT InputWndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (Regions.TryGetValue((nint)window.Value, out InputRegion? region))
            {
                switch (message)
                {
                    case PInvoke.WM_NCHITTEST:
                        return new LRESULT((nint)PInvoke.HTCLIENT);

                    case PInvoke.WM_SETCURSOR:
                        if (X(lParam) == PInvoke.HTCLIENT)
                        {
                            if (!PInvoke.GetCursorPos(out var point))
                            {
                                throw Native.LastError("Getting the mouse cursor position failed.");
                            }

                            if (!PInvoke.ScreenToClient(window, ref point))
                            {
                                throw Native.LastError("Converting the mouse cursor position to client pixels failed.");
                            }

                            UpdateCursor(region, point.X, point.Y);
                            return new LRESULT(1);
                        }

                        break;

                    case PInvoke.WM_MOUSEMOVE:
                        if (!region.Tracking)
                        {
                            // Ask Windows to send WM_MOUSELEAVE when the cursor leaves this window.
                            var track = new TRACKMOUSEEVENT
                            {
                                cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                                dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                                hwndTrack = window
                            };
                            PInvoke.TrackMouseEvent(ref track);
                            region.Tracking = true;
                            region.Entered?.Invoke();
                        }

                        region.PointerMoved?.Invoke(X(lParam), Y(lParam));

                        // Windows need not send WM_SETCURSOR while this window holds pointer capture.
                        if (PInvoke.GetCapture().Value == window.Value)
                        {
                            UpdateCursor(region, X(lParam), Y(lParam));
                        }

                        return default;

                    case PInvoke.WM_MOUSELEAVE:
                        region.Tracking = false;
                        region.Left?.Invoke();
                        return default;

                    case PInvoke.WM_LBUTTONDOWN:
                        region.Clicked?.Invoke();

                        if (region.ButtonDown?.Invoke(X(lParam), Y(lParam)) == true)
                        {
                            PInvoke.SetCapture(window);
                        }

                        return default;

                    case PInvoke.WM_LBUTTONUP:
                        // Report the release first: releasing capture reports capture lost, which would
                        // otherwise cancel the press before it could activate.
                        region.ButtonUp?.Invoke(X(lParam), Y(lParam));

                        if (PInvoke.GetCapture().Value == window.Value)
                        {
                            PInvoke.ReleaseCapture();
                        }

                        return default;

                    case PInvoke.WM_CAPTURECHANGED:
                        region.CaptureLost?.Invoke();
                        return default;

                    case PInvoke.WM_MOUSEWHEEL:
                    {
                        // The delta is the signed high word of wParam; the position is in signed screen coordinates.
                        int delta = unchecked((short)((wParam.Value >> 16) & 0xFFFF));
                        var point = new System.Drawing.Point(X(lParam), Y(lParam));
                        PInvoke.ScreenToClient(window, ref point);
                        region.Wheel?.Invoke(delta, point.X, point.Y);
                        return default;
                    }

                    case PInvoke.WM_ACTIVATE:
                        // The low word is WA_INACTIVE (0) when the window loses activation. The default
                        // procedure still runs, because it is what gives the window the keyboard focus.
                        region.ActivationChanged?.Invoke((wParam.Value & 0xFFFF) != 0);
                        break;

                    case PInvoke.WM_SETFOCUS:
                        region.KeyboardFocusChanged?.Invoke(true);
                        break;

                    case PInvoke.WM_KILLFOCUS:
                        region.KeyboardFocusChanged?.Invoke(false);
                        break;

                    case PInvoke.WM_KEYDOWN:
                    {
                        int key = (int)wParam.Value;
                        bool isRepeat = (lParam.Value & (1L << 30)) != 0;
                        if (region.KeyDownWithRepeat is { } keyDownWithRepeat)
                        {
                            keyDownWithRepeat(key, isRepeat);
                        }
                        else
                        {
                            region.KeyDown?.Invoke(key);
                        }
                        return default;
                    }

                    case PInvoke.WM_KEYUP:
                        if (region.KeyUp is { } keyUp)
                        {
                            keyUp((int)wParam.Value);
                            return default;
                        }
                        break;

                    case PInvoke.WM_CHAR:
                        region.Character?.Invoke((char)wParam.Value);
                        return default;

                    case PInvoke.WM_TIMER:
                        region.Timer?.Invoke();
                        return default;
                }
            }
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }
}
