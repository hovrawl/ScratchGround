using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// The status bar test window, started with <c>dotnet run -- statusbar</c>. The bar is hidden until the
/// cursor touches the top edge of a monitor, appears there with a summon animation, and is dismissed
/// after the cursor has been away from it for a moment.
/// </summary>
/// <remarks>
/// Each monitor has a thin invisible "hot zone" window along its top edge. When the cursor enters one
/// the bar is created on that monitor. The bar is a <see cref="FloatingPanel"/>: a click-through visual
/// window (so its shadow margin passes clicks through) plus, at rest, an invisible non-activating input
/// window shaped to the bar (so clicks on the bar are captured and hover is reported). Everything is
/// driven by window messages; there is no polling, and frames are produced only while animating.
///
/// Closing: the tray icon's Close command (Ctrl+C works only while the terminal has focus). Not handled
/// yet: DPI or display changes (monitors are read once at startup), the taskbar/Alt+Tab setting, and
/// device loss.
/// </remarks>
internal static class StatusBar
{
    // Logical units. The window is the bar plus the shadow's margin and its downward offset.
    private const float BarCornerRadius = 12;
    private const float ShadowOffsetY = 3;
    private const double HotZoneThickness = 2;
    private const float SummonTravel = 50;
    private const uint DismissDelayMilliseconds = 500;

    private static readonly ShadowStyle Shadow = new(Sigma: 6, Margin: 18, Opacity: 0.45f, CornerRadius: BarCornerRadius);
    private static readonly PanelStyle Style = new(BarCornerRadius, ShadowOffsetY, Shadow);

    private static readonly BarPreset Preset = new(
        Height: 32,
        SidePadding: 12,
        TopMargin: 6,
        WindowMargin: Shadow.Margin + ShadowOffsetY);

    // Retained native callback: keep the delegate rooted.
    private static readonly TIMERPROC DismissTimerProcedure = DismissTimerCallback;

    private static BarController? controller;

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
        Console.WriteLine("clicks on its shadow pass through. Right-click the tray icon and choose Close.");

        try
        {
            return FloatingWindows.RunLoop(() => bars.IsAnimating, bars.Tick);
        }
        finally
        {
            controller = null;
        }
    }

    private static void DismissTimerCallback(HWND window, uint message, nuint timerId, uint time)
    {
        try
        {
            controller?.OnDismissTimer();
        }
        catch (Exception exception)
        {
            FloatingWindows.ReportFailure(exception);
        }
    }

    private static void DrawBar(GraphicsDevices devices, float width, float height)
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

    /// <summary>
    /// Owns the hot zones and the (at most one) bar, applies the commands from
    /// <see cref="BarVisibilityModel"/>, and runs the summon, dismiss, and recover animations.
    /// </summary>
    private sealed class BarController : IDisposable
    {
        private readonly GraphicsDevices devices;
        private readonly BarVisibilityModel model = new();
        private readonly IReadOnlyList<MonitorInfo> monitors;
        private readonly HWND[] hotZones;
        private readonly PanelAnimator animator;

        private FloatingPanel? bar;
        private nuint dismissTimer;

        public BarController(GraphicsDevices devices)
        {
            this.devices = devices;
            animator = new PanelAnimator(devices, SummonTravel);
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

                    hotZones[i] = FloatingWindows.CreateInputWindow($"ScratchGround hot zone {i}", zone, region, 0);
                    Console.WriteLine($"Monitor {i}: bounds {monitors[i].Bounds}, DPI {monitors[i].Dpi}, hot zone {zone}.");
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public bool IsAnimating => animator.Running;

        public void Dispose()
        {
            CancelTimer();
            bar?.Dispose();
            bar = null;

            for (int i = 0; i < hotZones.Length; i++)
            {
                FloatingWindows.DestroyInputWindow(ref hotZones[i]);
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
                        // The cursor is not over the bar when it is dismissed, so its input window is not needed.
                        bar?.DestroyInput();
                        animator.Start(PanelAnimation.Dismiss);
                        Console.WriteLine("Dismiss.");
                        break;

                    case BarCommandKind.Recover:
                        animator.Start(PanelAnimation.Recover);
                        Console.WriteLine("Dismissal interrupted: recovering.");
                        break;

                    case BarCommandKind.DiscardBar:
                        animator.Cancel();
                        bar?.Dispose();
                        bar = null;
                        Console.WriteLine("Dismissal interrupted on another monitor: bar discarded.");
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

            bar = new FloatingPanel(
                devices,
                layout,
                monitor.Dpi,
                Style,
                (width, height) => DrawBar(devices, width, height),
                "ScratchGround status bar");

            animator.PrepareSummon(bar);
            bar.Show();
            animator.Start(PanelAnimation.Summon);
            Console.WriteLine($"Summon on monitor {monitorIndex}: visible bar {layout.Visual}.");
        }

        /// <summary>Produces one frame of the running animation, and finishes it when its time is up.</summary>
        public void Tick()
        {
            if (!animator.Running || bar is null)
            {
                return;
            }

            if (!animator.Advance(bar))
            {
                return;
            }

            if (animator.Kind == PanelAnimation.Dismiss)
            {
                bar.Dispose();
                bar = null;
            }
            else
            {
                // Rest state: the bar blocks clicks and reports hover from now on.
                bar.CreateInput(
                    "ScratchGround status bar input",
                    () => Execute(model.BarEntered()),
                    () => Execute(model.BarLeft()),
                    () => Console.WriteLine("Status bar: click captured (nothing underneath received it)."));
            }

            Execute(model.TransitionFinished());
        }
    }
}
