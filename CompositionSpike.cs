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
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// Stage 3 spike: a transparent window presented through DirectComposition, with several
/// visuals whose composition surfaces are drawn by Direct2D.
/// Slice 3a: one visual. Slice 3b: a base and two overlays with their own offset, opacity
/// and z-order. Throwaway exploration code, started with <c>dotnet run -- composition</c>.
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

            using var scene = new Scene(window, placement.Width, placement.Height, monitor.Dpi);
            currentScene = scene;

            Console.WriteLine("Composition spike keys:");
            Console.WriteLine("  1 / 2      toggle opacity of overlay 1 / overlay 2");
            Console.WriteLine("  Z          swap the z-order of the two overlays");
            Console.WriteLine("  Arrow keys move overlay 2");
            Console.WriteLine("  Escape     close");

            PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_SHOW);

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

            currentScene = null;

            if (callbackFailure is not null)
            {
                ExceptionDispatchInfo.Capture(callbackFailure).Throw();
            }

            return unchecked((int)message.wParam.Value);
        }
    }

    private static LRESULT WndProc(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            switch (message)
            {
                case PInvoke.WM_NCHITTEST:
                    // Temporary: the whole window drags. Hit-testing transparent margins is slice 3g.
                    return new LRESULT((nint)PInvoke.HTCAPTION);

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
    /// only changes visual properties, so the surface is not redrawn.
    /// </summary>
    private sealed class Layer(IDCompositionVisual visual, IDCompositionEffectGroup effect)
    {
        private int offsetX;
        private int offsetY;

        public IDCompositionVisual Visual { get; } = visual;

        public float Opacity { get; private set; } = 1;

        /// <summary>Sets the offset from the parent visual, in physical pixels.</summary>
        public void SetOffset(int x, int y)
        {
            offsetX = x;
            offsetY = y;
            Visual.SetOffsetX(x);
            Visual.SetOffsetY(y);
        }

        public void MoveBy(int dx, int dy)
        {
            SetOffset(offsetX + dx, offsetY + dy);
        }

        public void SetOpacity(float opacity)
        {
            Opacity = opacity;
            effect.SetOpacity(opacity);
        }
    }

    /// <summary>
    /// Owns the graphics device chain and the visual tree for the spike window.
    /// Everything runs on the UI thread that created it.
    /// </summary>
    private sealed class Scene : IDisposable
    {
        // Released in reverse order of creation.
        private readonly List<object> owned = [];

        private readonly ID2D1DeviceContext d2dContext;
        private readonly IDCompositionDevice compositionDevice;
        private readonly uint dpi;

        private readonly IDCompositionVisual root;
        private readonly Layer overlay1;
        private readonly Layer overlay2;

        // Overlay 2 starts above overlay 1.
        private bool overlay2IsAbove = true;

        public Scene(HWND window, int widthPixels, int heightPixels, uint dpi)
        {
            this.dpi = dpi;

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
                Layer basePanel = CreateLayer(
                    widthPixels * 96.0 / dpi,
                    heightPixels * 96.0 / dpi,
                    0,
                    0,
                    (width, height) => FillRoundedRectangle(
                        ShapeInset,
                        ShapeInset,
                        width - ShapeInset,
                        height - ShapeInset,
                        CornerRadius,
                        new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.88f }));

                // Two overlapping cards, so the z-order is visible.
                overlay1 = CreateLayer(
                    260,
                    150,
                    80,
                    80,
                    (width, height) =>
                    {
                        FillRoundedRectangle(
                            0,
                            0,
                            width,
                            height,
                            14,
                            new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 0.92f });
                        FillRoundedRectangle(
                            16,
                            16,
                            96,
                            40,
                            12,
                            new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.9f });
                    });

                overlay2 = CreateLayer(
                    260,
                    150,
                    220,
                    150,
                    (width, height) =>
                    {
                        FillRoundedRectangle(
                            0,
                            0,
                            width,
                            height,
                            14,
                            new D2D1_COLOR_F { r = 1.00f, g = 0.55f, b = 0.30f, a = 0.92f });
                        FillRoundedRectangle(
                            16,
                            16,
                            96,
                            40,
                            12,
                            new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.9f });
                    });

                // Sibling order is explicit: each visual is inserted above the previous one.
                // With no reference visual, insertAbove: true means topmost.
                root.AddVisual(basePanel.Visual, true, null);
                root.AddVisual(overlay1.Visual, true, basePanel.Visual);
                root.AddVisual(overlay2.Visual, true, overlay1.Visual);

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
            for (int i = owned.Count - 1; i >= 0; i--)
            {
                Marshal.FinalReleaseComObject(owned[i]);
            }

            owned.Clear();
        }

        /// <summary>Changes visual properties only; no surface is redrawn.</summary>
        public void HandleKey(VIRTUAL_KEY key)
        {
            int nudge = Placement.ToPhysical(NudgeStep, dpi);

            switch (key)
            {
                case VIRTUAL_KEY.VK_1:
                    overlay1.SetOpacity(overlay1.Opacity < 1 ? 1 : 0.4f);
                    break;

                case VIRTUAL_KEY.VK_2:
                    overlay2.SetOpacity(overlay2.Opacity < 1 ? 1 : 0.4f);
                    break;

                case VIRTUAL_KEY.VK_Z:
                    // Remove and re-insert overlay 2 on the other side of overlay 1.
                    root.RemoveVisual(overlay2.Visual);
                    root.AddVisual(overlay2.Visual, !overlay2IsAbove, overlay1.Visual);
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

                default:
                    return;
            }

            // Visual property changes take effect when the batch is committed.
            compositionDevice.Commit();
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
            Action<float, float> draw)
        {
            int widthPixels = Placement.ToPhysical(logicalWidth, dpi);
            int heightPixels = Placement.ToPhysical(logicalHeight, dpi);

            compositionDevice.CreateVisual(out IDCompositionVisual visual);
            Own(visual);

            // The surface is in physical pixels; Direct2D scales logical drawing to it using the DPI.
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

            DrawSurface(surface, widthPixels, heightPixels, draw);

            visual.SetContent(surface);
            visual.SetEffect(effect);

            var layer = new Layer(visual, effect);
            layer.SetOffset(
                Placement.ToPhysical(logicalX, dpi),
                Placement.ToPhysical(logicalY, dpi));
            return layer;
        }

        private void DrawSurface(
            IDCompositionSurface surface,
            int widthPixels,
            int heightPixels,
            Action<float, float> draw)
        {
            Guid surfaceId = typeof(IDXGISurface).GUID;
            Point offset;

            // The update object is the part of the (possibly shared) texture to draw into.
            surface.BeginDraw(null, &surfaceId, out object updateObject, &offset);

            var dxgiSurface = (IDXGISurface)updateObject;
            ID2D1Bitmap1? target = null;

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

                // Drawing is in logical (device-independent) units; the bitmap DPI maps them to pixels.
                float scale = (float)Placement.BaseDpi / dpi;

                // Translate by the offset BeginDraw reports, converted from pixels to logical units.
                var transform = new D2D_MATRIX_3X2_F();
                transform.m11 = 1;
                transform.m22 = 1;
                transform.dx = offset.X * scale;
                transform.dy = offset.Y * scale;

                d2dContext.BeginDraw();
                d2dContext.SetTransform(&transform);

                var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
                d2dContext.Clear(&transparent);

                draw(widthPixels * scale, heightPixels * scale);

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
