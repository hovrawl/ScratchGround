using System.Diagnostics;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// Stage 3 spike: a transparent window presented through DirectComposition, with several
/// visuals whose composition surfaces are drawn by Direct2D.
/// Slice 3a: one visual. Slice 3b: a base and two overlays with their own offset, opacity
/// and z-order. Slice 3c: redrawing only a dirty rectangle of a surface. Slice 3d: rounded
/// corners drawn into a surface (blue card) vs a rounded visual clip (orange card), compared
/// under non-uniform scale. Slice 3e: summon/dismiss animation driven from elapsed time, with
/// frames scheduled only while animating. Slice 3f: each card gets a shadow as a separate visual
/// behind it, rendered with the Direct2D Shadow effect (blue) or a nine-sliced pre-blurred tile
/// (orange). Slice 3g: input over the transparent margin, with six switchable modes (the I key).
/// Throwaway exploration code, started with <c>dotnet run -- composition</c>.
/// </summary>
internal static unsafe class CompositionSpike
{
    private const string ClassName = "ScratchGround.CompositionSpike";
    private const string WindowTitle = "ScratchGround composition spike";

    // Logical units (1 unit = 1 pixel at 96 DPI). The window is larger than the visible
    // shape so there is a transparent margin, as a shadow will later need.
    private const double WindowWidth = 640;
    private const double WindowHeight = 420;
    private const float ShapeInset = 48;
    private const float CornerRadius = 20;

    // How far an arrow key nudges overlay 2, in logical units.
    private const double NudgeStep = 8;

    // Extra logical units around a pill that a partial update redraws.
    private const float DirtyMargin = 6;

    private const float CardCornerRadius = 14;

    // Shadow, in logical units. The margin is about three standard deviations, where the blur has
    // faded out; the shadow surface is the card plus this margin on every side.
    private const float ShadowSigma = 10;
    private const float ShadowMargin = 30;
    private const float ShadowOffsetY = 8;
    private const float ShadowOpacity = 0.5f;

    private enum ShadowKind
    {
        None,
        Effect,
        NineSlice
    }

    /// <summary>How the window treats clicks over its transparent margin (the I key cycles).</summary>
    private enum InputMode
    {
        /// <summary>The whole window is a drag region and captures every click (the baseline).</summary>
        CaptureAll,

        /// <summary>WM_NCHITTEST returns HTTRANSPARENT over the margin.</summary>
        HitTestTransparent,

        /// <summary>SetWindowRgn restricts the window to the panel; the margin is not part of the window.</summary>
        WindowRegion,

        /// <summary>WS_EX_LAYERED | WS_EX_TRANSPARENT is toggled from a timer that polls the cursor.</summary>
        ClickThroughToggle,

        /// <summary>The window is only the panel at rest, and grows to the full envelope while animating.</summary>
        TightWindow,

        /// <summary>
        /// The visual window is fully click-through; a separate empty, non-activating input window,
        /// shaped to the panel with SetWindowRgn, captures input over the panel only. No polling.
        /// </summary>
        InputWindow
    }

    private const string InputClassName = "ScratchGround.InputWindow";
    private const string InputWindowTitle = "ScratchGround input window";

    private static readonly WNDPROC InputWindowProcedure = InputWndProc;
    private static bool inputClassRegistered;
    private static bool hoverTracking;

    // Returned from WM_NCHITTEST to let the hit test continue to the window beneath.
    private const nint HitTransparent = -1;

    private const uint InputTimerId = 2;
    private const uint InputTimerMilliseconds = 30;

    // How far above its resting position a summoned card starts, in logical units.
    private const float SummonTravel = 90;

    // Presets the Q key cycles through for both cards: scale X, scale Y, description.
    private static readonly (float X, float Y, string Name)[] ScalePresets =
    [
        (1f, 1f, "rest"),
        (1.25f, 0.55f, "squish: wider and shorter"),
        (0.75f, 1.30f, "stretch: narrower and taller")
    ];

    // Retained native callback: keep the delegate rooted.
    private static readonly WNDPROC WindowProcedure = WndProc;

    // A failure in the window procedure is captured here and rethrown after the loop,
    // because managed exceptions must not escape a native callback.
    private static Exception? callbackFailure;

    // Set once the scene exists; the window procedure can run before then.
    private static Scene? currentScene;

    public static int Run()
    {
        var instance = PInvoke.GetModuleHandle((PCWSTR)null);

        if (instance.IsNull)
        {
            throw Native.LastError("Getting the module handle failed.");
        }

        MonitorInfo monitor = Monitors.FromCursor();
        PixelRect placement = Placement.Centered(
            monitor.WorkArea,
            monitor.Dpi,
            WindowWidth,
            WindowHeight);

        fixed (char* classNamePointer = ClassName)
        fixed (char* windowTitlePointer = WindowTitle)
        {
            // No background brush: the window has no GDI-drawn content at all.
            var windowClass = new WNDCLASSW
            {
                lpfnWndProc = WindowProcedure,
                hInstance = instance,
                lpszClassName = classNamePointer,
                hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW)
            };

            if (PInvoke.RegisterClass(in windowClass) == 0)
            {
                throw Native.LastError("Registering the spike window class failed.");
            }

            // WS_EX_NOREDIRECTIONBITMAP: DWM allocates no redirection surface, so what
            // is visible comes only from the DirectComposition visual tree.
            HWND window = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP,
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
                throw Native.LastError("Creating the spike window failed.");
            }

            using var scene = new Scene(window, placement.Width, placement.Height, monitor.Dpi, placement);
            currentScene = scene;

