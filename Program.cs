using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

internal static unsafe class Program
{
    // Windows retains the callback after RegisterClass returns.
    // Keep the delegate rooted for the lifetime of the window class.
    private static readonly WNDPROC WindowProcedure = WndProc;

    // Test window preset, in logical units (1 unit = 1 pixel at 96 DPI).
    private const double TestWindowWidth = 800;
    private const double TestWindowHeight = 500;

    [STAThread]
    private static int Main(string[] args)
    {
        // Set this before creating any windows.
        if (!PInvoke.SetProcessDpiAwarenessContext(
                DPI_AWARENESS_CONTEXT.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
        {
            throw Native.LastError("Setting DPI awareness failed.");
        }

        // Separate authoring/layout trial; the original examples remain available unchanged.
        if (args.Contains("layout"))
        {
            return LayoutExperiment.Run();
        }

        // `dotnet run -- composition` runs the stage 3 DirectComposition spike instead.
        if (args.Contains("composition"))
        {
            return CompositionSpike.Run();
        }

        // `dotnet run -- dock` runs the dock test window (Win+Space).
        if (args.Contains("dock"))
        {
            return Dock.Run();
        }

        // `dotnet run -- statusbar` runs the status bar test window.
        if (args.Contains("statusbar"))
        {
            return StatusBar.Run();
        }

        // Use the native pointer overload, which returns the raw module handle.
        var instance = PInvoke.GetModuleHandle((PCWSTR)null);

        if (instance.IsNull)
        {
            throw Native.LastError("Getting the module handle failed.");
        }

        // Center on the work area of the monitor under the cursor.
        MonitorInfo monitor = Monitors.FromCursor();
        PixelRect placement = Placement.Centered(
            monitor.WorkArea,
            monitor.Dpi,
            TestWindowWidth,
            TestWindowHeight);

        const string className = "ScratchGround.Window";
        const string windowTitle = "ScratchGround";

        fixed (char* classNamePointer = className)
        fixed (char* windowTitlePointer = windowTitle)
        {
            var windowClass = new WNDCLASSW
            {
                lpfnWndProc = WindowProcedure,
                hInstance = instance,
                lpszClassName = classNamePointer,
                hCursor = PInvoke.LoadCursor(
                    default,
                    PInvoke.IDC_ARROW),
                hbrBackground = PInvoke.GetSysColorBrush(
                    SYS_COLOR_INDEX.COLOR_WINDOW)
            };

            if (PInvoke.RegisterClass(in windowClass) == 0)
            {
                throw Native.LastError("Registering the window class failed.");
            }

            HWND window = PInvoke.CreateWindowEx(
                (WINDOW_EX_STYLE)0,
                classNamePointer,
                windowTitlePointer,
                WINDOW_STYLE.WS_POPUP | WINDOW_STYLE.WS_SYSMENU,
                placement.X,
                placement.Y,
                placement.Width,
                placement.Height,
                default,
                default,
                instance,
                null);

            if (window.IsNull)
            {
                throw Native.LastError("Creating the window failed.");
            }

            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOW);

            MSG message = default;

            while (true)
            {
                int result = PInvoke.GetMessage(
                    &message,
                    default,
                    0,
                    0).Value;

                if (result == -1)
                {
                    throw Native.LastError("Reading the message queue failed.");
                }

                if (result == 0)
                {
                    return unchecked((int)message.wParam.Value);
                }

                PInvoke.TranslateMessage(in message);
                PInvoke.DispatchMessage(in message);
            }
        }
    }

    private static LRESULT WndProc(
        HWND window,
        uint message,
        WPARAM wParam,
        LPARAM lParam)
    {
        switch (message)
        {
            case PInvoke.WM_NCHITTEST:
                // Temporary: treat the whole window as a drag region.
                return new LRESULT((nint)PInvoke.HTCAPTION);

            case PInvoke.WM_CLOSE:
                PInvoke.DestroyWindow(window);
                return default;

            case PInvoke.WM_DESTROY:
                PInvoke.PostQuitMessage(0);
                return default;

            default:
                return PInvoke.DefWindowProc(
                    window,
                    message,
                    wParam,
                    lParam);
        }
    }
}
