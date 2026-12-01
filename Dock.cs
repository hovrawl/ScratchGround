using System.ComponentModel;
using System.Diagnostics;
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
/// command ends the program.
///
/// Its content is a header with one button and placeholder tiles. The button follows
/// <see cref="ButtonModel"/>: hover and press change its appearance, the pointer is captured while it is
/// held, and releasing over it activates it (each activation adds a dot to the header, since there is no
/// text yet). Only the rectangle that changed is redrawn, and only when the state changes.
///
/// Text is drawn with DirectWrite through <see cref="TextService"/>: the button's label is measured and the
/// button is sized from it, and the tiles carry labels that exercise trimming with an ellipsis, wrapping with
/// clipping, right-to-left text, other scripts, and color emoji.
///
/// A new dot buds out of the previous one like a dividing cell (<see cref="DotStrip"/>). The dots are not
/// their own visuals: they live in the dock's one surface, so while they move the dots' rectangle is
/// redrawn every frame, and frames are produced only until they settle. The console reports what that
/// cost.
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

    private const int HotKeyAlreadyRegistered = 1409;

    // Redraw a little beyond the button so anti-aliased edges are fully replaced.
    private const int ButtonRedrawMargin = 2;
    private const int MaxDots = 24;
    private const float DotSize = 14;
    private const float DotGap = 6;

    private const string ButtonLabel = "Add item";
    private const double ButtonPadding = 20;
    private const double ButtonMinimumWidth = 96;

    private static readonly TextStyle ButtonTextStyle = new("Segoe UI", 14, 600);
    private static readonly TextStyle TileTextStyle = new("Segoe UI", 14);

    // Tile labels, chosen to exercise the text path: short, too long for the tile (ellipsis), Japanese,
    // Arabic (right to left, mixed with Latin), emoji first (so the ellipsis cannot hide them) then Greek
    // and Cyrillic, and a wrapping paragraph
    // that is clipped at the bottom of its tile.
    private static readonly (string Text, bool Wrap)[] TileLabels =
    [
        ("Inbox", false),
        ("A very long title that cannot fit in a small tile, so it ends in an ellipsis", false),
        ("日本語のテキストとカタカナ", false),
        ("مرحبا بالعالم — right-to-left text", false),
        ("🙂🎉 Ελληνικά, Кириллица", false),
        ("This paragraph wraps onto several lines and is clipped at the bottom of its tile, because there is more text than room for it.", true)
    ];

    // Logical units of room around the dots' slots that a per-frame redraw also covers (the overshoot,
    // and the antialiased edges).
    private const float DotRedrawMargin = 8;

    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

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
        using var text = new TextService(devices);
        using var dock = new DockController(devices, text);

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
        Console.WriteLine("Click the button in the dock's header: each click adds a dot. Press on it and drag off before releasing to cancel.");
        Console.WriteLine("Clicks on the dock are captured; clicks on its shadow pass through. Right-click the tray icon and choose Close.");

        return FloatingWindows.RunLoop(() => dock.IsAnimating, dock.Tick);
    }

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

    /// <summary>
    /// The dock's content and the state it is drawn from: one button (see <see cref="ButtonModel"/>), the
    /// number of times it was activated, and placeholder tiles. Drawing reads this state, so a partial
    /// redraw of any rectangle shows the current appearance.
    /// </summary>
    private sealed class DockContent(GraphicsDevices devices, TextService text)
    {
        private readonly ButtonModel button = new();
        private readonly DotStrip dots = new(DotSize, DotGap, (float)DockContentLayout.Padding, MaxDots);
        private int activations;
        private uint dpi = Placement.BaseDpi;
        private PixelRect buttonBounds;
        private PixelRect headerBounds;
        private TextSize labelSize;

        /// <summary>
        /// Sets the geometry for a dock of this width and forgets any press in progress. The button is sized
        /// from its measured label, so the box fits exactly the text that is drawn in it.
        /// </summary>
        public void Layout(int dockWidthPixels, uint dpi)
        {
            this.dpi = dpi;
            labelSize = text.Measure(ButtonLabel, ButtonTextStyle);
            double buttonWidth = ButtonMetrics.Width(labelSize.Width, ButtonPadding, ButtonMinimumWidth);
            buttonBounds = DockContentLayout.Button(dockWidthPixels, dpi, buttonWidth);
            headerBounds = DockContentLayout.Header(dockWidthPixels, dpi);
            button.Reset();
            dots.SettleAll();
        }

        /// <summary>True while a dot is still moving, so frames are needed.</summary>
        public bool DotsAnimating => dots.IsAnimating(Now());

        /// <summary>
        /// The rectangle covering every dot slot (and the room they overshoot into), for a per-frame redraw.
        /// Shapes never leave it, so clearing it each frame erases the previous frame completely.
        /// </summary>
        public PixelRect? DotsDirtyRect()
        {
            if (dots.Count == 0)
            {
                return null;
            }

            int margin = Placement.ToPhysical(DotRedrawMargin, dpi);
            int left = Math.Max(0, Placement.ToPhysical(dots.Slot(0).Left, dpi) - margin);
            int right = Placement.ToPhysical(dots.Slot(dots.Count - 1).Right, dpi) + margin;

            return new PixelRect(left, 0, right - left, headerBounds.Height);
        }

        /// <summary>Forgets any hover or press, for example when the dock's input window goes away.</summary>
        public void Reset()
        {
            button.Reset();
        }

        public int Activations => activations;

        /// <summary>The rectangle to redraw for a result: the header after an activation, otherwise just the button.</summary>
        public PixelRect? DirtyRect(ButtonResult result)
        {
            if (result.Activated)
            {
                return headerBounds;
            }

            return result.Changed ? buttonBounds.Inflate(ButtonRedrawMargin) : null;
        }

        public ButtonResult PointerMoved(int x, int y)
        {
            return button.PointerMoved(HitTesting.Contains(buttonBounds, x, y));
        }

        public ButtonResult PointerLeft()
        {
            return button.PointerLeft();
        }

        public ButtonResult ButtonDown(int x, int y)
        {
            return button.ButtonDown(HitTesting.Contains(buttonBounds, x, y));
        }

        public ButtonResult ButtonUp(int x, int y)
        {
            ButtonResult result = button.ButtonUp(HitTesting.Contains(buttonBounds, x, y));

            if (result.Activated)
            {
                activations++;
                dots.TryAdd(Now());
            }

            return result;
        }

        public ButtonResult CaptureLost()
        {
            return button.CaptureLost();
        }

        /// <summary>Draws the whole dock (width and height in logical units).</summary>
        public void Draw(float width, float height)
        {
            float scale = (float)Placement.BaseDpi / dpi;

            devices.FillRoundedRectangle(
                0,
                0,
                width,
                height,
                DockCornerRadius,
                new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.90f });

            DrawActivationDots();
            DrawButton(scale);
            DrawTiles(width, height);
        }

        /// <summary>One dot per activation, in the header's left side, in its shape at this instant.</summary>
        private void DrawActivationDots()
        {
            float centerY = (float)DockContentLayout.HeaderHeight / 2;
            var white = new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.85f };

            foreach (DotRect dot in dots.Rects(Now()))
            {
                if (dot.Width <= 0 || dot.Height <= 0)
                {
                    continue;
                }

                // A capsule: fully rounded ends, so a stretched dot looks like a stretched cell.
                devices.FillRoundedRectangle(
                    dot.Left,
                    centerY - dot.Height / 2,
                    dot.Right,
                    centerY + dot.Height / 2,
                    Math.Min(dot.Width, dot.Height) / 2,
                    white);
            }
        }

        private void DrawButton(float scale)
        {
            float left = buttonBounds.X * scale;
            float top = buttonBounds.Y * scale;
            float right = buttonBounds.Right * scale;
            float bottom = buttonBounds.Bottom * scale;

            D2D1_COLOR_F fill = button.Visual switch
            {
                ButtonVisual.Pressed => new D2D1_COLOR_F { r = 0.16f, g = 0.42f, b = 0.78f, a = 1 },
                ButtonVisual.Hover => new D2D1_COLOR_F { r = 0.45f, g = 0.72f, b = 1.00f, a = 1 },
                _ => new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 1 }
            };

            devices.FillRoundedRectangle(left, top, right, bottom, 8, fill);

            // The label, centered using the same measured size the button was sized from.
            text.DrawLine(
                ButtonLabel,
                ButtonTextStyle,
                (left + right) / 2 - labelSize.Width / 2,
                (top + bottom) / 2 - labelSize.Height / 2,
                new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.98f });
        }

        /// <summary>Placeholder tiles filling the area below the header.</summary>
        private void DrawTiles(float width, float height)
        {
            const float padding = 24;
            const float gap = 16;
            const float tileWidth = 150;
            const float tileHeight = 100;

            int index = 0;

            for (float y = (float)DockContentLayout.HeaderHeight; y + tileHeight <= height - padding; y += tileHeight + gap)
            {
                for (float x = padding; x + tileWidth <= width - padding; x += tileWidth + gap)
                {
                    devices.FillRoundedRectangle(
                        x,
                        y,
                        x + tileWidth,
                        y + tileHeight,
                        12,
                        TileColors[index % TileColors.Length]);

                    // Inset by 10 on every side; the text is clipped to this box.
                    (string label, bool wrap) = TileLabels[index % TileLabels.Length];
                    text.DrawInBox(
                        label,
                        TileTextStyle,
                        x + 10,
                        y + 10,
                        tileWidth - 20,
                        tileHeight - 20,
                        wrap,
                        new D2D1_COLOR_F { r = 0.07f, g = 0.09f, b = 0.12f, a = 1 });
                    index++;
                }
            }
        }
    }

    /// <summary>Owns the (at most one) dock and applies the commands from <see cref="DockVisibilityModel"/>.</summary>
    private sealed class DockController(GraphicsDevices devices, TextService text) : IDisposable
    {
        private readonly DockVisibilityModel model = new();
        private readonly PanelAnimator animator = new(devices, SummonTravel);
        private readonly DockContent content = new(devices, text);

        private FloatingPanel? dock;
        private MonitorInfo summonMonitor;

        // Frames for the dots (they are drawn into the dock's surface, not their own visuals). One more
        // frame is drawn after they stop, to show the settled state.
        private bool dotsFinalFrame;
        private long dotsLastFrame;
        private int dotFrames;
        private double dotLongestGapMilliseconds;
        private double dotRedrawMilliseconds;
        private double dotLongestRedrawMilliseconds;

        public bool IsAnimating => animator.Running || (dock is not null && (dotsFinalFrame || content.DotsAnimating));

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
                        // A dismissing dock no longer needs to capture clicks; destroying the input window
                        // also ends any capture, so forget the press.
                        dock?.DestroyInput();
                        content.Reset();
                        dotsFinalFrame = false;
                        animator.Start(PanelAnimation.Dismiss);
                        Console.WriteLine("Dock: dismiss.");
                        Console.WriteLine($"Dock: {text.CacheReport()}");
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
            content.Layout(layout.VisualInWindow.Width, summonMonitor.Dpi);

            dock = new FloatingPanel(
                devices,
                layout,
                summonMonitor.Dpi,
                Style,
                content.Draw,
                "ScratchGround dock");

            animator.PrepareSummon(dock);
            dock.Show();
            animator.Start(PanelAnimation.Summon);
            Console.WriteLine($"Dock: summon, visible dock {layout.Visual}, DPI {summonMonitor.Dpi}.");
        }

        /// <summary>Redraws what a pointer event changed, if anything. Never runs per frame.</summary>
        private void Apply(ButtonResult result)
        {
            PixelRect? dirty = content.DirtyRect(result);

            if (dirty is PixelRect rect)
            {
                dock?.Redraw(rect);
            }
        }

        private InputRegion CreateInputRegion()
        {
            return new InputRegion
            {
                PointerMoved = (x, y) => Apply(content.PointerMoved(x, y)),
                Left = () => Apply(content.PointerLeft()),
                ButtonDown = (x, y) =>
                {
                    ButtonResult result = content.ButtonDown(x, y);
                    Apply(result);
                    return result.CaptureWanted;
                },
                ButtonUp = (x, y) =>
                {
                    ButtonResult result = content.ButtonUp(x, y);

                    if (result.Activated)
                    {
                        Console.WriteLine($"Dock: button activated ({content.Activations} so far).");
                    }
                    else
                    {
                        Console.WriteLine("Dock: press released without activating the button.");
                    }

                    Apply(result);
                },
                CaptureLost = () =>
                {
                    ButtonResult result = content.CaptureLost();

                    if (result.Changed)
                    {
                        Console.WriteLine("Dock: capture lost, press cancelled.");
                    }

                    Apply(result);
                }
            };
        }

        /// <summary>Produces one frame: the panel animation if one is running, and the dots if they are moving.</summary>
        public void Tick()
        {
            if (dock is null)
            {
                return;
            }

            if (animator.Running && animator.Advance(dock))
            {
                FinishPanelAnimation(dock);
            }

            if (dock is not null)
            {
                RedrawDots(dock);
            }
        }

        private void FinishPanelAnimation(FloatingPanel finished)
        {
            if (animator.Kind == PanelAnimation.Dismiss)
            {
                finished.Dispose();
                dock = null;
            }
            else
            {
                // Rest state: the dock blocks clicks and handles the pointer for its button.
                finished.CreateInput("ScratchGround dock input", CreateInputRegion());
            }

            Execute(model.TransitionFinished());
        }

        /// <summary>
        /// Redraws the dots' rectangle with their shapes at this instant. This is the cost of animating things
        /// that are not their own visuals: a partial redraw (clear, replay the content clipped to the rectangle)
        /// and a commit, every frame, until they settle; the console reports it.
        /// </summary>
        private void RedrawDots(FloatingPanel target)
        {
            bool moving = content.DotsAnimating;

            if (!moving && !dotsFinalFrame)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();

            if (!dotsFinalFrame)
            {
                // The first frame of a new run.
                dotFrames = 0;
                dotLongestGapMilliseconds = 0;
                dotRedrawMilliseconds = 0;
                dotLongestRedrawMilliseconds = 0;
            }
            else
            {
                dotLongestGapMilliseconds = Math.Max(
                    dotLongestGapMilliseconds,
                    Stopwatch.GetElapsedTime(dotsLastFrame, now).TotalMilliseconds);
            }

            dotsLastFrame = now;

            if (content.DotsDirtyRect() is PixelRect rect)
            {
                long before = Stopwatch.GetTimestamp();
                target.Redraw(rect);
                double milliseconds = Stopwatch.GetElapsedTime(before).TotalMilliseconds;

                dotFrames++;
                dotRedrawMilliseconds += milliseconds;
                dotLongestRedrawMilliseconds = Math.Max(dotLongestRedrawMilliseconds, milliseconds);
            }

            dotsFinalFrame = moving;

            if (!moving)
            {
                Console.WriteLine(
                    $"Dock: dots settled after {dotFrames} frames; redraw CPU time per frame average {dotRedrawMilliseconds / Math.Max(1, dotFrames):F2} ms, longest {dotLongestRedrawMilliseconds:F2} ms (not GPU time); longest gap between frames {dotLongestGapMilliseconds:F1} ms. Idle.");
            }
        }
    }
}
