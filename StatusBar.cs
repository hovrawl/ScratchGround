using System.Runtime.ExceptionServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// The status bar test window, started with <c>dotnet run -- statusbar</c>: a floating bar along the
/// top of the monitor under the cursor.
/// </summary>
/// <remarks>
/// It is two windows. The visual window is fully click-through (so its shadow margin passes clicks to
/// the apps beneath it) and shows the composition visuals. A separate invisible, non-activating input
/// window is shaped to the bar, so clicks on the bar are captured and never reach the app underneath,
/// and hover can be reported, without any polling.
///
/// Closing: the tray icon's Close command, or Ctrl+C in the terminal. Not handled yet: DPI or display
/// changes, the taskbar/Alt+Tab setting, hover-summon, and device loss. The placement is computed once
/// at startup.
/// </remarks>
internal static unsafe class StatusBar
{
    private const string VisualClassName = "ScratchGround.StatusBar";
    private const string InputClassName = "ScratchGround.StatusBarInput";

    // Logical units. The window is the bar plus the shadow's margin and its downward offset.
    private const float BarCornerRadius = 12;
    private const float ShadowOffsetY = 3;
    private static readonly ShadowStyle Shadow = new(Sigma: 6, Margin: 18, Opacity: 0.45f, CornerRadius: BarCornerRadius);

    private static readonly BarPreset Preset = new(
        Height: 32,
        SidePadding: 12,
        TopMargin: 6,
        WindowMargin: Shadow.Margin + ShadowOffsetY);

    // Retained native callbacks: keep the delegates rooted.
    private static readonly WNDPROC VisualProcedure = VisualWndProc;
    private static readonly WNDPROC InputProcedure = InputWndProc;
    private static bool classesRegistered;

    // A failure in a window procedure is captured here and rethrown after the loop, because managed
    // exceptions must not escape a native callback.
    private static Exception? callbackFailure;

    // Single instance for now; a second bar (the dock) will need a handle-to-window lookup.
    private static BarWindow? current;
    private static bool hoverTracking;

    /// <param name="clickThrough">
    /// False (<c>dotnet run -- statusbar plain</c>) skips the layered, click-through styling. Only for
    /// diagnosing a window that does not appear: the visual window then captures clicks on its whole
    /// rectangle, including the shadow margin.
    /// </param>
    public static int Run(bool clickThrough = true)
    {
        MonitorInfo monitor = Monitors.FromCursor();
        BarLayout layout = BarPlacement.Top(monitor.WorkArea, monitor.Dpi, Preset);

        using var devices = new GraphicsDevices();
        using var bar = new BarWindow(devices, layout, monitor.Dpi);
        current = bar;

        // A non-activating window cannot take Escape or Alt+F4, so the tray icon's Close command is the
        // way to close it. It is removed from the tray when disposed, before the bar.
        using var tray = new TrayIcon("ScratchGround status bar", bar.RequestClose);

        // Ctrl+C in the terminal also asks the window to close cleanly. The handler runs on another
        // thread; posting a message is thread-safe.
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            bar.RequestClose();
        };

        Console.WriteLine($"Status bar: monitor work area {monitor.WorkArea}, DPI {monitor.Dpi}.");
        Console.WriteLine($"  visible bar {layout.Visual}");
        Console.WriteLine($"  window      {layout.Window}");
        Console.WriteLine("Clicks on the bar are captured; clicks on the shadow margin pass through.");
        Console.WriteLine("Right-click the tray icon and choose Close, or press Ctrl+C in the terminal, to close it.");

        bar.Show(clickThrough);
        bar.PrintState();

        MSG message = default;

        while (true)
        {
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

        current = null;

        if (callbackFailure is not null)
        {
            ExceptionDispatchInfo.Capture(callbackFailure).Throw();
        }

        return unchecked((int)message.wParam.Value);
    }

