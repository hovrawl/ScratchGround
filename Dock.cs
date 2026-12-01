using System.ComponentModel;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround;

/// <summary>
/// The dock test window, started with <c>dotnet run -- dock</c>. Win+Space shows it on the monitor under
/// the cursor with a summon animation from below, and pressing it again dismisses it.
/// </summary>
/// <remarks>
/// The dock is a <see cref="FloatingPanel"/> in the "Large" preset (two thirds of the work area's width,
/// two fifths of its height, lifted off the bottom edge). Its shadow margin passes clicks through; clicks
/// on the dock itself are captured by an invisible input window. It is not activated, so it takes no
/// keyboard focus and cannot be closed from the keyboard except by the hotkey; the tray icon's Close
/// command ends the program. Its content is placeholder tiles for now.
///
/// Win+Space is the Windows input-language switcher, and another program may own it too, so
/// <c>RegisterHotKey</c> can fail (error 1409). The dock then logs that and falls back to a low-level
/// keyboard hook, which takes the combination over (<see cref="KeyboardHookHotKey"/>). Change
/// <see cref="HotKeyModifiers"/> and <see cref="HotKeyKey"/> to use another combination.
/// Not handled yet: DPI or display changes while the dock is open, the taskbar/Alt+Tab setting, device
/// loss, dismissing by clicking elsewhere, and keyboard navigation.
/// </remarks>
internal static class Dock
{
    private const HOT_KEY_MODIFIERS HotKeyModifiers = HOT_KEY_MODIFIERS.MOD_WIN;
    private const VIRTUAL_KEY HotKeyKey = VIRTUAL_KEY.VK_SPACE;

    // Logical units. The window is the dock plus the shadow's margin and its downward offset.
    private const float DockCornerRadius = 20;
    private const float ShadowOffsetY = 6;

    // Negative: the dock rises in from below the screen edge instead of dropping in from above.
    private const float SummonTravel = -60;

    private static readonly ShadowStyle Shadow = new(Sigma: 12, Margin: 36, Opacity: 0.5f, CornerRadius: DockCornerRadius);
    private static readonly PanelStyle Style = new(DockCornerRadius, ShadowOffsetY, Shadow);

    private static readonly DockPreset Preset = new(
        DockPreset.LargeWidthFraction,
        DockPreset.LargeHeightFraction,
        BottomMargin: 12,
        WindowMargin: Shadow.Margin + ShadowOffsetY);

    // Placeholder tile colors, repeated as needed.
    private static readonly D2D1_COLOR_F[] TileColors =
    [
        new() { r = 0.30f, g = 0.62f, b = 1.00f, a = 1 },
        new() { r = 1.00f, g = 0.55f, b = 0.30f, a = 1 },
        new() { r = 0.40f, g = 0.80f, b = 0.55f, a = 1 },
        new() { r = 0.80f, g = 0.50f, b = 0.90f, a = 1 },
        new() { r = 0.95f, g = 0.80f, b = 0.30f, a = 1 }
    ];

    public static int Run()
    {
        using var devices = new GraphicsDevices();
        using var dock = new DockController(devices);

        IDisposable? hotKey = RegisterHotKey(dock);

        if (hotKey is null)
        {
            return 2;
        }

        using var registered = hotKey;

        // Declared last so it is disposed first, removing the icon before the dock goes away.
        using var tray = new TrayIcon("ScratchGround dock", () => PInvoke.PostQuitMessage(0));

        // Ctrl+C works only while the terminal has focus; it ends the message loop from another thread.
        uint uiThread = PInvoke.GetCurrentThreadId();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            PInvoke.PostThreadMessage(uiThread, PInvoke.WM_QUIT, default, default);
        };

        Console.WriteLine($"Press {HotKeyModifiers} + {HotKeyKey} to show or hide the dock on the monitor under the cursor.");
        Console.WriteLine("Clicks on the dock are captured; clicks on its shadow pass through. Right-click the tray icon and choose Close.");

