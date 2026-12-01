using System.Diagnostics;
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
/// The status bar test window, started with <c>dotnet run -- statusbar</c>. The bar is hidden until the
/// cursor touches the top edge of a monitor, appears there with a summon animation, and is dismissed
/// after the cursor has been away from it for a moment.
/// </summary>
/// <remarks>
/// Each monitor has a thin invisible "hot zone" window along its top edge. When the cursor enters one
/// the bar is created on that monitor. The bar is two windows: a click-through visual window (so its
/// shadow margin passes clicks through) and an invisible, non-activating input window shaped to the bar
/// (so clicks on the bar are captured and hover is reported). Everything is driven by window messages;
/// there is no polling, and frames are produced only while an animation is running.
///
/// Closing: the tray icon's Close command, or Ctrl+C in the terminal. Not handled yet: DPI or display
/// changes (monitors are read once at startup), the taskbar/Alt+Tab setting, and device loss.
/// </remarks>
internal static unsafe class StatusBar
{
    private const string VisualClassName = "ScratchGround.StatusBar";
    private const string InputClassName = "ScratchGround.StatusBarInput";

    // Logical units. The window is the bar plus the shadow's margin and its downward offset.
    private const float BarCornerRadius = 12;
    private const float ShadowOffsetY = 3;
    private const double HotZoneThickness = 2;
    private const float SummonTravel = 50;
    private const uint DismissDelayMilliseconds = 500;

    private static readonly ShadowStyle Shadow = new(Sigma: 6, Margin: 18, Opacity: 0.45f, CornerRadius: BarCornerRadius);

    private static readonly BarPreset Preset = new(
        Height: 32,
        SidePadding: 12,
        TopMargin: 6,
        WindowMargin: Shadow.Margin + ShadowOffsetY);

    // Retained native callbacks: keep the delegates rooted.
    private static readonly WNDPROC VisualProcedure = VisualWndProc;
    private static readonly WNDPROC InputProcedure = InputWndProc;
    private static readonly TIMERPROC DismissTimerProcedure = DismissTimerCallback;
    private static bool classesRegistered;

    // A failure in a native callback is captured here and rethrown after the loop, because managed
    // exceptions must not escape a native callback.
    private static Exception? callbackFailure;

    private static BarController? controller;
    private static readonly Dictionary<nint, InputRegion> Regions = [];

    public static int Run()
    {
        using var devices = new GraphicsDevices();
        using var bars = new BarController(devices);
        controller = bars;

        // Declared last so it is disposed first, removing the icon before the bar goes away.
        using var tray = new TrayIcon("ScratchGround status bar", () => PInvoke.PostQuitMessage(0));

        // Ctrl+C ends the message loop. The handler runs on another thread; posting WM_QUIT to the UI
        // thread is thread-safe.
        uint uiThread = PInvoke.GetCurrentThreadId();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            PInvoke.PostThreadMessage(uiThread, PInvoke.WM_QUIT, default, default);
        };

        Console.WriteLine("Move the cursor to the top edge of a monitor to summon the status bar.");
        Console.WriteLine("It is dismissed half a second after the cursor leaves it. Clicks on the bar are captured;");
        Console.WriteLine("clicks on its shadow pass through. Right-click the tray icon and choose Close, or press Ctrl+C.");

        MSG message = default;
        bool quit = false;

        while (!quit)
        {
            if (bars.IsAnimating)
            {
                // Frame mode: drain pending messages without blocking, draw one frame, then wait for the
                // next display refresh. This is not a busy loop: DwmFlush blocks until DWM has composed,
                // and the loop returns to GetMessage when the animation ends.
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

                bars.Tick();

                // If DWM composition is unavailable DwmFlush fails immediately; sleep instead of spinning.
                if (PInvoke.DwmFlush().Failed)
                {
                    Thread.Sleep(8);
                }

                continue;
            }

            // Idle: block until a message arrives. No frames are produced.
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

        controller = null;

        if (callbackFailure is not null)
        {
            ExceptionDispatchInfo.Capture(callbackFailure).Throw();
        }

        return unchecked((int)message.wParam.Value);
    }

    private static LRESULT VisualWndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>
    /// The window procedure of every invisible input window (hot zones and the bar's input window): it
    /// captures input over its region and reports hover entering and leaving.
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

                        return default;

                    case PInvoke.WM_MOUSELEAVE:
                        region.Tracking = false;
                        region.Left?.Invoke();
                        return default;