    private static LRESULT VisualWndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            switch (message)
            {
                case PInvoke.WM_CLOSE:
                    PInvoke.DestroyWindow(window);
                    return default;

                case PInvoke.WM_DESTROY:
                    current?.OnVisualDestroyed();
                    PInvoke.PostQuitMessage(0);
                    return default;
            }
        }
        catch (Exception exception)
        {
            callbackFailure ??= exception;
            PInvoke.PostQuitMessage(1);
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>The invisible input window: captures input over the bar and reports hover.</summary>
    private static LRESULT InputWndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            switch (message)
            {
                case PInvoke.WM_NCHITTEST:
                    return new LRESULT((nint)PInvoke.HTCLIENT);

                case PInvoke.WM_MOUSEMOVE:
                    if (!hoverTracking)
                    {
                        // Ask Windows to send WM_MOUSELEAVE when the cursor leaves this window.
                        var track = new TRACKMOUSEEVENT
                        {
                            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
                            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
                            hwndTrack = window
                        };
                        PInvoke.TrackMouseEvent(ref track);
                        hoverTracking = true;
                        Console.WriteLine("Status bar: hover entered.");
                    }

                    return default;

                case PInvoke.WM_MOUSELEAVE:
                    hoverTracking = false;
                    Console.WriteLine("Status bar: hover left.");
                    return default;

                case PInvoke.WM_LBUTTONDOWN:
                    Console.WriteLine("Status bar: click captured (nothing underneath received it).");
                    return default;
            }
        }
        catch (Exception exception)
        {
            callbackFailure ??= exception;
            PInvoke.PostQuitMessage(1);
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    private static void RegisterClasses(HMODULE instance)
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
                // No background brush: neither window has GDI-drawn content.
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

    /// <summary>The two windows and the composition visuals of one bar.</summary>
    private sealed class BarWindow : IDisposable
    {
        private readonly GraphicsDevices devices;
        private readonly BarLayout layout;
        private readonly uint dpi;
        private readonly ComOwner owner = new();

        private HWND visualWindow;
        private HWND inputWindow;

        public BarWindow(GraphicsDevices devices, BarLayout layout, uint dpi)
        {
            this.devices = devices;
            this.layout = layout;
            this.dpi = dpi;

            try
            {
                HMODULE instance = PInvoke.GetModuleHandle((PCWSTR)null);

                if (instance.IsNull)
                {
                    throw Native.LastError("Getting the module handle failed.");
                }

                RegisterClasses(instance);
                visualWindow = CreateVisualWindow(instance);
                BuildVisuals();
                inputWindow = CreateInputWindow(instance);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Show(bool clickThrough)
        {
            PInvoke.ShowWindow(visualWindow, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
            PInvoke.ShowWindow(inputWindow, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);

            // The layered, click-through styles are applied after the window is shown and has its
            // composition tree, the order the spike proved, not at creation.
            if (clickThrough)
            {
                MakeClickThrough();
            }
        }

        /// <summary>Prints whether each window is visible and where Windows actually put it.</summary>
        public void PrintState()
        {
            Console.WriteLine($"  visual window: visible={(bool)PInvoke.IsWindowVisible(visualWindow)}, rect {RectOf(visualWindow)}");
            Console.WriteLine($"  input window:  visible={(bool)PInvoke.IsWindowVisible(inputWindow)}, rect {RectOf(inputWindow)}");
        }

        private static PixelRect RectOf(HWND window)
        {
            PInvoke.GetWindowRect(window, out RECT rect);
            return new PixelRect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
        }

        /// <summary>
        /// Makes the visual window layered and transparent to input, so every click passes through it
        /// (the input window above it captures clicks on the bar itself).
        /// </summary>
        private void MakeClickThrough()
        {
            // The extended style is 32 bits wide, so the non-Ptr accessors are sufficient.
            int style = PInvoke.GetWindowLong(visualWindow, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            style |= (int)WINDOW_EX_STYLE.WS_EX_LAYERED | (int)WINDOW_EX_STYLE.WS_EX_TRANSPARENT;
            PInvoke.SetWindowLong(visualWindow, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);

            // A layered window shows nothing until its attributes are set; fully opaque here.
            PInvoke.SetLayeredWindowAttributes(
                visualWindow,
                default,
                255,
                LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);

            PInvoke.SetWindowPos(
                visualWindow,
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

        /// <summary>Asks the window to close. Safe to call from any thread.</summary>
        public void RequestClose()
        {
            PInvoke.PostMessage(visualWindow, PInvoke.WM_CLOSE, default, default);
        }

        /// <summary>The visual window is gone; the input window goes with it.</summary>
        public void OnVisualDestroyed()
        {
            visualWindow = default;

            if (!inputWindow.IsNull)
            {
                PInvoke.DestroyWindow(inputWindow);
                inputWindow = default;
            }

            hoverTracking = false;
        }

        public void Dispose()
        {
            if (!inputWindow.IsNull)
            {
                PInvoke.DestroyWindow(inputWindow);
                inputWindow = default;
            }

            if (!visualWindow.IsNull)
            {
                PInvoke.DestroyWindow(visualWindow);
                visualWindow = default;
            }

            owner.Dispose();
        }

        /// <summary>
        /// The window that shows the bar and its shadow: composition-only (no redirection bitmap), hidden
        /// from the taskbar and Alt+Tab, never activated, and always on top. It is made layered and
        /// click-through after it is shown (see <see cref="MakeClickThrough"/>).
        /// </summary>
        private HWND CreateVisualWindow(HMODULE instance)
        {
            fixed (char* className = VisualClassName)
            fixed (char* title = "ScratchGround status bar")
            {
                HWND window = PInvoke.CreateWindowEx(
                    WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                    | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                    | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
                    | WINDOW_EX_STYLE.WS_EX_TOPMOST,
                    className,
                    title,
                    WINDOW_STYLE.WS_POPUP,
                    layout.Window.X,
                    layout.Window.Y,
                    layout.Window.Width,
                    layout.Window.Height,
                    default,
                    default,
                    instance,
                    null);

                if (window.IsNull)
                {
                    throw Native.LastError("Creating the status bar window failed.");
                }

                return window;
            }
        }

        /// <summary>
        /// The invisible window that owns input for the bar: exactly the bar's rectangle, limited to its
        /// rounded shape, with no composition target so it draws nothing, and never activating.
        /// </summary>
        private HWND CreateInputWindow(HMODULE instance)
        {
            PixelRect rect = layout.Visual;

            fixed (char* className = InputClassName)
            fixed (char* title = "ScratchGround status bar input")
            {
                HWND window = PInvoke.CreateWindowEx(
                    WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                    | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                    | WINDOW_EX_STYLE.WS_EX_NOACTIVATE
                    | WINDOW_EX_STYLE.WS_EX_TOPMOST,
                    className,
                    title,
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
                    throw Native.LastError("Creating the status bar input window failed.");
                }

                // The ellipse size of a rounded region is a diameter, so twice the corner radius.
                int diameter = 2 * Placement.ToPhysical(BarCornerRadius, dpi);
                HRGN region = PInvoke.CreateRoundRectRgn(0, 0, rect.Width + 1, rect.Height + 1, diameter, diameter);

                // On success the window owns the region; on failure we must delete it.
                if (PInvoke.SetWindowRgn(window, region, true) == 0)
                {
                    PInvoke.DeleteObject(new HGDIOBJ(region.Value));
                    PInvoke.DestroyWindow(window);
                    throw Native.LastError("Setting the input window region failed.");
                }

                return window;
            }
        }

        /// <summary>
        /// Builds the visual tree: a shadow visual (the bar plus the shadow margin, shifted down) behind a
        /// bar visual, each with its own composition surface.
        /// </summary>
        private void BuildVisuals()
        {
            IDCompositionDevice composition = devices.Composition;

            composition.CreateTargetForHwnd(visualWindow, true, out IDCompositionTarget target);
            owner.Add(target);

            composition.CreateVisual(out IDCompositionVisual root);
            owner.Add(root);

            PixelRect bar = layout.VisualInWindow;
            int shadowMargin = Shadow.MarginPixels(dpi);
            int shadowOffsetY = Placement.ToPhysical(ShadowOffsetY, dpi);

            // Shadow: the bar plus the shadow margin on every side, drawn once by stretching the tile.
            int shadowWidth = bar.Width + 2 * shadowMargin;
            int shadowHeight = bar.Height + 2 * shadowMargin;
            IDCompositionSurface shadowSurface = owner.Add(devices.CreateSurface(shadowWidth, shadowHeight));
            devices.DrawShadow(shadowSurface, shadowWidth, shadowHeight, dpi, Shadow);

            composition.CreateVisual(out IDCompositionVisual shadowVisual);
            owner.Add(shadowVisual);
            shadowVisual.SetContent(shadowSurface);
            shadowVisual.SetOffsetX(bar.X - shadowMargin);
            shadowVisual.SetOffsetY(bar.Y - shadowMargin + shadowOffsetY);

            // Bar: drawn rounding, translucent, with placeholder pills (no text yet).
            IDCompositionSurface barSurface = owner.Add(devices.CreateSurface(bar.Width, bar.Height));
            devices.DrawIntoSurface(barSurface, bar.Width, bar.Height, dpi, null, DrawBar);

            composition.CreateVisual(out IDCompositionVisual barVisual);
            owner.Add(barVisual);
            barVisual.SetContent(barSurface);
            barVisual.SetOffsetX(bar.X);
            barVisual.SetOffsetY(bar.Y);

            // Sibling order is explicit: the bar is inserted above the shadow.
            root.AddVisual(shadowVisual, true, null);
            root.AddVisual(barVisual, true, shadowVisual);

            target.SetRoot(root);
            composition.Commit();
        }

        private void DrawBar(float width, float height)
        {
            devices.FillRoundedRectangle(
                0,
                0,
                width,
                height,
                BarCornerRadius,
                new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.88f });

            // Placeholder pills, vertically centered, in logical units.
            float pillHeight = 16;
            float top = (height - pillHeight) / 2;

            devices.FillRoundedRectangle(
                12,
                top,
                12 + 120,
                top + pillHeight,
                pillHeight / 2,
                new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 1.00f });

            devices.FillRoundedRectangle(
                12 + 120 + 8,
                top,
                12 + 120 + 8 + 72,
                top + pillHeight,
                pillHeight / 2,
                new D2D1_COLOR_F { r = 1.00f, g = 0.55f, b = 0.30f, a = 1.00f });
        }
    }
}
