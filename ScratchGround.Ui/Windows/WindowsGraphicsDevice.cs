using System.Runtime.InteropServices;
using System.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Direct3D;
using Windows.Win32.Graphics.Direct3D11;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.Graphics.Dxgi;
using Windows.Win32.Graphics.Dxgi.Common;

namespace ScratchGround;

internal sealed unsafe class WindowsGraphicsDevice : IDisposable
{
    private readonly WindowsComOwner owner = new();

    public WindowsGraphicsDevice()
    {
        try
        {
            PInvoke.D3D11CreateDevice(
                null,
                D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                default,
                D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                default,
                PInvoke.D3D11_SDK_VERSION,
                out ID3D11Device d3dDevice,
                out ID3D11DeviceContext d3dContext).ThrowOnFailure();
            owner.Add(d3dDevice);
            owner.Add(d3dContext);

            IDXGIDevice dxgiDevice = owner.Add((IDXGIDevice)d3dDevice);
            PInvoke.D2D1CreateDevice(dxgiDevice, default(D2D1_CREATION_PROPERTIES?), out ID2D1Device d2dDevice)
                .ThrowOnFailure();
            owner.Add(d2dDevice);
            d2dDevice.CreateDeviceContext(
                D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE,
                out ID2D1DeviceContext context);
            Context = owner.Add(context);

            Guid compositionId = typeof(IDCompositionDevice).GUID;
            PInvoke.DCompositionCreateDevice2(dxgiDevice, &compositionId, out object compositionObject)
                .ThrowOnFailure();
            Composition = owner.Add((IDCompositionDevice)compositionObject);
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }

    public ID2D1DeviceContext Context { get; }
    public IDCompositionDevice Composition { get; }

    public IDCompositionSurface CreateSurface(int width, int height)
    {
        Composition.CreateSurface(
            (uint)width,
            (uint)height,
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED,
            out IDCompositionSurface surface);
        return surface;
    }

    public void DrawIntoSurface(
        IDCompositionSurface surface, int width, int height, uint dpi, Action<ID2D1DeviceContext> draw)
    {
        Guid surfaceId = typeof(IDXGISurface).GUID;
        Point offset;
        surface.BeginDraw(null, &surfaceId, out object updateObject, &offset);
        IDXGISurface? dxgiSurface = null;
        ID2D1Bitmap1? target = null;
        bool drawing = false;

        try
        {
            dxgiSurface = (IDXGISurface)updateObject;
            var properties = new D2D1_BITMAP_PROPERTIES1_unmanaged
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

            Context.CreateBitmapFromDxgiSurface(dxgiSurface, &properties, out target);
            Context.SetTarget(target);
            Context.SetDpi(dpi, dpi);
            float scale = 96f / dpi;
            var transform = new D2D_MATRIX_3X2_F { m11 = 1, m22 = 1, dx = offset.X * scale, dy = offset.Y * scale };
            Context.BeginDraw();
            drawing = true;
            Context.SetTransform(&transform);
            var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
            Context.Clear(&transparent);
            draw(Context);
        }
        finally
        {
            try
            {
                if (drawing)
                {
                    drawing = false;
                    Context.EndDraw(null, null).ThrowOnFailure();
                }
            }
            finally
            {
                try
                {
                    Context.SetTarget(null);
                }
                finally
                {
                    try
                    {
                        ReleaseCom(target);
                    }
                    finally
                    {
                        try
                        {
                            ReleaseCom(dxgiSurface);
                            if (dxgiSurface is null && updateObject is not null)
                            {
                                ReleaseCom(updateObject);
                            }
                        }
                        finally
                        {
                            surface.EndDraw();
                        }
                    }
                }
            }
        }
    }

    public void FillRoundedRectangle(ID2D1DeviceContext context, DrawRect bounds, float radius, D2D1_COLOR_F color)
    {
        context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);
        try
        {
            var rounded = new D2D1_ROUNDED_RECT
            {
                rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
                radiusX = radius,
                radiusY = radius
            };
            context.FillRoundedRectangle(&rounded, brush);
        }
        finally
        {
            ReleaseCom(brush);
        }
    }