        return FloatingWindows.RunLoop(() => dock.IsAnimating, dock.Tick);
    }

    private const int HotKeyAlreadyRegistered = 1409;

    /// <summary>
    /// Registers the hotkey with <c>RegisterHotKey</c>. If the combination is already owned, falls back to a
    /// low-level keyboard hook, which takes it over, and says so. Returns null (after saying why) if neither works.
    /// </summary>
    private static IDisposable? RegisterHotKey(DockController dock)
    {
        try
        {
            var registered = new GlobalHotKey(HotKeyModifiers, HotKeyKey, dock.Toggle);
            Console.WriteLine($"Hotkey {HotKeyModifiers} + {HotKeyKey}: registered with RegisterHotKey.");
            return registered;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == HotKeyAlreadyRegistered)
        {
            Console.WriteLine($"RegisterHotKey failed for {HotKeyModifiers} + {HotKeyKey} (error {exception.NativeErrorCode}): the combination is already in use, by Windows or another program (Windows cannot say which; Win+Space is the input-language switcher).");
            Console.WriteLine("Falling back to a low-level keyboard hook. This takes the combination over for as long as the dock runs, so whatever used it stops receiving it.");
            Console.WriteLine("It does not see keys typed into elevated (administrator) windows unless this program is elevated.");
        }
        catch (Win32Exception exception)
        {
            Console.WriteLine($"Could not register {HotKeyModifiers} + {HotKeyKey}: {exception.Message} (error {exception.NativeErrorCode}).");
            return null;
        }

        try
        {
            var hook = new KeyboardHookHotKey(ToChordModifiers(HotKeyModifiers), HotKeyKey, dock.Toggle);
            Console.WriteLine("Hotkey: using the low-level keyboard hook.");
            return hook;
        }
        catch (Win32Exception exception)
        {
            Console.WriteLine($"Installing the keyboard hook also failed: {exception.Message} (error {exception.NativeErrorCode}). Change HotKeyModifiers and HotKeyKey in Dock.cs.");
            return null;
        }
    }

    private static ChordModifiers ToChordModifiers(HOT_KEY_MODIFIERS modifiers)
    {
        ChordModifiers result = ChordModifiers.None;

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_ALT))
        {
            result |= ChordModifiers.Alt;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_CONTROL))
        {
            result |= ChordModifiers.Control;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_SHIFT))
        {
            result |= ChordModifiers.Shift;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_WIN))
        {
            result |= ChordModifiers.Win;
        }

        return result;
    }

    /// <summary>Placeholder content: a grid of rounded tiles standing in for data items.</summary>
    private static void DrawDock(GraphicsDevices devices, float width, float height)
    {
        devices.FillRoundedRectangle(
            0,
            0,
            width,
            height,
            DockCornerRadius,
            new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.90f });

        const float padding = 24;
        const float gap = 16;
        const float tileWidth = 150;
        const float tileHeight = 100;

        int index = 0;

        for (float y = padding; y + tileHeight <= height - padding; y += tileHeight + gap)
        {
            for (float x = padding; x + tileWidth <= width - padding; x += tileWidth + gap)
            {
                devices.FillRoundedRectangle(
                    x,
                    y,
                    x + tileWidth,
                    y + tileHeight,
                    12,
                    TileColors[index++ % TileColors.Length]);
            }
        }
    }

    /// <summary>Owns the (at most one) dock and applies the commands from <see cref="DockVisibilityModel"/>.</summary>
    private sealed class DockController(GraphicsDevices devices) : IDisposable
    {
        private readonly DockVisibilityModel model = new();
        private readonly PanelAnimator animator = new(devices, SummonTravel);

        private FloatingPanel? dock;
        private MonitorInfo summonMonitor;

        public bool IsAnimating => animator.Running;

        public void Dispose()
        {
            dock?.Dispose();
            dock = null;
        }

        /// <summary>The hotkey was pressed. A summon goes to the monitor under the cursor at this moment.</summary>
        public void Toggle()
        {
            summonMonitor = Monitors.FromCursor();
            Execute(model.Toggle());
        }

        private void Execute(IReadOnlyList<DockCommand> commands)
        {
            foreach (DockCommand command in commands)
            {
                switch (command)
                {
                    case DockCommand.Summon:
                        StartSummon();
                        break;

                    case DockCommand.BeginDismiss:
                        // A dismissing dock no longer needs to capture clicks.
                        dock?.DestroyInput();
                        animator.Start(PanelAnimation.Dismiss);
                        Console.WriteLine("Dock: dismiss.");
                        break;

                    case DockCommand.Recover:
                        animator.Start(PanelAnimation.Recover);
                        Console.WriteLine("Dock: dismissal interrupted, recovering.");
                        break;
                }
            }
        }

        private void StartSummon()
        {
            BarLayout layout = DockPlacement.Bottom(summonMonitor.WorkArea, summonMonitor.Dpi, Preset);

            dock = new FloatingPanel(
                devices,
                layout,
                summonMonitor.Dpi,
                Style,
                (width, height) => DrawDock(devices, width, height),
                "ScratchGround dock");

            animator.PrepareSummon(dock);
            dock.Show();
            animator.Start(PanelAnimation.Summon);
            Console.WriteLine($"Dock: summon, visible dock {layout.Visual}, DPI {summonMonitor.Dpi}.");
        }

        /// <summary>Produces one frame of the running animation, and finishes it when its time is up.</summary>
        public void Tick()
        {
            if (!animator.Running || dock is null)
            {
                return;
            }

            if (!animator.Advance(dock))
            {
                return;
            }

            if (animator.Kind == PanelAnimation.Dismiss)
            {
                dock.Dispose();
                dock = null;
            }
            else
            {
                // Rest state: the dock blocks clicks.
                dock.CreateInput(
                    "ScratchGround dock input",
                    clicked: () => Console.WriteLine("Dock: click captured (nothing underneath received it)."));
            }

            Execute(model.TransitionFinished());
        }
    }
}
