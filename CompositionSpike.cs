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
/// Stage 3 spike (slice 3a): a transparent window presented through DirectComposition,
/// with one visual whose composition surface is drawn by Direct2D.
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

    // Retained native callback: keep the delegate rooted.
    private static readonly WNDPROC WindowProcedure = WndProc;

    // A failure in the window procedure is captured here and rethrown after the loop,
    // because managed exceptions must not escape a native callback.
    private static Exception? callbackFailure;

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

                case PInvoke.WM_KEYDOWN when (VIRTUAL_KEY)wParam.Value == VIRTUAL_KEY.VK_ESCAPE:
                    PInvoke.DestroyWindow(window);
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

                DrawSurface(surface, widthPixels, heightPixels);

                visual.SetContent(surface);
                target.SetRoot(visual);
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

        private void DrawSurface(IDCompositionSurface surface, int widthPixels, int heightPixels)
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

                float width = widthPixels * scale;
                float height = heightPixels * scale;

                // Translucent panel so the desktop is visible through it.
                FillRoundedRectangle(
                    ShapeInset,
                    ShapeInset,
                    width - ShapeInset,
                    height - ShapeInset,
                    CornerRadius,
                    new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.88f });

                // Two small opaque pills to show anti-aliased edges at a different scale.
                FillRoundedRectangle(
                    ShapeInset + 24,
                    ShapeInset + 24,
                    ShapeInset + 24 + 160,
                    ShapeInset + 24 + 32,
                    16,
                    new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 1.00f });

                FillRoundedRectangle(
                    ShapeInset + 24 + 176,
                    ShapeInset + 24,
                    ShapeInset + 24 + 176 + 72,
                    ShapeInset + 24 + 32,
                    16,
                    new D2D1_COLOR_F { r = 1.00f, g = 0.55f, b = 0.30f, a = 1.00f });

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