                    case PInvoke.WM_LBUTTONDOWN:
                        region.Clicked?.Invoke();
                        return default;
                }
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

    private static void DismissTimerCallback(HWND window, uint message, nuint timerId, uint time)
    {
        try
        {
            controller?.OnDismissTimer();
        }
        catch (Exception exception)
        {
            callbackFailure ??= exception;
            PInvoke.PostQuitMessage(1);
        }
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

    /// <summary>What an invisible input window reports. Tracking is true while the cursor is over it.</summary>
    private sealed class InputRegion
    {
        public Action? Entered { get; init; }

        public Action? Left { get; init; }

        public Action? Clicked { get; init; }

        public bool Tracking { get; set; }
    }

    /// <summary>
    /// An invisible, non-activating, topmost window with no composition target, so it draws nothing but
    /// receives input. Optionally limited to a rounded rectangle.
    /// </summary>
    private static HWND CreateInputWindow(HMODULE instance, string title, PixelRect rect, InputRegion region, int cornerDiameter)
    {
        fixed (char* className = InputClassName)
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
            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
            return window;
        }
    }

    private static void DestroyInputWindow(ref HWND window)
    {
        if (!window.IsNull)
        {
            Regions.Remove((nint)window.Value);
            PInvoke.DestroyWindow(window);
            window = default;
        }
    }

    /// <summary>
    /// Owns the hot zones and the (at most one) bar, applies the commands from
    /// <see cref="BarVisibilityModel"/>, and runs the summon and dismiss animations.
    /// </summary>
    private sealed class BarController : IDisposable
    {
        private readonly GraphicsDevices devices;
        private readonly BarVisibilityModel model = new();
        private readonly IReadOnlyList<MonitorInfo> monitors;
        private readonly HMODULE instance;
        private readonly HWND[] hotZones;

        private BarWindow? bar;
        private nuint dismissTimer;

        private enum Animation
        {
            Summon,
            Dismiss,
            Recover
        }

        private bool animating;
        private Animation animation;
        private long animationStart;

        // The last frame shown, so an interrupted dismissal can glide back from exactly where it was.
        private Presentation lastPresentation = Presentation.Rest;
        private Presentation recoverFrom = Presentation.Rest;

        public BarController(GraphicsDevices devices)
        {
            this.devices = devices;
            instance = PInvoke.GetModuleHandle((PCWSTR)null);

            if (instance.IsNull)
            {
                throw Native.LastError("Getting the module handle failed.");
            }

            RegisterClasses(instance);
            monitors = Monitors.All();
            hotZones = new HWND[monitors.Count];

            try
            {
                for (int i = 0; i < monitors.Count; i++)
                {
                    int monitor = i;
                    PixelRect zone = BarPlacement.TopEdgeZone(monitors[i].Bounds, monitors[i].Dpi, HotZoneThickness);

                    var region = new InputRegion
                    {
                        Entered = () => Execute(model.HotZoneEntered(monitor)),
                        Left = () => Execute(model.HotZoneLeft(monitor))
                    };

                    hotZones[i] = CreateInputWindow(instance, $"ScratchGround hot zone {i}", zone, region, 0);
                    Console.WriteLine($"Monitor {i}: bounds {monitors[i].Bounds}, DPI {monitors[i].Dpi}, hot zone {zone}.");
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool IsAnimating => animating;

        public void Dispose()
        {
            CancelTimer();
            bar?.Dispose();
            bar = null;

            for (int i = 0; i < hotZones.Length; i++)
            {
                DestroyInputWindow(ref hotZones[i]);
            }
        }

        public void OnDismissTimer()
        {
            // The timer is one-shot: stop it before acting.
            CancelTimer();
            Execute(model.DismissTimerElapsed());
        }

        private void Execute(IReadOnlyList<BarCommand> commands)
        {
            foreach (BarCommand command in commands)
            {
                switch (command.Kind)
                {
                    case BarCommandKind.Summon:
                        StartSummon(command.Monitor);
                        break;

                    case BarCommandKind.BeginDismiss:
                        StartDismiss();
                        break;

                    case BarCommandKind.Recover:
                        StartRecover();
                        break;

                    case BarCommandKind.DiscardBar:
                        DiscardBar();
                        break;

                    case BarCommandKind.ArmDismissTimer:
                        CancelTimer();
                        dismissTimer = PInvoke.SetTimer(default, 0, DismissDelayMilliseconds, DismissTimerProcedure);
                        break;

                    case BarCommandKind.CancelDismissTimer:
                        CancelTimer();
                        break;
                }
            }
        }

        private void CancelTimer()
        {
            if (dismissTimer != 0)
            {
                PInvoke.KillTimer(default, dismissTimer);
                dismissTimer = 0;
            }
        }

        private void StartSummon(int monitorIndex)
        {
            MonitorInfo monitor = monitors[monitorIndex];
            BarLayout layout = BarPlacement.Top(monitor.WorkArea, monitor.Dpi, Preset);

            bar = new BarWindow(devices, layout, monitor.Dpi);

            // Apply the first frame (invisible) and commit it before showing: property changes only take
            // effect on Commit, and the tree was last committed at rest, so without this the bar would be
            // visible at rest until the first animation tick.
            lastPresentation = Transitions.Summon(0, SummonTravel);
            bar.SetPresentation(lastPresentation);
            devices.Composition.Commit();
            bar.Show();

            animation = Animation.Summon;
            animating = true;
            animationStart = Stopwatch.GetTimestamp();
            Console.WriteLine($"Summon on monitor {monitorIndex}: visible bar {layout.Visual}.");
        }

        private void StartDismiss()
        {
            // The cursor is not over the bar when it is dismissed, so its input window is not needed.
            bar?.DestroyInput();

            animation = Animation.Dismiss;
            animating = true;
            animationStart = Stopwatch.GetTimestamp();
            Console.WriteLine("Dismiss.");
        }

        /// <summary>A dismissal was interrupted on the same monitor: glide back to rest from the last frame shown.</summary>
        private void StartRecover()
        {
            recoverFrom = lastPresentation;
            animation = Animation.Recover;
            animating = true;
            animationStart = Stopwatch.GetTimestamp();
            Console.WriteLine("Dismissal interrupted: recovering.");
        }

        /// <summary>A dismissal was interrupted on another monitor: remove the bar at once.</summary>
        private void DiscardBar()
        {
            animating = false;
            bar?.Dispose();
            bar = null;
            Console.WriteLine("Dismissal interrupted on another monitor: bar discarded.");
        }

        /// <summary>Produces one frame of the running animation from elapsed time, then commits it.</summary>
        public void Tick()
        {
            if (!animating || bar is null)
            {
                return;
            }

            double elapsed = Stopwatch.GetElapsedTime(animationStart).TotalSeconds;

            lastPresentation = animation switch
            {
                Animation.Summon => Transitions.Summon(elapsed, SummonTravel),
                Animation.Dismiss => Transitions.Dismiss(elapsed, SummonTravel),
                _ => Transitions.Recover(recoverFrom, elapsed)
            };
            bar.SetPresentation(lastPresentation);
            devices.Composition.Commit();

            double duration = animation switch
            {
                Animation.Summon => Transitions.SummonSeconds,
                Animation.Dismiss => Transitions.DismissSeconds,
                _ => Transitions.RecoverSeconds
            };

            if (elapsed < duration)
            {
                return;
            }

            animating = false;

            if (animation != Animation.Dismiss)
            {
                // Rest state: the bar blocks clicks and reports hover from now on.
                bar.CreateInput(
                    () => Execute(model.BarEntered()),
                    () => Execute(model.BarLeft()),
                    () => Console.WriteLine("Status bar: click captured (nothing underneath received it)."));
            }
            else
            {
                bar.Dispose();
                bar = null;
            }

            Execute(model.TransitionFinished());
        }
    }

    /// <summary>The visual window, its composition visuals, and (at rest) its input window for one bar.</summary>
    private sealed class BarWindow : IDisposable
    {
        private readonly GraphicsDevices devices;
        private readonly BarLayout layout;
        private readonly uint dpi;
        private readonly HMODULE instance;
        private readonly ComOwner owner = new();

        private HWND visualWindow;
        private HWND inputWindow;

        private IDCompositionVisual? group;
        private IDCompositionScaleTransform? scale;
        private IDCompositionEffectGroup? barEffect;
        private IDCompositionEffectGroup? shadowEffect;

        public BarWindow(GraphicsDevices devices, BarLayout layout, uint dpi)
        {
            this.devices = devices;
            this.layout = layout;
            this.dpi = dpi;
            instance = PInvoke.GetModuleHandle((PCWSTR)null);

            try
            {
                visualWindow = CreateVisualWindow();
                BuildVisuals();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        /// <summary>
        /// Shows the window, then makes it layered and click-through: the order the composition spike
        /// proved (a window created layered and transparent did not appear).
        /// </summary>
        public void Show()
        {
            PInvoke.ShowWindow(visualWindow, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
            MakeClickThrough();
        }

        public void CreateInput(Action entered, Action left, Action clicked)
        {
            var region = new InputRegion { Entered = entered, Left = left, Clicked = clicked };

            // The ellipse size of a rounded region is a diameter, so twice the corner radius.
            int diameter = 2 * Placement.ToPhysical(BarCornerRadius, dpi);
            inputWindow = CreateInputWindow(instance, "ScratchGround status bar input", layout.Visual, region, diameter);
        }

        public void DestroyInput()
        {
            DestroyInputWindow(ref inputWindow);
        }

        /// <summary>
        /// Applies a summon or dismiss frame: offset and scale (about the bar's center) on the group that
        /// holds the bar and its shadow, and opacity on each of them.
        /// </summary>
        public void SetPresentation(Presentation presentation)
        {
            float pixelsPerLogical = (float)dpi / Placement.BaseDpi;

            group!.SetOffsetX(presentation.OffsetX * pixelsPerLogical);
            group.SetOffsetY(presentation.OffsetY * pixelsPerLogical);
            scale!.SetScaleX(presentation.ScaleX);
            scale.SetScaleY(presentation.ScaleY);
            barEffect!.SetOpacity(presentation.Opacity);
            shadowEffect!.SetOpacity(presentation.Opacity);
        }

        public void Dispose()
        {
            DestroyInput();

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
        private HWND CreateVisualWindow()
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

        /// <summary>
        /// Builds the visual tree: a root holding a group, which holds a shadow visual (the bar plus the
        /// shadow margin, shifted down) behind a bar visual, each with its own composition surface. The
        /// group carries the animated offset and scale; the shadow and bar each carry their own opacity.
        /// </summary>
        private void BuildVisuals()
        {
            IDCompositionDevice composition = devices.Composition;

            composition.CreateTargetForHwnd(visualWindow, true, out IDCompositionTarget target);
            owner.Add(target);

            composition.CreateVisual(out IDCompositionVisual root);
            owner.Add(root);

            composition.CreateVisual(out IDCompositionVisual groupVisual);
            group = owner.Add(groupVisual);

            PixelRect bar = layout.VisualInWindow;
            int shadowMargin = Shadow.MarginPixels(dpi);
            int shadowOffsetY = Placement.ToPhysical(ShadowOffsetY, dpi);

            // Scale about the bar's center, in the group's (window) coordinates.
            composition.CreateScaleTransform(out IDCompositionScaleTransform scaleTransform);
            scale = owner.Add(scaleTransform);
            scaleTransform.SetCenterX(bar.X + bar.Width / 2f);
            scaleTransform.SetCenterY(bar.Y + bar.Height / 2f);
            scaleTransform.SetScaleX(1);
            scaleTransform.SetScaleY(1);
            groupVisual.SetTransform(scaleTransform);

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
            composition.CreateEffectGroup(out IDCompositionEffectGroup shadowOpacity);
            shadowEffect = owner.Add(shadowOpacity);
            shadowVisual.SetEffect(shadowOpacity);

            // Bar: drawn rounding, translucent, with placeholder pills (no text yet).
            IDCompositionSurface barSurface = owner.Add(devices.CreateSurface(bar.Width, bar.Height));
            devices.DrawIntoSurface(barSurface, bar.Width, bar.Height, dpi, null, DrawBar);

            composition.CreateVisual(out IDCompositionVisual barVisual);
            owner.Add(barVisual);
            barVisual.SetContent(barSurface);
            barVisual.SetOffsetX(bar.X);
            barVisual.SetOffsetY(bar.Y);
            composition.CreateEffectGroup(out IDCompositionEffectGroup barOpacity);
            barEffect = owner.Add(barOpacity);
            barVisual.SetEffect(barOpacity);

            // Sibling order is explicit: the bar is inserted above the shadow.
            groupVisual.AddVisual(shadowVisual, true, null);
            groupVisual.AddVisual(barVisual, true, shadowVisual);
            root.AddVisual(groupVisual, true, null);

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