            Console.WriteLine("Composition spike keys:");
            Console.WriteLine("  1 / 2      toggle opacity of overlay 1 / overlay 2");
            Console.WriteLine("  Z          swap the z-order of the two overlays");
            Console.WriteLine("  Arrow keys move overlay 2");
            Console.WriteLine("  H          toggle the blue pill highlight (redraws only its rectangle)");
            Console.WriteLine("  S          change the panel tint WITHOUT redrawing (makes the next partial update visible)");
            Console.WriteLine("  R          redraw the whole base surface");
            Console.WriteLine("  A          dismiss / summon both cards (bounce, squash, fade); prints frame statistics");
            Console.WriteLine("  I          cycle input mode: capture all / HTTRANSPARENT / window region / click-through toggle / tight window / input window");
            Console.WriteLine("             (in input-window mode the spike window is click-through: Alt+Tab back to it to press keys)");
            Console.WriteLine("             (after clicking through to another app, click the panel to give this window focus before pressing keys)");
            Console.WriteLine("  X          re-render both shadows 30x and print CPU time per call (blue = Shadow effect, orange = nine-slice)");
            Console.WriteLine("  Q          cycle scale presets on both cards (blue = drawn rounding, orange = rounded clip)");
            Console.WriteLine("  Escape     close");

            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOW);

            MSG message = default;
            bool quit = false;

            while (!quit)
            {
                if (scene.IsAnimating)
                {
                    // Frame mode: drain pending messages without blocking, draw one frame, then
                    // wait for the next display refresh. This is not a busy loop: DwmFlush blocks
                    // until DWM has composed, and the loop returns to GetMessage when the
                    // animation ends.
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

                    scene.Tick();

                    // If DWM composition is unavailable DwmFlush fails immediately; sleep instead
                    // of spinning.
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

            currentScene = null;

            if (callbackFailure is not null)
            {
                ExceptionDispatchInfo.Capture(callbackFailure).Throw();
            }

            return unchecked((int)message.wParam.Value);
        }
    }

    /// <summary>
    /// Window procedure for the empty input window. It draws nothing and never activates; it only
    /// proves that input over its region is captured, and reports hover, with no polling.
    /// </summary>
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
                        Console.WriteLine("Input window: hover entered the bar.");
                    }

                    return default;

                case PInvoke.WM_MOUSELEAVE:
                    hoverTracking = false;
                    Console.WriteLine("Input window: hover left the bar.");
                    return default;

                case PInvoke.WM_LBUTTONDOWN:
                {
                    int clientX = unchecked((short)(lParam.Value & 0xFFFF));
                    int clientY = unchecked((short)((lParam.Value >> 16) & 0xFFFF));
                    currentScene?.OnInputWindowClick(clientX, clientY);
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

    private static void EnsureInputWindowClass(HMODULE instance)
    {
        if (inputClassRegistered)
        {
            return;
        }

        fixed (char* className = InputClassName)
        {
            var windowClass = new WNDCLASSW
            {
                lpfnWndProc = InputWindowProcedure,
                hInstance = instance,
                lpszClassName = className,
                hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW)
            };

            if (PInvoke.RegisterClass(in windowClass) == 0)
            {
                throw Native.LastError("Registering the input window class failed.");
            }
        }

        inputClassRegistered = true;
    }

    private static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            switch (message)
            {
                case PInvoke.WM_NCHITTEST:
                {
                    // lParam holds signed screen coordinates (negative on monitors left of or above the primary).
                    int screenX = unchecked((short)(lParam.Value & 0xFFFF));
                    int screenY = unchecked((short)((lParam.Value >> 16) & 0xFFFF));

                    return new LRESULT(currentScene?.HitTestWindow(window, screenX, screenY) ?? (nint)PInvoke.HTCAPTION);
                }

                case PInvoke.WM_LBUTTONDOWN:
                {
                    // lParam holds signed client coordinates.
                    int clientX = unchecked((short)(lParam.Value & 0xFFFF));
                    int clientY = unchecked((short)((lParam.Value >> 16) & 0xFFFF));
                    currentScene?.OnClick(clientX, clientY);
                    return default;
                }

                case PInvoke.WM_TIMER:
                    currentScene?.OnTimer();
                    return default;

                case PInvoke.WM_KEYDOWN:
                    var key = (VIRTUAL_KEY)wParam.Value;

                    if (key == VIRTUAL_KEY.VK_ESCAPE)
                    {
                        PInvoke.DestroyWindow(window);
                    }
                    else
                    {
                        currentScene?.HandleKey(key);
                    }

                    return default;

                case PInvoke.WM_CLOSE:
                    PInvoke.DestroyWindow(window);
                    return default;

                case PInvoke.WM_DESTROY:
                    PInvoke.PostQuitMessage(0);
                    return default;
            }
        }
        catch (Exception exception)
        {
            callbackFailure ??= exception;
            PInvoke.DestroyWindow(window);
            return default;
        }

        return PInvoke.DefWindowProc(window, message, wParam, lParam);
    }

    /// <summary>
    /// One visual with its own composition surface. Moving, fading, and reordering a layer
    /// only changes visual properties, so the surface is not redrawn. The draw callback
    /// receives the surface size in logical units and can be replayed for a dirty rectangle.
    /// </summary>
    private sealed class Layer(
        IDCompositionVisual visual,
        IDCompositionEffectGroup effect,
        IDCompositionSurface surface,
        int widthPixels,
        int heightPixels,
        Action<float, float> draw)
    {
        // Resting state: set by layout/keys. The presentation (animation) is applied on top of it.
        private float restX;
        private float restY;
        private float baseScaleX = 1;
        private float baseScaleY = 1;
        private Presentation presentation = Presentation.Rest;
        private float pixelsPerLogical = 1;

        /// <summary>The visual that holds the surface.</summary>
        public IDCompositionVisual Visual { get; } = visual;

        /// <summary>
        /// The visual the root orders and offsets: the content visual itself, or a container
        /// that carries a rounded clip when rounding is done by clipping.
        /// </summary>
        public IDCompositionVisual Outer { get; set; } = visual;

        public IDCompositionRectangleClip? Clip { get; set; }

        public IDCompositionScaleTransform? Scale { get; set; }

        public IDCompositionSurface Surface { get; } = surface;

        public int WidthPixels { get; } = widthPixels;

        public int HeightPixels { get; } = heightPixels;

        public Action<float, float> Draw { get; } = draw;

        // Shadow: a separate visual behind the content. It has its own surface (the card plus the
        // shadow margin), opacity, and scale, all kept in step with the content.
        public ShadowKind Shadow { get; set; }

        public IDCompositionSurface? ShadowSurface { get; set; }

        public IDCompositionEffectGroup? ShadowEffect { get; set; }

        public IDCompositionScaleTransform? ShadowScale { get; set; }

        public int ShadowWidthPixels { get; set; }

        public int ShadowHeightPixels { get; set; }

        /// <summary>The resting opacity (set by the 1/2 keys). The presentation multiplies it.</summary>
        public float BaseOpacity { get; private set; } = 1;

        /// <summary>False once the card is effectively invisible (fully faded or dismissed).</summary>
        public bool IsVisible => BaseOpacity * presentation.Opacity > 0.05f;

        /// <summary>
        /// Where the content is on screen right now, in the parent's pixel coordinates: the resting
        /// offset plus the animated offset, scaled about the center by the resting and animated scale.
        /// This is what input should hit-test against, not the resting rectangle.
        /// </summary>
        public PixelRect CurrentBounds()
        {
            var rect = new PixelRect(
                (int)MathF.Round(restX + presentation.OffsetX * pixelsPerLogical),
                (int)MathF.Round(restY + presentation.OffsetY * pixelsPerLogical),
                WidthPixels,
                HeightPixels);

            return HitTesting.ScaledAboutCenter(
                rect,
                baseScaleX * presentation.ScaleX,
                baseScaleY * presentation.ScaleY);
        }

        /// <summary>Sets the resting offset from the parent visual, in physical pixels.</summary>
        public void SetOffset(int x, int y)
        {
            restX = x;
            restY = y;
            ApplyOffset();
        }

        public void MoveBy(int dx, int dy)
        {
            restX += dx;
            restY += dy;
            ApplyOffset();
        }

        public void SetBaseOpacity(float opacity)
        {
            BaseOpacity = opacity;
            ApplyOpacity();
        }

        /// <summary>Sets the resting scale (the Q key presets). The presentation multiplies it.</summary>
        public void SetBaseScale(float scaleX, float scaleY)
        {
            baseScaleX = scaleX;
            baseScaleY = scaleY;
            ApplyScale();
        }

        /// <summary>
        /// Applies an animated presentation on top of the resting state. Offsets in the presentation
        /// are logical units and are converted with <paramref name="pixelsPerLogical"/>. The resting
        /// state is never modified, so clearing the presentation returns to it exactly.
        /// </summary>
        public void SetPresentation(Presentation value, float pixelsPerLogical)
        {
            presentation = value;
            this.pixelsPerLogical = pixelsPerLogical;
            ApplyOffset();
            ApplyScale();
            ApplyOpacity();
        }

        private void ApplyOffset()
        {
            Outer.SetOffsetX(restX + presentation.OffsetX * pixelsPerLogical);
            Outer.SetOffsetY(restY + presentation.OffsetY * pixelsPerLogical);
        }

        private void ApplyOpacity()
        {
            float opacity = BaseOpacity * presentation.Opacity;
            effect.SetOpacity(opacity);
            ShadowEffect?.SetOpacity(opacity);
        }

        /// <summary>
        /// Scales the content about its center. When rounding is done by a clip on the container,
        /// the clip rectangle follows the scaled bounds, so the corner radius stays constant.
        /// </summary>
        private void ApplyScale()
        {
            if (Scale is null)
            {
                return;
            }

            float scaleX = baseScaleX * presentation.ScaleX;
            float scaleY = baseScaleY * presentation.ScaleY;

            Scale.SetScaleX(scaleX);
            Scale.SetScaleY(scaleY);
            ShadowScale?.SetScaleX(scaleX);
            ShadowScale?.SetScaleY(scaleY);

            if (Clip is not null)
            {
                float halfWidth = WidthPixels / 2f;
                float halfHeight = HeightPixels / 2f;
                Clip.SetLeft(halfWidth * (1 - scaleX));
                Clip.SetRight(halfWidth * (1 + scaleX));
                Clip.SetTop(halfHeight * (1 - scaleY));
                Clip.SetBottom(halfHeight * (1 + scaleY));
            }
        }
    }

    /// <summary>
    /// Owns the graphics device chain and the visual tree for the spike window.
    /// Everything runs on the UI thread that created it.
    /// </summary>
    private sealed class Scene : IDisposable
    {
        // Base panel tints. Switching tint without redrawing makes a partial update visible.
        private static readonly D2D1_COLOR_F[] PanelTints =
        [
            new() { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.88f },
            new() { r = 0.08f, g = 0.26f, b = 0.14f, a = 0.88f },
            new() { r = 0.28f, g = 0.08f, b = 0.24f, a = 0.88f }
        ];

        // Released in reverse order of creation.
        private readonly List<object> owned = [];

        private readonly ID2D1DeviceContext d2dContext;
        private readonly IDCompositionDevice compositionDevice;
        private readonly uint dpi;

        private readonly IDCompositionVisual root;
        private readonly Layer basePanel;
        private readonly Layer overlay1;
        private readonly Layer overlay2;

        // Overlay 2 starts above overlay 1.
        private bool overlay2IsAbove = true;

        // State the base panel is drawn from. Changing it does not redraw by itself.
        private int tintIndex;
        private bool pillHighlighted;
        private int scalePreset;

        // Pre-blurred tile shared by all nine-slice shadows; created on first use.
        private ID2D1Bitmap1? shadowTile;

        // Input experiment state.
        private readonly HWND window;
        private PixelRect fullWindowRect;
        private InputMode inputMode = InputMode.CaptureAll;
        private bool clickThrough;

        // Where the window's top-left corner is in content (layout) coordinates. Zero normally; the
        // tight window is offset by the margin, and the root visual is shifted the opposite way so the
        // content stays where it is on screen.
        private int contentOriginX;
        private int contentOriginY;

        // Transition state. The cards start visible.
        private bool cardsVisible = true;
        private bool animating;
        private bool transitionToVisible;
        private long transitionStart;
        private long lastFrame;
        private int frameCount;
        private double longestFrameMilliseconds;

        /// <summary>True while a transition is running and frames must be produced.</summary>
        public bool IsAnimating => animating;

        public Scene(HWND window, int widthPixels, int heightPixels, uint dpi, PixelRect windowRect)
        {
            this.dpi = dpi;
            this.window = window;
            fullWindowRect = windowRect;

            try
            {
                // Direct3D 11 device. BGRA support is required for Direct2D interop.
                PInvoke.D3D11CreateDevice(
                    null,
                    D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                    default,
                    D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                    default,
                    PInvoke.D3D11_SDK_VERSION,
                    out ID3D11Device d3dDevice,
                    out ID3D11DeviceContext d3dContext).ThrowOnFailure();
                Own(d3dDevice);
                Own(d3dContext);

                // The DXGI view of the same device is what Direct2D and DirectComposition consume.
                var dxgiDevice = Own((IDXGIDevice)d3dDevice);

                PInvoke.D2D1CreateDevice(dxgiDevice, default(D2D1_CREATION_PROPERTIES?), out ID2D1Device d2dDevice)
                    .ThrowOnFailure();
                Own(d2dDevice);

                d2dDevice.CreateDeviceContext(
                    D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE,
                    out d2dContext);
                Own(d2dContext);

                Guid compositionDeviceId = typeof(IDCompositionDevice).GUID;
                PInvoke.DCompositionCreateDevice2(dxgiDevice, &compositionDeviceId, out object compositionObject)
                    .ThrowOnFailure();
                compositionDevice = (IDCompositionDevice)compositionObject;
                Own(compositionDevice);

                // The target binds a visual tree to the window. topmost: true draws the tree
                // above any content of the window itself (there is none).
                compositionDevice.CreateTargetForHwnd(window, true, out IDCompositionTarget target);
                Own(target);

                // The root has no content; it only orders its children.
                compositionDevice.CreateVisual(out root);
                Own(root);

                // Base panel: a full-window surface with a transparent margin around the panel.
                basePanel = CreateLayer(
                    widthPixels * 96.0 / dpi,
                    heightPixels * 96.0 / dpi,
                    0,
                    0,
                    DrawBasePanel);

                // Blue card: drawn rounding; shadow from the Direct2D Shadow effect.
                overlay1 = CreateLayer(
                    260,
                    150,
                    50,
                    70,
                    (width, height) => DrawCard(
                        width,
                        height,
                        CardCornerRadius,
                        new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 0.92f }),
                    shadow: ShadowKind.Effect);

                // Orange card: drawn rounding too (the default, see PLAN.md); shadow from a nine-sliced
                // pre-blurred tile. Move it over the blue card with the arrow keys to see the shadow cast.
                overlay2 = CreateLayer(
                    260,
                    150,
                    320,
                    70,
                    (width, height) => DrawCard(
                        width,
                        height,
                        CardCornerRadius,
                        new D2D1_COLOR_F { r = 1.00f, g = 0.55f, b = 0.30f, a = 0.92f }),
                    shadow: ShadowKind.NineSlice);

                // Sibling order is explicit: each visual is inserted above the previous one.
                // With no reference visual, insertAbove: true means topmost.
                root.AddVisual(basePanel.Outer, true, null);
                root.AddVisual(overlay1.Outer, true, basePanel.Outer);
                root.AddVisual(overlay2.Outer, true, overlay1.Outer);

                target.SetRoot(root);
                compositionDevice.Commit();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            PInvoke.KillTimer(window, InputTimerId);
            DestroyInputWindow();

            for (int i = owned.Count - 1; i >= 0; i--)
            {
                Marshal.FinalReleaseComObject(owned[i]);
            }

            owned.Clear();
        }

        /// <summary>Changes visual properties or redraws part of a surface, then commits.</summary>
        public void HandleKey(VIRTUAL_KEY key)
        {
            int nudge = Placement.ToPhysical(NudgeStep, dpi);

            switch (key)
            {
                case VIRTUAL_KEY.VK_1:
                    overlay1.SetBaseOpacity(overlay1.BaseOpacity < 1 ? 1 : 0.4f);
                    break;

                case VIRTUAL_KEY.VK_2:
                    overlay2.SetBaseOpacity(overlay2.BaseOpacity < 1 ? 1 : 0.4f);
                    break;

                case VIRTUAL_KEY.VK_Z:
                    // Remove and re-insert overlay 2 on the other side of overlay 1.
                    root.RemoveVisual(overlay2.Outer);
                    root.AddVisual(overlay2.Outer, !overlay2IsAbove, overlay1.Outer);
                    overlay2IsAbove = !overlay2IsAbove;
                    break;

                case VIRTUAL_KEY.VK_LEFT:
                    overlay2.MoveBy(-nudge, 0);
                    break;

                case VIRTUAL_KEY.VK_RIGHT:
                    overlay2.MoveBy(nudge, 0);
                    break;

                case VIRTUAL_KEY.VK_UP:
                    overlay2.MoveBy(0, -nudge);
                    break;

                case VIRTUAL_KEY.VK_DOWN:
                    overlay2.MoveBy(0, nudge);
                    break;

                case VIRTUAL_KEY.VK_H:
                    // Only the blue pill's rectangle is redrawn; the rest of the surface is retained.
                    pillHighlighted = !pillHighlighted;
                    DrawSurface(basePanel, DirtyRectForPill());
                    break;

                case VIRTUAL_KEY.VK_S:
                    // State change only: the surface still shows the old tint everywhere.
                    tintIndex = (tintIndex + 1) % PanelTints.Length;
                    Console.WriteLine($"Tint changed to {tintIndex} without redrawing.");
                    return;

                case VIRTUAL_KEY.VK_R:
                    DrawSurface(basePanel, null);
                    break;

                case VIRTUAL_KEY.VK_A:
                    StartTransition();
                    return;

                case VIRTUAL_KEY.VK_I:
                    SetInputMode((InputMode)(((int)inputMode + 1) % Enum.GetValues<InputMode>().Length));
                    return;

                case VIRTUAL_KEY.VK_X:
                    TimeShadows();
                    break;

                case VIRTUAL_KEY.VK_Q:
                    scalePreset = (scalePreset + 1) % ScalePresets.Length;
                    (float scaleX, float scaleY, string name) = ScalePresets[scalePreset];
                    overlay1.SetBaseScale(scaleX, scaleY);
                    overlay2.SetBaseScale(scaleX, scaleY);
                    Console.WriteLine($"Scale preset: {name} ({scaleX} x {scaleY}).");
                    break;

                default:
                    return;
            }

            // Visual property changes and finished surface updates take effect on commit.
            compositionDevice.Commit();
        }

        /// <summary>
        /// Starts dismissing the cards if they are visible, or summoning them if hidden. Ignored while
        /// a transition is running; interruption and reversal are a stage 7 question.
        /// </summary>
        private void StartTransition()
        {
            if (animating)
            {
                return;
            }

            transitionToVisible = !cardsVisible;
            animating = true;
            frameCount = 0;
            longestFrameMilliseconds = 0;
            transitionStart = Stopwatch.GetTimestamp();
            lastFrame = transitionStart;

            Console.WriteLine(transitionToVisible ? "Summon started." : "Dismiss started.");

            if (inputMode == InputMode.TightWindow)
            {
                GrowToEnvelope();
            }
        }

        /// <summary>
        /// Produces one frame of the running transition from elapsed time (not from a frame count, so
        /// the animation takes the same time at any refresh rate), then commits it.
        /// </summary>
        public void Tick()
        {
            if (!animating)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();
            double elapsed = Stopwatch.GetElapsedTime(transitionStart, now).TotalSeconds;

            frameCount++;
            longestFrameMilliseconds = Math.Max(
                longestFrameMilliseconds,
                Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds);
            lastFrame = now;

            Presentation presentation = transitionToVisible
                ? Transitions.Summon(elapsed, SummonTravel)
                : Transitions.Dismiss(elapsed, SummonTravel);

            float pixelsPerLogical = (float)dpi / Placement.BaseDpi;
            overlay1.SetPresentation(presentation, pixelsPerLogical);
            overlay2.SetPresentation(presentation, pixelsPerLogical);
            compositionDevice.Commit();

            double duration = transitionToVisible ? Transitions.SummonSeconds : Transitions.DismissSeconds;

            if (elapsed >= duration)
            {
                animating = false;
                cardsVisible = transitionToVisible;

                if (inputMode == InputMode.TightWindow)
                {
                    ShrinkToRest();
                }

                Console.WriteLine(
                    $"{(transitionToVisible ? "Summon" : "Dismiss")} finished: {frameCount} frames in {elapsed * 1000:F0} ms " +
                    $"(average {elapsed * 1000 / frameCount:F1} ms per frame, longest gap {longestFrameMilliseconds:F1} ms). Idle.");
            }
        }

        private enum HitZone
        {
            Margin,
            Panel,
            BlueCard,
            OrangeCard
        }

        private int InsetPixels => Placement.ToPhysical(ShapeInset, dpi);

        /// <summary>
        /// Classifies a point in content (layout) coordinates: a visible card, the panel, or the
        /// transparent margin. Cards are tested at their current on-screen bounds (resting layout plus
        /// the animated presentation), topmost first, so input follows what is visible.
        /// </summary>
        private HitZone Classify(int contentX, int contentY)
        {
            var targets = new List<HitTarget>(3);
            Layer[] topToBottom = overlay2IsAbove ? [overlay2, overlay1] : [overlay1, overlay2];

            foreach (Layer card in topToBottom)
            {
                if (card.IsVisible)
                {
                    targets.Add(new HitTarget(card == overlay1 ? 1 : 2, card.CurrentBounds()));
                }
            }

            int inset = InsetPixels;
            targets.Add(new HitTarget(
                0,
                new PixelRect(inset, inset, basePanel.WidthPixels - 2 * inset, basePanel.HeightPixels - 2 * inset)));

            return HitTesting.Test(targets, contentX, contentY) switch
            {
                1 => HitZone.BlueCard,
                2 => HitZone.OrangeCard,
                0 => HitZone.Panel,
                _ => HitZone.Margin
            };
        }

        private PixelRect GetWindowRectNow()
        {
            PInvoke.GetWindowRect(window, out RECT rect);
            return new PixelRect(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);
        }

        private void SetWindowRect(PixelRect rect)
        {
            PInvoke.SetWindowPos(
                window,
                default,
                rect.X,
                rect.Y,
                rect.Width,
                rect.Height,
                SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }

        /// <summary>
        /// The WM_NCHITTEST answer for a screen point. Cards are client areas (they receive clicks),
        /// the panel is a drag region, and the margin depends on the input mode.
        /// </summary>
        public nint HitTestWindow(HWND hwnd, int screenX, int screenY)
        {
            if (inputMode == InputMode.CaptureAll)
            {
                return (nint)PInvoke.HTCAPTION;
            }

            PixelRect rect = GetWindowRectNow();
            HitZone zone = Classify(screenX - rect.X + contentOriginX, screenY - rect.Y + contentOriginY);

            return zone switch
            {
                HitZone.BlueCard or HitZone.OrangeCard => (nint)PInvoke.HTCLIENT,
                HitZone.Panel => (nint)PInvoke.HTCAPTION,
                _ => inputMode == InputMode.HitTestTransparent ? HitTransparent : (nint)PInvoke.HTCLIENT
            };
        }

        /// <summary>A client click (only cards are client areas), in client pixel coordinates.</summary>
        public void OnClick(int clientX, int clientY)
        {
            HitZone zone = Classify(clientX + contentOriginX, clientY + contentOriginY);
            Console.WriteLine($"Click at ({clientX},{clientY}): {zone}.");
        }

        /// <summary>Polls the cursor to toggle click-through (the only way to know while the window gets no mouse input).</summary>
        public void OnTimer()
        {
            if (inputMode != InputMode.ClickThroughToggle || !PInvoke.GetCursorPos(out Point cursor))
            {
                return;
            }

            PixelRect rect = GetWindowRectNow();
            bool overMargin = Classify(cursor.X - rect.X + contentOriginX, cursor.Y - rect.Y + contentOriginY)
                == HitZone.Margin;

            if (overMargin != clickThrough)
            {
                SetClickThrough(overMargin);
            }
        }

        private void SetInputMode(InputMode mode)
        {
            LeaveInputMode(inputMode);
            inputMode = mode;
            EnterInputMode(mode);

            Console.WriteLine($"Input mode: {mode}. {DescribeInputMode(mode)}");
        }

        private static string DescribeInputMode(InputMode mode)
        {
            return mode switch
            {
                InputMode.CaptureAll => "The whole window drags and captures every click.",
                InputMode.HitTestTransparent => "Panel drags, cards are clickable, the margin returns HTTRANSPARENT. Try clicking an app behind the margin.",
                InputMode.WindowRegion => "The window is clipped to the panel with SetWindowRgn. Move a card past the panel edge to see what the region does to drawing.",
                InputMode.ClickThroughToggle => "Click-through is switched on over the margin and off over the panel and cards, polling every 30 ms. Try clicking an app behind the margin.",
                InputMode.TightWindow => "At rest the window is just the panel. Press A: it grows to the full envelope while animating, then shrinks back.",
                InputMode.InputWindow => "The spike window is fully click-through (no timer). An invisible input window shaped to the panel captures clicks and hover over the panel only. Try clicking the margin (should reach the app behind) and the panel (should be blocked). Alt+Tab back to press keys.",
                _ => string.Empty
            };
        }

        private void EnterInputMode(InputMode mode)
        {
            switch (mode)
            {
                case InputMode.WindowRegion:
                    ApplyWindowRegion(window, Placement.ToPhysical(2, dpi));
                    break;

                case InputMode.ClickThroughToggle:
                    SetLayered(true);
                    PInvoke.SetTimer(window, InputTimerId, InputTimerMilliseconds, null);
                    break;

                case InputMode.InputWindow:
                    // The visual window passes every click through, set once, with no timer. The input
                    // window above takes over input for the panel. Both are topmost so that clicking an
                    // app behind the margin does not bury them.
                    SetLayered(true);
                    SetClickThrough(true);
                    SetTopmost(window, true);
                    CreateInputWindow();
                    break;

                case InputMode.TightWindow:
                    if (!animating)
                    {
                        ShrinkToRest();
                    }

                    break;
            }
        }

        private void LeaveInputMode(InputMode mode)
        {
            switch (mode)
            {
                case InputMode.WindowRegion:
                    // A null region removes the restriction. The system owns the old region handle.
                    PInvoke.SetWindowRgn(window, default, true);
                    break;

                case InputMode.ClickThroughToggle:
                    PInvoke.KillTimer(window, InputTimerId);
                    SetLayered(false);
                    break;

                case InputMode.TightWindow:
                    GrowToEnvelope();
                    break;

                case InputMode.InputWindow:
                    DestroyInputWindow();
                    SetTopmost(window, false);
                    SetLayered(false);
                    break;
            }
        }

        private HWND inputWindow;

        /// <summary>
        /// An empty window over the same rectangle as the visual window. It has no composition target, so
        /// it shows nothing, but it hit-tests normally; its region limits it to the panel. It never
        /// activates, so clicking it does not take focus from the app underneath.
        /// </summary>
        private void CreateInputWindow()
        {
            HMODULE instance = PInvoke.GetModuleHandle((PCWSTR)null);
            EnsureInputWindowClass(instance);
            PixelRect rect = GetWindowRectNow();

            fixed (char* className = InputClassName)
            fixed (char* title = InputWindowTitle)
            {
                inputWindow = PInvoke.CreateWindowEx(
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
            }

            if (inputWindow.IsNull)
            {
                throw Native.LastError("Creating the input window failed.");
            }

            // Exactly the panel's rounded rectangle, with no pad: nothing is drawn here.
            ApplyWindowRegion(inputWindow, 0);
            PInvoke.ShowWindow(inputWindow, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
        }

        private void DestroyInputWindow()
        {
            if (!inputWindow.IsNull)
            {
                PInvoke.DestroyWindow(inputWindow);
                inputWindow = default;
            }

            hoverTracking = false;
        }

        public void OnInputWindowClick(int clientX, int clientY)
        {
            Console.WriteLine($"Input window: click at ({clientX},{clientY}) captured over {Classify(clientX, clientY)}; nothing underneath received it.");
        }

        private static void SetTopmost(HWND target, bool topmost)
        {
            // HWND_TOPMOST is -1 and HWND_NOTOPMOST is -2.
            PInvoke.SetWindowPos(
                target,
                new HWND(topmost ? -1 : -2),
                0,
                0,
                0,
                0,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE
                | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }

        /// <summary>
        /// Restricts the window (drawing and input) to the panel plus a small pad, so the pad keeps the
        /// panel's anti-aliased edge intact. Rounded with an aliased GDI region, so its own edge is hard.
        /// </summary>
        private void ApplyWindowRegion(HWND target, int pad)
        {
            int inset = InsetPixels - pad;
            int radius = 2 * (Placement.ToPhysical(CornerRadius, dpi) + pad);

            HRGN region = PInvoke.CreateRoundRectRgn(
                inset,
                inset,
                basePanel.WidthPixels - inset + 1,
                basePanel.HeightPixels - inset + 1,
                radius,
                radius);

            // On success the window owns the region; on failure we must delete it.
            if (PInvoke.SetWindowRgn(target, region, true) == 0)
            {
                PInvoke.DeleteObject(new HGDIOBJ(region.Value));
                throw Native.LastError("Setting the window region failed.");
            }
        }

        private void SetLayered(bool layered)
        {
            // The extended style is 32 bits wide, so the non-Ptr accessors are sufficient.
            int style = PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

            if (layered)
            {
                style |= (int)WINDOW_EX_STYLE.WS_EX_LAYERED;
            }
            else
            {
                style &= ~((int)WINDOW_EX_STYLE.WS_EX_LAYERED | (int)WINDOW_EX_STYLE.WS_EX_TRANSPARENT);
                clickThrough = false;
            }

            PInvoke.SetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, style);

            if (layered)
            {
                // A layered window shows nothing until its attributes are set; fully opaque here.
                PInvoke.SetLayeredWindowAttributes(
                    window,
                    default,
                    255,
                    LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA);
            }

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

        private void SetClickThrough(bool on)
        {
            int style = PInvoke.GetWindowLong(window, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
            int flag = (int)WINDOW_EX_STYLE.WS_EX_TRANSPARENT;

            PInvoke.SetWindowLong(
                window,
                WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE,
                on ? style | flag : style & ~flag);
            clickThrough = on;
        }

        /// <summary>Grows the window to the full envelope (the original window rectangle), keeping the content where it is on screen.</summary>
        private void GrowToEnvelope()
        {
            if (contentOriginX == 0 && contentOriginY == 0)
            {
                return;
            }

            PixelRect current = GetWindowRectNow();
            SetWindowRect(new PixelRect(
                current.X - contentOriginX,
                current.Y - contentOriginY,
                fullWindowRect.Width,
                fullWindowRect.Height));

            contentOriginX = 0;
            contentOriginY = 0;
            ApplyRootOffset();
            compositionDevice.Commit();
        }

        /// <summary>Shrinks the window to the panel's rectangle, shifting the visual tree the opposite way so nothing moves on screen.</summary>
        private void ShrinkToRest()
        {
            if (contentOriginX != 0 || contentOriginY != 0)
            {
                return;
            }

            int inset = InsetPixels;
            PixelRect current = GetWindowRectNow();
            SetWindowRect(new PixelRect(
                current.X + inset,
                current.Y + inset,
                fullWindowRect.Width - 2 * inset,
                fullWindowRect.Height - 2 * inset));

            contentOriginX = inset;
            contentOriginY = inset;
            ApplyRootOffset();
            compositionDevice.Commit();
        }

        private void ApplyRootOffset()
        {
            root.SetOffsetX(-contentOriginX);
            root.SetOffsetY(-contentOriginY);
        }

        private T Own<T>(T comObject)
            where T : class
        {
            // Casting an RCW to another interface returns the same object; release it once.
            if (!owned.Any(existing => ReferenceEquals(existing, comObject)))
            {
                owned.Add(comObject);
            }

            return comObject;
        }

        /// <summary>
        /// Creates a visual with its own surface, draws it once, and positions it.
        /// Size and offset are in logical units; the surface itself is in physical pixels.
        /// </summary>
        private Layer CreateLayer(
            double logicalWidth,
            double logicalHeight,
            double logicalX,
            double logicalY,
            Action<float, float> draw,
            float? clipRadiusLogical = null,
            ShadowKind shadow = ShadowKind.None)
        {
            if (clipRadiusLogical is not null && shadow != ShadowKind.None)
            {
                throw new ArgumentException("A clipped layer cannot also have a shadow in this spike.");
            }
            int widthPixels = Placement.ToPhysical(logicalWidth, dpi);
            int heightPixels = Placement.ToPhysical(logicalHeight, dpi);

            compositionDevice.CreateVisual(out IDCompositionVisual visual);
            Own(visual);

            // The surface is in physical pixels; DrawSurface sets the Direct2D context DPI so
            // logical drawing is scaled to it.
            compositionDevice.CreateSurface(
                (uint)widthPixels,
                (uint)heightPixels,
                DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED,
                out IDCompositionSurface surface);
            Own(surface);

            // Opacity is an effect-group property in this DirectComposition interface version.
            compositionDevice.CreateEffectGroup(out IDCompositionEffectGroup effect);
            Own(effect);

            var layer = new Layer(visual, effect, surface, widthPixels, heightPixels, draw);
            DrawSurface(layer, null);

            visual.SetContent(surface);
            visual.SetEffect(effect);

            // Scale about the content's center. Created for every layer, at 1x1.
            compositionDevice.CreateScaleTransform(out IDCompositionScaleTransform scale);
            Own(scale);
            scale.SetCenterX(widthPixels / 2f);
            scale.SetCenterY(heightPixels / 2f);
            scale.SetScaleX(1);
            scale.SetScaleY(1);
            visual.SetTransform(scale);
            layer.Scale = scale;

            if (clipRadiusLogical is float radiusLogical)
            {
                // A container visual carries the rounded clip, in the container's own (pixel)
                // coordinates, and holds the content visual at (0, 0).
                compositionDevice.CreateVisual(out IDCompositionVisual container);
                Own(container);
                container.AddVisual(visual, true, null);

                compositionDevice.CreateRectangleClip(out IDCompositionRectangleClip clip);
                Own(clip);

                float radius = Placement.ToPhysical(radiusLogical, dpi);
                clip.SetLeft(0);
                clip.SetTop(0);
                clip.SetRight(widthPixels);
                clip.SetBottom(heightPixels);
                clip.SetTopLeftRadiusX(radius);
                clip.SetTopLeftRadiusY(radius);
                clip.SetTopRightRadiusX(radius);
                clip.SetTopRightRadiusY(radius);
                clip.SetBottomLeftRadiusX(radius);
                clip.SetBottomLeftRadiusY(radius);
                clip.SetBottomRightRadiusX(radius);
                clip.SetBottomRightRadiusY(radius);
                container.SetClip(clip);

                layer.Outer = container;
                layer.Clip = clip;
            }

            if (shadow != ShadowKind.None)
            {
                CreateShadow(layer, shadow);
            }

            layer.SetOffset(
                Placement.ToPhysical(logicalX, dpi),
                Placement.ToPhysical(logicalY, dpi));
            return layer;
        }

        private void DrawSurface(Layer layer, RECT? dirtyRect)
        {
            DrawIntoSurface(layer.Surface, layer.WidthPixels, layer.HeightPixels, dirtyRect, layer.Draw);
        }

        /// <summary>
        /// Draws into a composition surface. With a dirty rectangle (physical pixels, surface
        /// coordinates), only that rectangle is updated: the draw callback is replayed clipped to it,
        /// and the rest of the surface keeps its previous pixels. The callback receives the surface
        /// size in logical units.
        /// </summary>
        private void DrawIntoSurface(
            IDCompositionSurface surface,
            int widthPixels,
            int heightPixels,
            RECT? dirtyRect,
            Action<float, float> draw)
        {
            RECT dirty = dirtyRect
                ?? new RECT { left = 0, top = 0, right = widthPixels, bottom = heightPixels };

            Guid surfaceId = typeof(IDXGISurface).GUID;
            Point offset;

            // The returned object covers the whole surface texture. The offset is where the dirty
            // rectangle's top-left corner lives inside it; it is not necessarily the rectangle's
            // own position, so drawing must be translated by it.
            surface.BeginDraw(dirtyRect.HasValue ? &dirty : null, &surfaceId, out object updateObject, &offset);

            var dxgiSurface = (IDXGISurface)updateObject;
            ID2D1Bitmap1? target = null;
            bool clipPushed = false;

            try
            {
                var bitmapProperties = new D2D1_BITMAP_PROPERTIES1_unmanaged
                {
                    pixelFormat = new D2D1_PIXEL_FORMAT
                    {
                        format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                        alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED
                    },
                    dpiX = dpi,
                    dpiY = dpi,
                    bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET
                        | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW
                };

                d2dContext.CreateBitmapFromDxgiSurface(dxgiSurface, &bitmapProperties, out target);
                d2dContext.SetTarget(target);

                // SetTarget does not change the context's DPI (it stays at 96, or whatever was last
                // set), and the bitmap's DPI is not used for drawing. Without this call, logical
                // units would be drawn as raw pixels. Set it every time a target is set.
                d2dContext.SetDpi(dpi, dpi);

                float scale = (float)Placement.BaseDpi / dpi;

                // Surface point (x, y) lands at texture point (offset + (x, y) - dirty.TopLeft).
                var transform = new D2D_MATRIX_3X2_F();
                transform.m11 = 1;
                transform.m22 = 1;
                transform.dx = (offset.X - dirty.left) * scale;
                transform.dy = (offset.Y - dirty.top) * scale;

                d2dContext.BeginDraw();
                d2dContext.SetTransform(&transform);

                if (dirtyRect.HasValue)
                {
                    // Never touch pixels outside the dirty rectangle; the clip is in surface
                    // coordinates and is mapped through the transform above.
                    var clip = new D2D_RECT_F
                    {
                        left = dirty.left * scale,
                        top = dirty.top * scale,
                        right = dirty.right * scale,
                        bottom = dirty.bottom * scale
                    };
                    d2dContext.PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
                    clipPushed = true;
                }

                // The update rectangle's previous contents are undefined: every pixel must be written.
                var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
                d2dContext.Clear(&transparent);

                draw(widthPixels * scale, heightPixels * scale);

                if (clipPushed)
                {
                    d2dContext.PopAxisAlignedClip();
                    clipPushed = false;
                }

                d2dContext.EndDraw(null, null).ThrowOnFailure();
            }
            finally
            {
                d2dContext.SetTarget(null);

                if (target is not null)
                {
                    Marshal.FinalReleaseComObject(target);
                }

                Marshal.FinalReleaseComObject(dxgiSurface);
                surface.EndDraw();
            }
        }

        /// <summary>
        /// Builds the shadow for a card as a separate visual behind it, and groups the two so they
        /// share the card's offset. The shadow visual is the card plus a transparent margin on every
        /// side, shifted down by <see cref="ShadowOffsetY"/>.
        /// </summary>
        private void CreateShadow(Layer layer, ShadowKind kind)
        {
            int margin = Placement.ToPhysical(ShadowMargin, dpi);
            int offsetY = Placement.ToPhysical(ShadowOffsetY, dpi);
            int width = layer.WidthPixels + 2 * margin;
            int height = layer.HeightPixels + 2 * margin;

            compositionDevice.CreateVisual(out IDCompositionVisual shadowVisual);
            Own(shadowVisual);

            compositionDevice.CreateSurface(
                (uint)width,
                (uint)height,
                DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED,
                out IDCompositionSurface shadowSurface);
            Own(shadowSurface);

            compositionDevice.CreateEffectGroup(out IDCompositionEffectGroup shadowEffect);
            Own(shadowEffect);

            // Scale about the card's center, expressed in the shadow visual's own coordinates, so the
            // shadow's distance from the card scales along with it.
            compositionDevice.CreateScaleTransform(out IDCompositionScaleTransform shadowScale);
            Own(shadowScale);
            shadowScale.SetCenterX(margin + layer.WidthPixels / 2f);
            shadowScale.SetCenterY(margin + layer.HeightPixels / 2f - offsetY);
            shadowScale.SetScaleX(1);
            shadowScale.SetScaleY(1);

            shadowVisual.SetEffect(shadowEffect);
            shadowVisual.SetTransform(shadowScale);
            shadowVisual.SetOffsetX(-margin);
            shadowVisual.SetOffsetY(-margin + offsetY);

            layer.Shadow = kind;
            layer.ShadowSurface = shadowSurface;
            layer.ShadowEffect = shadowEffect;
            layer.ShadowScale = shadowScale;
            layer.ShadowWidthPixels = width;
            layer.ShadowHeightPixels = height;

            RenderShadow(layer);
            shadowVisual.SetContent(shadowSurface);

            // The group is what the root orders and offsets. The shadow is added first (below).
            compositionDevice.CreateVisual(out IDCompositionVisual group);
            Own(group);
            group.AddVisual(shadowVisual, true, null);
            group.AddVisual(layer.Visual, true, shadowVisual);
            layer.Outer = group;
        }

        private void RenderShadow(Layer layer)
        {
            switch (layer.Shadow)
            {
                case ShadowKind.Effect:
                    RenderShadowWithEffect(layer);
                    break;

                case ShadowKind.NineSlice:
                    RenderShadowNineSlice(layer);
                    break;
            }
        }

        /// <summary>
        /// Method 1: render the card's silhouette into a bitmap, blur it with the Direct2D Shadow
        /// effect, and draw the effect output into the shadow surface. Cost scales with the shadow
        /// area every time the shadow is re-rendered.
        /// </summary>
        private void RenderShadowWithEffect(Layer layer)
        {
            float scale = (float)Placement.BaseDpi / dpi;
            float cardWidth = layer.WidthPixels * scale;
            float cardHeight = layer.HeightPixels * scale;
            var black = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 1 };

            ID2D1Bitmap1 silhouette = CreateTargetBitmap(layer.ShadowWidthPixels, layer.ShadowHeightPixels);
            ID2D1Effect? effect = null;
            ID2D1Image? output = null;

            try
            {
                DrawIntoBitmap(
                    silhouette,
                    () => FillRoundedRectangle(
                        ShadowMargin,
                        ShadowMargin,
                        ShadowMargin + cardWidth,
                        ShadowMargin + cardHeight,
                        CardCornerRadius,
                        black));

                effect = CreateShadowEffect(silhouette);
                effect.GetOutput(out output);
                ID2D1Image image = output;

                DrawIntoSurface(
                    layer.ShadowSurface!,
                    layer.ShadowWidthPixels,
                    layer.ShadowHeightPixels,
                    null,
                    (_, _) => DrawEffectOutput(image));
            }
            finally
            {
                ReleaseCom(output);
                ReleaseCom(effect);
                ReleaseCom(silhouette);
            }
        }

        /// <summary>
        /// Method 2: blur a small tile once, then stretch its nine regions to the shadow surface size.
        /// The corners are copied 1:1 and the edges and center are stretched, which is correct because
        /// the blur is flat along an edge. Re-rendering at any size is just nine cheap bitmap draws.
        /// </summary>
        private void RenderShadowNineSlice(Layer layer)
        {
            ID2D1Bitmap1 tile = GetShadowTile();
            int border = 2 * Placement.ToPhysical(ShadowMargin, dpi);
            int tileSize = 2 * border + 2;
            int width = layer.ShadowWidthPixels;
            int height = layer.ShadowHeightPixels;

            DrawIntoSurface(
                layer.ShadowSurface!,
                width,
                height,
                null,
                (_, _) => DrawNineSlice(tile, width, height, tileSize, border));
        }

        private void DrawNineSlice(ID2D1Bitmap1 tile, int width, int height, int tileSize, int border)
        {
            float scale = (float)Placement.BaseDpi / dpi;
            int[] destinationX = [0, border, width - border, width];
            int[] destinationY = [0, border, height - border, height];
            int[] source = [0, border, tileSize - border, tileSize];

            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    var destination = new D2D_RECT_F
                    {
                        left = destinationX[column] * scale,
                        top = destinationY[row] * scale,
                        right = destinationX[column + 1] * scale,
                        bottom = destinationY[row + 1] * scale
                    };
                    var sourceRectangle = new D2D_RECT_F
                    {
                        left = source[column] * scale,
                        top = source[row] * scale,
                        right = source[column + 1] * scale,
                        bottom = source[row + 1] * scale
                    };

                    d2dContext.DrawBitmap(
                        tile,
                        &destination,
                        1f,
                        D2D1_BITMAP_INTERPOLATION_MODE.D2D1_BITMAP_INTERPOLATION_MODE_LINEAR,
                        &sourceRectangle);
                }
            }
        }

        /// <summary>
        /// The pre-blurred source for nine-slicing. Its border is two margins wide (the blur reaches a
        /// margin outside the edge and a margin inside it), around a 2-pixel flat center.
        /// </summary>
        private ID2D1Bitmap1 GetShadowTile()
        {
            if (shadowTile is not null)
            {
                return shadowTile;
            }

            float scale = (float)Placement.BaseDpi / dpi;
            int margin = Placement.ToPhysical(ShadowMargin, dpi);
            int tileSize = 4 * margin + 2;
            float marginLogical = margin * scale;
            float cardLogical = (2 * margin + 2) * scale;
            var black = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 1 };

            ID2D1Bitmap1 silhouette = CreateTargetBitmap(tileSize, tileSize);
            ID2D1Bitmap1 tile = CreateTargetBitmap(tileSize, tileSize);
            ID2D1Effect? effect = null;
            ID2D1Image? output = null;

            try
            {
                DrawIntoBitmap(
                    silhouette,
                    () => FillRoundedRectangle(
                        marginLogical,
                        marginLogical,
                        marginLogical + cardLogical,
                        marginLogical + cardLogical,
                        CardCornerRadius,
                        black));

                effect = CreateShadowEffect(silhouette);
                effect.GetOutput(out output);
                ID2D1Image image = output;
                DrawIntoBitmap(tile, () => DrawEffectOutput(image));
            }
            catch
            {
                ReleaseCom(tile);
                throw;
            }
            finally
            {
                ReleaseCom(output);
                ReleaseCom(effect);
                ReleaseCom(silhouette);
            }

            Own(tile);
            shadowTile = tile;
            return tile;
        }

        private ID2D1Effect CreateShadowEffect(ID2D1Bitmap1 silhouette)
        {
            Guid shadowId = PInvoke.CLSID_D2D1Shadow;
            d2dContext.CreateEffect(&shadowId, out ID2D1Effect effect);
            effect.SetInput(0, silhouette, true);

            effect.SetValue(
                (uint)D2D1_SHADOW_PROP.D2D1_SHADOW_PROP_BLUR_STANDARD_DEVIATION,
                D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN,
                BitConverter.GetBytes(ShadowSigma),
                sizeof(float));

            float[] color = [0, 0, 0, ShadowOpacity];
            effect.SetValue(
                (uint)D2D1_SHADOW_PROP.D2D1_SHADOW_PROP_COLOR,
                D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN,
                MemoryMarshal.AsBytes<float>(color).ToArray(),
                4 * sizeof(float));

            return effect;
        }

        private void DrawEffectOutput(ID2D1Image image)
        {
            d2dContext.DrawImage(
                image,
                null,
                null,
                D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR,
                D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER);
        }

        /// <summary>A premultiplied BGRA bitmap Direct2D can render to and draw from, at the window DPI.</summary>
        private ID2D1Bitmap1 CreateTargetBitmap(int widthPixels, int heightPixels)
        {
            var properties = new D2D1_BITMAP_PROPERTIES1
            {
                pixelFormat = new D2D1_PIXEL_FORMAT
                {
                    format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED
                },
                dpiX = dpi,
                dpiY = dpi,
                bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_TARGET
            };

            d2dContext.CreateBitmap(
                new D2D_SIZE_U { width = (uint)widthPixels, height = (uint)heightPixels },
                null,
                0,
                in properties,
                out ID2D1Bitmap1 bitmap);
            return bitmap;
        }

        /// <summary>Renders into an ordinary bitmap, in logical units, clearing it first.</summary>
        private void DrawIntoBitmap(ID2D1Bitmap1 bitmap, Action draw)
        {
            d2dContext.SetTarget(bitmap);
            d2dContext.SetDpi(dpi, dpi);

            var identity = new D2D_MATRIX_3X2_F();
            identity.m11 = 1;
            identity.m22 = 1;

            d2dContext.BeginDraw();

            try
            {
                d2dContext.SetTransform(&identity);

                var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
                d2dContext.Clear(&transparent);

                draw();

                d2dContext.EndDraw(null, null).ThrowOnFailure();
            }
            finally
            {
                d2dContext.SetTarget(null);
            }
        }

        private static void ReleaseCom(object? comObject)
        {
            if (comObject is not null)
            {
                Marshal.FinalReleaseComObject(comObject);
            }
        }

        /// <summary>
        /// Re-renders both shadows repeatedly and prints the CPU time per call. This is the time to
        /// record and submit the Direct2D work, not GPU time, so treat it as a rough comparison of
        /// how much work each method does.
        /// </summary>
        private void TimeShadows()
        {
            const int repeats = 30;

            // Warm up, so one-time setup (the nine-slice tile) is not counted.
            RenderShadow(overlay1);
            RenderShadow(overlay2);

            var stopwatch = Stopwatch.StartNew();

            for (int i = 0; i < repeats; i++)
            {
                RenderShadow(overlay1);
            }

            double effectMilliseconds = stopwatch.Elapsed.TotalMilliseconds / repeats;
            stopwatch.Restart();

            for (int i = 0; i < repeats; i++)
            {
                RenderShadow(overlay2);
            }

            double nineSliceMilliseconds = stopwatch.Elapsed.TotalMilliseconds / repeats;

            Console.WriteLine(
                $"Shadow re-render, CPU time per call (not GPU time): Shadow effect {effectMilliseconds:F2} ms, nine-slice {nineSliceMilliseconds:F2} ms.");
        }

        /// <summary>The blue pill's bounds plus a margin, in physical pixels of the base surface.</summary>
        private RECT DirtyRectForPill()
        {
            float scale = (float)Placement.BaseDpi / dpi;
            PillBounds pill = GetBluePillBounds(basePanel.WidthPixels * scale, basePanel.HeightPixels * scale);

            return new RECT
            {
                left = Math.Max(0, Placement.ToPhysical(pill.Left - DirtyMargin, dpi)),
                top = Math.Max(0, Placement.ToPhysical(pill.Top - DirtyMargin, dpi)),
                right = Math.Min(basePanel.WidthPixels, Placement.ToPhysical(pill.Right + DirtyMargin, dpi)),
                bottom = Math.Min(basePanel.HeightPixels, Placement.ToPhysical(pill.Bottom + DirtyMargin, dpi))
            };
        }

        private readonly record struct PillBounds(float Left, float Top, float Right, float Bottom);

        private static PillBounds GetBluePillBounds(float width, float height)
        {
            // Bottom-left of the panel, clear of the overlay cards' starting positions.
            float left = ShapeInset + 24;
            float bottom = height - ShapeInset - 24;
            return new PillBounds(left, bottom - 32, left + 160, bottom);
        }

        private static PillBounds GetOrangePillBounds(float width, float height)
        {
            PillBounds blue = GetBluePillBounds(width, height);
            return new PillBounds(blue.Right + 16, blue.Top, blue.Right + 16 + 72, blue.Bottom);
        }

        /// <summary>Replays the base panel's content. Used for both full and partial updates.</summary>
        private void DrawBasePanel(float width, float height)
        {
            FillRoundedRectangle(
                ShapeInset,
                ShapeInset,
                width - ShapeInset,
                height - ShapeInset,
                CornerRadius,
                PanelTints[tintIndex]);

            PillBounds blue = GetBluePillBounds(width, height);
            FillRoundedRectangle(
                blue.Left,
                blue.Top,
                blue.Right,
                blue.Bottom,
                16,
                pillHighlighted
                    ? new D2D1_COLOR_F { r = 0.62f, g = 0.82f, b = 1.00f, a = 1.00f }
                    : new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 1.00f });

            if (pillHighlighted)
            {
                FillRoundedRectangle(
                    blue.Left + 12,
                    blue.Top + 10,
                    blue.Left + 12 + 56,
                    blue.Top + 22,
                    6,
                    new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.95f });
            }

            PillBounds orange = GetOrangePillBounds(width, height);
            FillRoundedRectangle(
                orange.Left,
                orange.Top,
                orange.Right,
                orange.Bottom,
                16,
                new D2D1_COLOR_F { r = 1.00f, g = 0.55f, b = 0.30f, a = 1.00f });
        }

        private void DrawCard(float width, float height, float cornerRadius, D2D1_COLOR_F color)
        {
            FillRoundedRectangle(0, 0, width, height, cornerRadius, color);
            FillRoundedRectangle(16, 16, 96, 40, 12, new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.9f });
        }

        private void FillRoundedRectangle(
            float left,
            float top,
            float right,
            float bottom,
            float radius,
            D2D1_COLOR_F color)
        {
            d2dContext.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);

            try
            {
                var roundedRectangle = new D2D1_ROUNDED_RECT
                {
                    rect = new D2D_RECT_F { left = left, top = top, right = right, bottom = bottom },
                    radiusX = radius,
                    radiusY = radius
                };

                d2dContext.FillRoundedRectangle(&roundedRectangle, brush);
            }
            finally
            {
                Marshal.FinalReleaseComObject(brush);
            }
        }
    }
}