    public void DrawLine(
        ID2D1DeviceContext context, float startX, float startY, float endX, float endY, float width, D2D1_COLOR_F color)
    {
        if (!float.IsFinite(startX) || !float.IsFinite(startY) ||
            !float.IsFinite(endX) || !float.IsFinite(endY))
        {
            throw new ArgumentOutOfRangeException(nameof(startX), "Line endpoints must be finite.");
        }

        if (!float.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Line width must be finite and positive.");
        }

        context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);
        try
        {
            var start = new D2D_POINT_2F { x = startX, y = startY };
            var end = new D2D_POINT_2F { x = endX, y = endY };
            context.DrawLine(start, end, brush, width, null);
        }
        finally
        {
            ReleaseCom(brush);
        }
    }

    public void FillRoundedBorder(ID2D1DeviceContext context, InsideBorderGeometry geometry, D2D1_COLOR_F color)
    {
        ID2D1Factory? factory = null;
        ID2D1RoundedRectangleGeometry? outer = null;
        ID2D1RoundedRectangleGeometry? inner = null;
        ID2D1GeometryGroup? ring = null;
        ID2D1SolidColorBrush? brush = null;
        try
        {
            context.GetFactory(out factory);
            D2D1_ROUNDED_RECT outerBounds = Rounded(geometry.OuterBounds, geometry.OuterRadius);
            factory.CreateRoundedRectangleGeometry(&outerBounds, out outer);
            context.CreateSolidColorBrush(&color, null, out brush);

            if (geometry.InnerBounds is { } innerBounds)
            {
                D2D1_ROUNDED_RECT innerRectangle = Rounded(innerBounds, geometry.InnerRadius);
                factory.CreateRoundedRectangleGeometry(&innerRectangle, out inner);
                factory.CreateGeometryGroup(D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE, [outer, inner], 2, out ring);
                context.FillGeometry(ring, brush, null);
            }
            else
            {
                context.FillGeometry(outer, brush, null);
            }
        }
        finally
        {
            ReleaseCom(brush);
            ReleaseCom(ring);
            ReleaseCom(inner);
            ReleaseCom(outer);
            if (factory is not null)
            {
                Marshal.ReleaseComObject(factory);
            }
        }
    }

    public void Dispose() => owner.Dispose();

    private static D2D1_ROUNDED_RECT Rounded(DrawRect bounds, float radius) => new()
    {
        rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
        radiusX = radius,
        radiusY = radius
    };

    private static void ReleaseCom(object? value)
    {
        if (value is not null)
        {
            Marshal.FinalReleaseComObject(value);
        }
    }
}

internal readonly record struct InsideBorderGeometry(
    DrawRect OuterBounds, float OuterRadius, DrawRect? InnerBounds, float InnerRadius)
{
    public static InsideBorderGeometry? Create(DrawRect bounds, float radius, float width)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Bounds and their edges must be finite.");
        }

        if (!float.IsFinite(radius) || radius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "Radius must be finite and nonnegative.");
        }

        if (!float.IsFinite(width) || width < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Width must be finite and nonnegative.");
        }

        if (width == 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return null;
        }

        float halfSize = MathF.Min(bounds.Width, bounds.Height) / 2;
        float outerRadius = MathF.Min(radius, halfSize);
        if (width >= halfSize)
        {
            return new InsideBorderGeometry(bounds, outerRadius, null, 0);
        }

        DrawRect inner = new(bounds.X + width, bounds.Y + width,
            bounds.Width - 2 * width, bounds.Height - 2 * width);
        float innerRadius = MathF.Min(MathF.Max(outerRadius - width, 0), MathF.Min(inner.Width, inner.Height) / 2);
        return new InsideBorderGeometry(bounds, outerRadius, inner, innerRadius);
    }
}