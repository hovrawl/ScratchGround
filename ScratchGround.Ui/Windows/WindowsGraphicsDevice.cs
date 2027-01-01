using System.Drawing;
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
using Windows.Win32.System.Com;

namespace ScratchGround;

internal unsafe delegate void WindowsDeviceContextDraw<in TState>(TState state, ID2D1DeviceContext* context);

internal sealed unsafe class WindowsGraphicsDevice : IDisposable
{
    internal const int D2dRecreateTargetHResult = unchecked((int)0x8899000C);
    internal const int DxgiDeviceRemovedHResult = unchecked((int)0x887A0005);
    internal const int DxgiDeviceResetHResult = unchecked((int)0x887A0007);
    private const int MaxCachedPathGeometries = 512;
    private const int MaxCachedSolidBrushes = 128;

    private readonly WindowsComOwner owner = new();
    private readonly WindowsTextLayoutCache<PathGeometryKey, nint> pathGeometries =
        new(MaxCachedPathGeometries, WindowsComOwner.Release);
    private readonly Dictionary<(nint Context, DrawColor Color), nint> cachedSolidBrushes = [];

    /// <summary>Creates the device.</summary>
    /// <param name="software">Whether to draw on the processor (WARP) rather than the graphics card, so tests draw the same
    /// on every machine.</param>
    public WindowsGraphicsDevice(bool software = false)
    {
        try
        {
            ID3D11Device* d3dDevice = null;
            ID3D11DeviceContext* d3dContext = null;
            PInvoke.D3D11CreateDevice(
                null,
                software ? D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_WARP : D3D_DRIVER_TYPE.D3D_DRIVER_TYPE_HARDWARE,
                default,
                D3D11_CREATE_DEVICE_FLAG.D3D11_CREATE_DEVICE_BGRA_SUPPORT,
                null,
                0,
                PInvoke.D3D11_SDK_VERSION,
                &d3dDevice,
                null,
                &d3dContext).ThrowOnFailure();
            owner.Add(d3dDevice);
            owner.Add(d3dContext);

            Guid d3dDevice1Id = ID3D11Device1.IID_Guid;
            ID3D11Device1* d3dDevice1 = null;
            if (d3dDevice->QueryInterface(&d3dDevice1Id, (void**)&d3dDevice1).Succeeded && d3dDevice1 is not null)
            {
                D3dDevice1 = owner.Add(d3dDevice1);
            }

            Guid dxgiDeviceId = IDXGIDevice.IID_Guid;
            IDXGIDevice* dxgiDevice = null;
            d3dDevice->QueryInterface(&dxgiDeviceId, (void**)&dxgiDevice).ThrowOnFailure();
            owner.Add(dxgiDevice);

            ID2D1Device* d2dDevice = null;
            PInvoke.D2D1CreateDevice(dxgiDevice, null, &d2dDevice).ThrowOnFailure();
            owner.Add(d2dDevice);

            ID2D1DeviceContext* context = null;
            d2dDevice->CreateDeviceContext(
                D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE,
                &context);
            Context = owner.Add(context);

            ID2D1Factory* factory = null;
            Context->GetFactory(&factory);
            Factory = owner.Add(factory);

            D2D1_COLOR_F defaultColor = default;
            ID2D1SolidColorBrush* solidBrush = null;
            Context->CreateSolidColorBrush(&defaultColor, null, &solidBrush);
            SolidBrush = owner.Add(solidBrush);

            Guid compositionId = IDCompositionDevice.IID_Guid;
            void* compositionPointer = null;
            PInvoke.DCompositionCreateDevice2((IUnknown*)dxgiDevice, &compositionId, &compositionPointer)
                .ThrowOnFailure();
            Composition = owner.Add((IDCompositionDevice*)compositionPointer);
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }

    public ID3D11Device1* D3dDevice1 { get; }
    public ID2D1DeviceContext* Context { get; }
    public ID2D1Factory* Factory { get; }
    public ID2D1SolidColorBrush* SolidBrush { get; }
    public IDCompositionDevice* Composition { get; }

    internal static bool IsDeviceLost(int hresult) =>
        hresult is D2dRecreateTargetHResult or DxgiDeviceRemovedHResult or DxgiDeviceResetHResult;

    public ID2D1SolidColorBrush* GetSolidBrush(D2D1_COLOR_F color)
    {
        SolidBrush->SetColor(&color);
        return SolidBrush;
    }

    public ID2D1SolidColorBrush* GetCachedSolidBrush(ID2D1DeviceContext* context, DrawColor color)
    {
        var key = ((nint)context, color);
        if (cachedSolidBrushes.TryGetValue(key, out nint existing))
        {
            return (ID2D1SolidColorBrush*)existing;
        }

        if (cachedSolidBrushes.Count >= MaxCachedSolidBrushes)
        {
            ReleaseCachedSolidBrushes();
        }

        var native = new D2D1_COLOR_F { r = color.R, g = color.G, b = color.B, a = color.A };
        ID2D1SolidColorBrush* brush = null;
        context->CreateSolidColorBrush(&native, null, &brush);
        cachedSolidBrushes[key] = (nint)brush;
        return brush;
    }

    private void ReleaseCachedSolidBrushes()
    {
        foreach (nint brush in cachedSolidBrushes.Values)
        {
            WindowsComOwner.Release(brush);
        }

        cachedSolidBrushes.Clear();
    }

    public bool TryCreateBitmapFromSharedHandle(
        ID2D1DeviceContext* context,
        nint sharedHandle,
        SharedTextureFormat format,
        out ID2D1Bitmap1* bitmap,
        out int textureWidth,
        out int textureHeight,
        out int hresult)
    {
        bitmap = null;
        textureWidth = 0;
        textureHeight = 0;
        hresult = 0;

        if (D3dDevice1 is null || sharedHandle == 0)
        {
            hresult = unchecked((int)0x80004001); // E_NOTIMPL
            return false;
        }

        ID3D11Texture2D* texture = null;
        IDXGISurface* dxgiSurface = null;
        try
        {
            Guid textureId = ID3D11Texture2D.IID_Guid;
            void* texturePointer = null;
            D3dDevice1->OpenSharedResource1(new HANDLE(sharedHandle), &textureId, &texturePointer);
            texture = (ID3D11Texture2D*)texturePointer;
            if (texture is null)
            {
                hresult = unchecked((int)0x80004005); // E_FAIL
                return false;
            }

            D3D11_TEXTURE2D_DESC desc;
            texture->GetDesc(&desc);
            textureWidth = (int)desc.Width;
            textureHeight = (int)desc.Height;

            Guid dxgiSurfaceId = IDXGISurface.IID_Guid;
            texture->QueryInterface(&dxgiSurfaceId, (void**)&dxgiSurface).ThrowOnFailure();
            if (dxgiSurface is null)
            {
                hresult = unchecked((int)0x80004002); // E_NOINTERFACE
                return false;
            }

            var properties = new D2D1_BITMAP_PROPERTIES1
            {
                pixelFormat = new D2D1_PIXEL_FORMAT
                {
                    format = format == SharedTextureFormat.R8G8B8A8Premultiplied
                        ? DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM
                        : DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                    alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED
                },
                dpiX = 96,
                dpiY = 96,
                bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_NONE
            };

            ID2D1Bitmap1* created = null;
            context->CreateBitmapFromDxgiSurface(dxgiSurface, &properties, &created);
            bitmap = created;
            return bitmap is not null;
        }
        catch (COMException exception)
        {
            hresult = exception.HResult;
            return false;
        }
        finally
        {
            WindowsComOwner.Release(dxgiSurface);
            WindowsComOwner.Release(texture);
        }
    }

    internal bool TryValidateSharedTextureHandle(
        nint sharedHandle,
        SharedTextureFormat format,
        out int textureWidth,
        out int textureHeight,
        out int hresult)
    {
        if (!TryCreateBitmapFromSharedHandle(
                Context,
                sharedHandle,
                format,
                out ID2D1Bitmap1* bitmap,
                out textureWidth,
                out textureHeight,
                out hresult))
        {
            return false;
        }

        WindowsComOwner.Release(bitmap);
        return true;
    }

    public IDCompositionSurface* CreateSurface(int width, int height)
    {
        IDCompositionSurface* surface = null;
        Composition->CreateSurface(
            (uint)width,
            (uint)height,
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED,
            &surface);
        return surface;
    }

    public bool DrawIntoSurface<TState>(
        IDCompositionSurface* surface, int width, int height, uint dpi, RECT? updateRect,
        TState state, WindowsDeviceContextDraw<TState> draw, int contentOffsetPixels = 0)
    {
        Guid surfaceId = IDXGISurface.IID_Guid;
        Point offset;
        void* updatePointer = null;
        try
        {
            if (updateRect is { } rect)
            {
                surface->BeginDraw(&rect, &surfaceId, &updatePointer, &offset);
            }
            else
            {
                surface->BeginDraw(null, &surfaceId, &updatePointer, &offset);
            }
        }
        catch (COMException exception) when (IsDeviceLost(exception.HResult))
        {
            return false;
        }

        IDXGISurface* dxgiSurface = (IDXGISurface*)updatePointer;
        ID2D1Bitmap1* target = null;
        bool drawing = false;
        bool pushedDirtyClip = false;
        bool deviceLost = false;

        try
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
                    | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW
            };

            Context->CreateBitmapFromDxgiSurface(dxgiSurface, &properties, &target);
            Context->SetTarget((ID2D1Image*)target);
            Context->SetDpi(dpi, dpi);
            float scale = 96f / dpi;
            float offsetX = (updateRect is { } partialRect ? offset.X - partialRect.left : offset.X) + contentOffsetPixels;
            float offsetY = (updateRect is { } partialRectY ? offset.Y - partialRectY.top : offset.Y) + contentOffsetPixels;
            var transform = new D2D_MATRIX_3X2_F { m11 = 1, m22 = 1, dx = offsetX * scale, dy = offsetY * scale };
            Context->BeginDraw();
            drawing = true;
            Context->SetTransform(&transform);
            if (updateRect is { } dirty)
            {
                var clipRect = new D2D_RECT_F
                {
                    left = (dirty.left - contentOffsetPixels) * scale,
                    top = (dirty.top - contentOffsetPixels) * scale,
                    right = (dirty.right - contentOffsetPixels) * scale,
                    bottom = (dirty.bottom - contentOffsetPixels) * scale
                };
                Context->PushAxisAlignedClip(&clipRect, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
                pushedDirtyClip = true;
            }

            var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
            Context->Clear(&transparent);
            draw(state, Context);
        }
        catch (COMException exception) when (IsDeviceLost(exception.HResult))
        {
            deviceLost = true;
        }
        finally
        {
            try
            {
                if (pushedDirtyClip)
                {
                    pushedDirtyClip = false;
                    Context->PopAxisAlignedClip();
                }

                if (drawing)
                {
                    drawing = false;
                    HRESULT endResult = Context->EndDraw(null, null);
                    if (IsDeviceLost(endResult.Value))
                    {
                        deviceLost = true;
                    }
                    else if (!deviceLost)
                    {
                        endResult.ThrowOnFailure();
                    }
                }
            }
            finally
            {
                try
                {
                    Context->SetTarget(null);
                }
                finally
                {
                    try
                    {
                        WindowsComOwner.Release(target);
                    }
                    finally
                    {
                        try
                        {
                            WindowsComOwner.Release(dxgiSurface);
                        }
                        finally
                        {
                            try
                            {
                                surface->EndDraw();
                            }
                            catch (COMException exception) when (IsDeviceLost(exception.HResult))
                            {
                                deviceLost = true;
                            }
                        }
                    }
                }
            }
        }

        return !deviceLost;
    }

    /// <summary>Draws into a picture instead of a window's surface, and reads it back.</summary>
    /// <returns>Rows of RGBA bytes, not premultiplied.</returns>
    internal byte[] DrawPicture<TState>(int width, int height, uint dpi, TState state, WindowsDeviceContextDraw<TState> draw)
    {
        ID2D1Bitmap1* target = null;
        ID2D1Bitmap1* readable = null;
        try
        {
            var size = new D2D_SIZE_U { width = (uint)width, height = (uint)height };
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
            Context->CreateBitmap(size, null, 0, &properties, &target);
            Context->SetTarget((ID2D1Image*)target);
            try
            {
                Context->SetDpi(dpi, dpi);
                var identity = new D2D_MATRIX_3X2_F { m11 = 1, m22 = 1 };
                var transparent = new D2D1_COLOR_F();
                Context->BeginDraw();
                try
                {
                    Context->SetTransform(&identity);
                    Context->Clear(&transparent);
                    draw(state, Context);
                }
                finally
                {
                    HRESULT endResult = Context->EndDraw(null, null);
                    endResult.ThrowOnFailure();
                }
            }
            finally
            {
                Context->SetTarget(null);
            }

            properties.bitmapOptions = D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CPU_READ
                                       | D2D1_BITMAP_OPTIONS.D2D1_BITMAP_OPTIONS_CANNOT_DRAW;
            Context->CreateBitmap(size, null, 0, &properties, &readable);
            readable->CopyFromBitmap(null, (ID2D1Bitmap*)target, null);
            D2D1_MAPPED_RECT mapped = default;
            readable->Map(D2D1_MAP_OPTIONS.D2D1_MAP_OPTIONS_READ, &mapped);
            byte[] rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                byte* row = mapped.bits + (nint)y * (nint)mapped.pitch;
                for (int x = 0; x < width; x++)
                {
                    int to = (y * width + x) * 4;
                    int alpha = row[x * 4 + 3];
                    rgba[to] = Straight(row[x * 4 + 2], alpha);
                    rgba[to + 1] = Straight(row[x * 4 + 1], alpha);
                    rgba[to + 2] = Straight(row[x * 4], alpha);
                    rgba[to + 3] = (byte)alpha;
                }
            }

            readable->Unmap();
            return rgba;
        }
        finally
        {
            WindowsComOwner.Release(readable);
            WindowsComOwner.Release(target);
        }

        static byte Straight(int value, int alpha) => alpha == 0 ? (byte)0 : (byte)Math.Min(255, (value * 255 + alpha / 2) / alpha);
    }

    public void FillRoundedRectangle(ID2D1DeviceContext* context, DrawRect bounds, float radius, D2D1_COLOR_F color)
    {
        ID2D1SolidColorBrush* brush = GetSolidBrush(color);
        var rounded = new D2D1_ROUNDED_RECT
        {
            rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
            radiusX = radius,
            radiusY = radius
        };
        context->FillRoundedRectangle(&rounded, (ID2D1Brush*)brush);
    }

    public void FillGradientRoundedRect(ID2D1DeviceContext* context, DrawRect bounds, CornerRadii corners, DrawBrush brush)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        ID2D1Brush* nativeBrush = CreateBrush(context, bounds, brush, out bool ownsBrush);
        ID2D1Geometry* geometry = null;
        try
        {
            if (corners.IsUniform)
            {
                var rounded = new D2D1_ROUNDED_RECT
                {
                    rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
                    radiusX = corners.TopLeft,
                    radiusY = corners.TopLeft
                };
                context->FillRoundedRectangle(&rounded, nativeBrush);
            }
            else
            {
                geometry = CreateRoundedRectGeometry(bounds, corners);
                context->FillGeometry(geometry, nativeBrush, null);
            }
        }
        finally
        {
            WindowsComOwner.Release(geometry);
            if (ownsBrush)
            {
                WindowsComOwner.Release(nativeBrush);
            }
        }
    }

    public void FillGradientBorder(ID2D1DeviceContext* context, DrawRect bounds, CornerRadii corners, float width, DrawBrush brush)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0 || width <= 0)
        {
            return;
        }

        float maxWidth = MathF.Min(bounds.Width, bounds.Height) * 0.5f;
        if (width >= maxWidth)
        {
            FillGradientRoundedRect(context, bounds, corners, brush);
            return;
        }

        ID2D1Brush* nativeBrush = CreateBrush(context, bounds, brush, out bool ownsBrush);
        ID2D1Geometry* outer = null;
        ID2D1Geometry* inner = null;
        ID2D1GeometryGroup* ring = null;
        try
        {
            outer = CreateRoundedRectGeometry(bounds, corners);
            var innerRect = new DrawRect(bounds.X + width, bounds.Y + width, bounds.Width - width * 2, bounds.Height - width * 2);
            var innerCorners = new CornerRadii(
                MathF.Max(0, corners.TopLeft - width),
                MathF.Max(0, corners.TopRight - width),
                MathF.Max(0, corners.BottomRight - width),
                MathF.Max(0, corners.BottomLeft - width));
            inner = CreateRoundedRectGeometry(innerRect, innerCorners);
            ID2D1Geometry** parts = stackalloc ID2D1Geometry*[2];
            parts[0] = outer;
            parts[1] = inner;
            Factory->CreateGeometryGroup(D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE, parts, 2, &ring);
            context->FillGeometry((ID2D1Geometry*)ring, nativeBrush, null);
        }
        finally
        {
            WindowsComOwner.Release(ring);
            WindowsComOwner.Release(inner);
            WindowsComOwner.Release(outer);
            if (ownsBrush)
            {
                WindowsComOwner.Release(nativeBrush);
            }
        }
    }

    public void DrawBoxShadow(ID2D1DeviceContext* context, BoxShadowCommand shadow)
    {
        if (shadow.Bounds.Width <= 0 || shadow.Bounds.Height <= 0 || shadow.Color.A <= 0)
        {
            return;
        }

        float spread = shadow.Spread;
        float baseX = shadow.Bounds.X + shadow.OffsetX - spread;
        float baseY = shadow.Bounds.Y + shadow.OffsetY - spread;
        float baseW = MathF.Max(0, shadow.Bounds.Width + spread * 2);
        float baseH = MathF.Max(0, shadow.Bounds.Height + spread * 2);
        if (baseW <= 0 || baseH <= 0)
        {
            return;
        }

        float radius = MathF.Max(0, shadow.Corners.Max + spread);
        float blur = MathF.Max(0, shadow.BlurRadius);
        if (blur <= 0.5f)
        {
            var solid = new D2D1_COLOR_F { r = shadow.Color.R, g = shadow.Color.G, b = shadow.Color.B, a = shadow.Color.A };
            FillRoundedRectangle(context, new DrawRect(baseX, baseY, baseW, baseH), radius, solid);
            return;
        }

        // Smooth concentric Gaussian-weighted feathering with zero offscreen bitmap allocation.
        int steps = Math.Clamp((int)MathF.Ceiling(blur * 0.75f), 5, 14);
        float totalWeight = 0f;
        Span<float> weights = stackalloc float[steps];
        for (int i = 0; i < steps; i++)
        {
            float t = (i + 0.5f) / steps;
            float w = MathF.Exp(-3.2f * t * t);
            weights[i] = w;
            totalWeight += w;
        }

        for (int i = steps - 1; i >= 0; i--)
        {
            float t = (i + 0.5f) / steps;
            float expand = blur * 1.45f * t;
            float layerAlpha = shadow.Color.A * (weights[i] / totalWeight) * 1.35f;
            if (layerAlpha <= 0.002f)
            {
                continue;
            }

            var color = new D2D1_COLOR_F
            {
                r = shadow.Color.R,
                g = shadow.Color.G,
                b = shadow.Color.B,
                a = MathF.Min(1f, layerAlpha)
            };
            FillRoundedRectangle(context,
                new DrawRect(baseX - expand, baseY - expand, baseW + expand * 2, baseH + expand * 2),
                radius + expand * 0.65f, color);
        }
    }

    public void DrawSurface(ID2D1DeviceContext* context, SurfaceCommand command)
    {
        DrawRect bounds = command.Bounds;
        SurfaceStyle style = command.Style;
        if (style is null || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        // 1. Soft drop shadow matching the surface silhouette.
        if (style.HasShadow)
        {
            DrawSurfaceShadow(context, bounds, style);
        }

        float outlineW = MathF.Max(0f, style.OutlineWidth);
        bool hasOutline = outlineW > 0f && style.OutlineColor.A > 0f;
        DrawRect innerBounds = hasOutline && bounds.Width > outlineW * 2f && bounds.Height > outlineW * 2f
            ? new DrawRect(bounds.X + outlineW, bounds.Y + outlineW, bounds.Width - outlineW * 2f, bounds.Height - outlineW * 2f)
            : bounds;

        ID2D1Geometry* outerGeom = CreateSurfaceGeometry(bounds, style, 0f);
        ID2D1Geometry* innerGeom = hasOutline ? CreateSurfaceGeometry(bounds, style, outlineW) : outerGeom;
        ID2D1Brush* fillBrush = null;
        bool ownsFillBrush = false;

        try
        {
            // 2. Crisp outer outline shell (painted underneath the inset inner body, matching StylePainter).
            if (hasOutline)
            {
                var outlineCol = new D2D1_COLOR_F
                {
                    r = style.OutlineColor.R,
                    g = style.OutlineColor.G,
                    b = style.OutlineColor.B,
                    a = style.OutlineColor.A
                };
                context->FillGeometry(outerGeom, (ID2D1Brush*)GetSolidBrush(outlineCol), null);
            }

            // 3. Body fill (solid or linear gradient).
            if (style.Fill.StartColor.A > 0f || style.Fill.EndColor.A > 0f)
            {
                fillBrush = CreateBrush(context, innerBounds, style.Fill, out ownsFillBrush);
                context->FillGeometry(innerGeom, fillBrush, null);
            }

            // 4. Clipped interior layers: procedural pattern, specular gloss cap, and fading inner rim.
            bool hasPattern = style.Pattern != SurfacePatternKind.None && style.PatternColor.A > 0f;
            bool hasGloss = style.GlossColor.A > 0f && style.GlossHeightFraction > 0f;
            bool hasRim = style.RimColor.A > 0f && style.RimWidth > 0f;

            if (hasPattern || hasGloss || hasRim)
            {
                var layerParams = new D2D1_LAYER_PARAMETERS1
                {
                    contentBounds = new D2D_RECT_F
                    {
                        left = bounds.X - 2f,
                        top = bounds.Y - 2f,
                        right = bounds.Right + 2f,
                        bottom = bounds.Bottom + 2f
                    },
                    geometricMask = innerGeom,
                    maskAntialiasMode = D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE,
                    maskTransform = new D2D_MATRIX_3X2_F { Anonymous = new D2D_MATRIX_3X2_F._Anonymous_e__Union { Anonymous1 = new D2D_MATRIX_3X2_F._Anonymous_e__Union._Anonymous1_e__Struct { m11 = 1, m22 = 1 } } },
                    opacity = 1f,
                    opacityBrush = null,
                    layerOptions = D2D1_LAYER_OPTIONS1.D2D1_LAYER_OPTIONS1_NONE
                };

                context->PushLayer(&layerParams, null);
                try
                {
                    if (hasPattern)
                    {
                        DrawSurfacePattern(context, innerBounds, style);
                    }

                    if (hasGloss)
                    {
                        DrawSurfaceGloss(context, innerBounds, style);
                    }

                    if (hasRim)
                    {
                        DrawSurfaceRim(context, bounds, innerGeom, style, outlineW);
                    }
                }
                finally
                {
                    context->PopLayer();
                }
            }
        }
        finally
        {
            if (ownsFillBrush)
            {
                WindowsComOwner.Release(fillBrush);
            }

            if (innerGeom != outerGeom)
            {
                WindowsComOwner.Release(innerGeom);
            }

            WindowsComOwner.Release(outerGeom);
        }
    }

    private void DrawSurfaceShadow(ID2D1DeviceContext* context, DrawRect bounds, SurfaceStyle style)
    {
        float blur = MathF.Max(0f, style.ShadowBlur);
        DrawRect shifted = new(bounds.X + style.ShadowOffsetX, bounds.Y + style.ShadowOffsetY, bounds.Width, bounds.Height);
        if (blur <= 0.5f)
        {
            ID2D1Geometry* g = CreateSurfaceGeometry(shifted, style, 0f);
            try
            {
                var c = new D2D1_COLOR_F { r = style.ShadowColor.R, g = style.ShadowColor.G, b = style.ShadowColor.B, a = style.ShadowColor.A };
                context->FillGeometry(g, (ID2D1Brush*)GetSolidBrush(c), null);
            }
            finally
            {
                WindowsComOwner.Release(g);
            }

            return;
        }

        int steps = Math.Clamp((int)MathF.Ceiling(blur * 0.75f), 5, 12);
        float totalWeight = 0f;
        Span<float> weights = stackalloc float[steps];
        for (int i = 0; i < steps; i++)
        {
            float t = (i + 0.5f) / steps;
            float w = MathF.Exp(-3.2f * t * t);
            weights[i] = w;
            totalWeight += w;
        }

        for (int i = steps - 1; i >= 0; i--)
        {
            float t = (i + 0.5f) / steps;
            float expand = blur * 1.4f * t;
            float layerAlpha = style.ShadowColor.A * (weights[i] / totalWeight) * 1.35f;
            if (layerAlpha <= 0.002f) continue;
            DrawRect expanded = new(shifted.X - expand, shifted.Y - expand, shifted.Width + expand * 2f, shifted.Height + expand * 2f);
            ID2D1Geometry* g = CreateSurfaceGeometry(expanded, style, -expand * 0.5f);
            try
            {
                var c = new D2D1_COLOR_F { r = style.ShadowColor.R, g = style.ShadowColor.G, b = style.ShadowColor.B, a = MathF.Min(1f, layerAlpha) };
                context->FillGeometry(g, (ID2D1Brush*)GetSolidBrush(c), null);
            }
            finally
            {
                WindowsComOwner.Release(g);
            }
        }
    }

    private void DrawSurfacePattern(ID2D1DeviceContext* context, DrawRect bounds, SurfaceStyle style)
    {
        float spacing = MathF.Max(style.PatternSpacing, 3f);
        var color = new D2D1_COLOR_F
        {
            r = style.PatternColor.R,
            g = style.PatternColor.G,
            b = style.PatternColor.B,
            a = style.PatternColor.A
        };
        ID2D1SolidColorBrush* brush = GetSolidBrush(color);

        if (style.Pattern == SurfacePatternKind.HalftoneDots)
        {
            float maxR = MathF.Max(style.PatternRadius, 0.5f);
            float fadeSpan = style.PatternFadeTo - style.PatternFadeFrom;
            int rows = Math.Min((int)MathF.Ceiling(bounds.Height / spacing) + 1, 96);
            int cols = Math.Min((int)MathF.Ceiling(bounds.Width / spacing) + 1, 128);
            for (int row = 0; row < rows; row++)
            {
                float cy = bounds.Y + (row + 0.5f) * spacing;
                float ny = bounds.Height > 0f ? Math.Clamp((cy - bounds.Y) / bounds.Height, 0f, 1f) : 0f;
                float factor = MathF.Abs(fadeSpan) < 1e-4f
                    ? 1f
                    : Math.Clamp((ny - style.PatternFadeFrom) / fadeSpan, 0f, 1f);
                float r = maxR * factor;
                if (r < 0.25f) continue;

                float xOffset = (row & 1) != 0 ? spacing * 0.5f : 0f;
                for (int col = 0; col < cols; col++)
                {
                    float cx = bounds.X + col * spacing + xOffset;
                    var ellipse = new D2D1_ELLIPSE { point = new D2D_POINT_2F { x = cx, y = cy }, radiusX = r, radiusY = r };
                    context->FillEllipse(&ellipse, (ID2D1Brush*)brush);
                }
            }
        }
        else if (style.Pattern == SurfacePatternKind.MicroGrain)
        {
            float cell = MathF.Max(spacing * 0.5f, 3f);
            int rows = Math.Min((int)MathF.Ceiling(bounds.Height / cell), 64);
            int cols = Math.Min((int)MathF.Ceiling(bounds.Width / cell), 96);
            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < cols; col++)
                {
                    uint h = (uint)(row * 73856093 ^ col * 19349663);
                    h ^= h >> 13;
                    h *= 1274126177u;
                    if ((h & 3u) != 0u) continue;
                    float rx = bounds.X + col * cell + ((h >> 8) & 3u) * 0.5f;
                    float ry = bounds.Y + row * cell + ((h >> 10) & 3u) * 0.5f;
                    var rect = new D2D_RECT_F { left = rx, top = ry, right = rx + 1.25f, bottom = ry + 1.25f };
                    context->FillRectangle(&rect, (ID2D1Brush*)brush);
                }
            }
        }
    }

    private void DrawSurfaceGloss(ID2D1DeviceContext* context, DrawRect innerBounds, SurfaceStyle style)
    {
        float insetX = innerBounds.Height * Math.Clamp(style.GlossSideInset, 0f, 0.45f);
        float glossW = innerBounds.Width - insetX * 2f;
        float glossH = innerBounds.Height * Math.Clamp(style.GlossHeightFraction, 0.05f, 0.85f);
        if (glossW <= 2f || glossH <= 1f) return;
        float topY = innerBounds.Y + 1.5f;
        var glossBounds = new DrawRect(innerBounds.X + insetX, topY, glossW, glossH);
        var glossBrush = DrawBrush.Vertical(style.GlossColor, style.GlossColor with { A = style.GlossColor.A * 0.15f });
        FillGradientRoundedRect(context, glossBounds, CornerRadii.All(glossH * 0.5f), glossBrush);
    }

    private void DrawSurfaceRim(ID2D1DeviceContext* context, DrawRect bounds, ID2D1Geometry* innerGeom, SurfaceStyle style, float outlineW)
    {
        float rimW = MathF.Max(0.5f, style.RimWidth);
        DrawBrush rimBrushSpec = style.RimFadeFraction >= 0.99f
            ? DrawBrush.Solid(style.RimColor)
            : DrawBrush.Linear(style.RimColor, style.RimColor with { A = 0f },
                0f, 0f, 0f, Math.Clamp(style.RimFadeFraction, 0.05f, 1f));
        ID2D1Brush* rimBrush = CreateBrush(context, bounds, rimBrushSpec, out bool ownsRim);
        try
        {
            context->DrawGeometry(innerGeom, rimBrush, rimW * 2f, null);
        }
        finally
        {
            if (ownsRim)
            {
                WindowsComOwner.Release(rimBrush);
            }
        }
    }

    private ID2D1Geometry* CreateSurfaceGeometry(DrawRect bounds, SurfaceStyle style, float inset)
    {
        DrawRect rect = inset == 0f
            ? bounds
            : new DrawRect(bounds.X + inset, bounds.Y + inset,
                MathF.Max(1f, bounds.Width - inset * 2f), MathF.Max(1f, bounds.Height - inset * 2f));

        switch (style.Shape)
        {
            case SurfaceShapeKind.Pill:
                return CreateRoundedRectGeometry(rect, CornerRadii.All(MathF.Min(rect.Width, rect.Height) * 0.5f));

            case SurfaceShapeKind.ChamferedBox:
            {
                float c = Math.Clamp(style.Chamfer - inset * 0.414f, 0f, MathF.Min(rect.Width, rect.Height) * 0.5f);
                ID2D1PathGeometry* path = null;
                ID2D1GeometrySink* sink = null;
                Factory->CreatePathGeometry(&path);
                try
                {
                    path->Open(&sink);
                    sink->BeginFigure(new D2D_POINT_2F { x = rect.X + c, y = rect.Y }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right - c, y = rect.Y });
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right, y = rect.Y + c });
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right, y = rect.Bottom - c });
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right - c, y = rect.Bottom });
                    sink->AddLine(new D2D_POINT_2F { x = rect.X + c, y = rect.Bottom });
                    sink->AddLine(new D2D_POINT_2F { x = rect.X, y = rect.Bottom - c });
                    sink->AddLine(new D2D_POINT_2F { x = rect.X, y = rect.Y + c });
                    sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
                    sink->Close();
                    return (ID2D1Geometry*)path;
                }
                catch
                {
                    WindowsComOwner.Release(path);
                    throw;
                }
                finally
                {
                    WindowsComOwner.Release(sink);
                }
            }

            case SurfaceShapeKind.SlantedBox:
            {
                float skew = Math.Clamp(MathF.Tan(style.SlantDegrees * MathF.PI / 180f) * rect.Height, -rect.Width * 0.45f, rect.Width * 0.45f);
                float a = MathF.Max(skew, 0f);
                float b = MathF.Max(-skew, 0f);
                ID2D1PathGeometry* path = null;
                ID2D1GeometrySink* sink = null;
                Factory->CreatePathGeometry(&path);
                try
                {
                    path->Open(&sink);
                    sink->BeginFigure(new D2D_POINT_2F { x = rect.X + a, y = rect.Y }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right - b, y = rect.Y });
                    sink->AddLine(new D2D_POINT_2F { x = rect.Right - a, y = rect.Bottom });
                    sink->AddLine(new D2D_POINT_2F { x = rect.X + b, y = rect.Bottom });
                    sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
                    sink->Close();
                    return (ID2D1Geometry*)path;
                }
                catch
                {
                    WindowsComOwner.Release(path);
                    throw;
                }
                finally
                {
                    WindowsComOwner.Release(sink);
                }
            }

            default:
            {
                CornerRadii adjusted = inset == 0f
                    ? style.Corners
                    : new CornerRadii(
                        MathF.Max(0f, style.Corners.TopLeft - inset),
                        MathF.Max(0f, style.Corners.TopRight - inset),
                        MathF.Max(0f, style.Corners.BottomRight - inset),
                        MathF.Max(0f, style.Corners.BottomLeft - inset));
                return CreateRoundedRectGeometry(rect, adjusted);
            }
        }
    }

    public ID2D1Geometry* CreateRoundedRectGeometry(DrawRect bounds, CornerRadii corners)
    {
        float maxR = MathF.Min(bounds.Width, bounds.Height) * 0.5f;
        float tl = Math.Clamp(corners.TopLeft, 0, maxR);
        float tr = Math.Clamp(corners.TopRight, 0, maxR);
        float br = Math.Clamp(corners.BottomRight, 0, maxR);
        float bl = Math.Clamp(corners.BottomLeft, 0, maxR);

        if (tl == tr && tl == br && tl == bl)
        {
            var rounded = new D2D1_ROUNDED_RECT
            {
                rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
                radiusX = tl,
                radiusY = tl
            };
            ID2D1RoundedRectangleGeometry* geom = null;
            Factory->CreateRoundedRectangleGeometry(&rounded, &geom);
            return (ID2D1Geometry*)geom;
        }

        const float Kappa = 0.5522848f;
        ID2D1PathGeometry* path = null;
        ID2D1GeometrySink* sink = null;
        Factory->CreatePathGeometry(&path);
        try
        {
            path->Open(&sink);
            sink->BeginFigure(new D2D_POINT_2F { x = bounds.X + tl, y = bounds.Y }, D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED);
            sink->AddLine(new D2D_POINT_2F { x = bounds.Right - tr, y = bounds.Y });
            if (tr > 0)
            {
                var b = new D2D1_BEZIER_SEGMENT
                {
                    point1 = new D2D_POINT_2F { x = bounds.Right - tr + tr * Kappa, y = bounds.Y },
                    point2 = new D2D_POINT_2F { x = bounds.Right, y = bounds.Y + tr - tr * Kappa },
                    point3 = new D2D_POINT_2F { x = bounds.Right, y = bounds.Y + tr }
                };
                sink->AddBezier(&b);
            }

            sink->AddLine(new D2D_POINT_2F { x = bounds.Right, y = bounds.Bottom - br });
            if (br > 0)
            {
                var b = new D2D1_BEZIER_SEGMENT
                {
                    point1 = new D2D_POINT_2F { x = bounds.Right, y = bounds.Bottom - br + br * Kappa },
                    point2 = new D2D_POINT_2F { x = bounds.Right - br + br * Kappa, y = bounds.Bottom },
                    point3 = new D2D_POINT_2F { x = bounds.Right - br, y = bounds.Bottom }
                };
                sink->AddBezier(&b);
            }

            sink->AddLine(new D2D_POINT_2F { x = bounds.X + bl, y = bounds.Bottom });
            if (bl > 0)
            {
                var b = new D2D1_BEZIER_SEGMENT
                {
                    point1 = new D2D_POINT_2F { x = bounds.X + bl - bl * Kappa, y = bounds.Bottom },
                    point2 = new D2D_POINT_2F { x = bounds.X, y = bounds.Bottom - bl + bl * Kappa },
                    point3 = new D2D_POINT_2F { x = bounds.X, y = bounds.Bottom - bl }
                };
                sink->AddBezier(&b);
            }

            sink->AddLine(new D2D_POINT_2F { x = bounds.X, y = bounds.Y + tl });
            if (tl > 0)
            {
                var b = new D2D1_BEZIER_SEGMENT
                {
                    point1 = new D2D_POINT_2F { x = bounds.X, y = bounds.Y + tl - tl * Kappa },
                    point2 = new D2D_POINT_2F { x = bounds.X + tl - tl * Kappa, y = bounds.Y },
                    point3 = new D2D_POINT_2F { x = bounds.X + tl, y = bounds.Y }
                };
                sink->AddBezier(&b);
            }

            sink->EndFigure(D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED);
            sink->Close();
            return (ID2D1Geometry*)path;
        }
        finally
        {
            WindowsComOwner.Release(sink);
        }
    }

    private ID2D1Brush* CreateBrush(ID2D1DeviceContext* context, DrawRect bounds, DrawBrush brush, out bool ownsBrush)
    {
        if (brush.Kind == DrawBrushKind.Solid || brush.StartColor == brush.EndColor)
        {
            ownsBrush = false;
            var solid = new D2D1_COLOR_F
            {
                r = brush.StartColor.R,
                g = brush.StartColor.G,
                b = brush.StartColor.B,
                a = brush.StartColor.A
            };
            return (ID2D1Brush*)GetSolidBrush(solid);
        }

        D2D1_GRADIENT_STOP* stops = stackalloc D2D1_GRADIENT_STOP[2];
        stops[0] = new D2D1_GRADIENT_STOP
        {
            position = 0f,
            color = new D2D1_COLOR_F { r = brush.StartColor.R, g = brush.StartColor.G, b = brush.StartColor.B, a = brush.StartColor.A }
        };
        stops[1] = new D2D1_GRADIENT_STOP
        {
            position = 1f,
            color = new D2D1_COLOR_F { r = brush.EndColor.R, g = brush.EndColor.G, b = brush.EndColor.B, a = brush.EndColor.A }
        };

        ID2D1GradientStopCollection* stopCollection = null;
        ID2D1LinearGradientBrush* linearBrush = null;
        try
        {
            context->CreateGradientStopCollection(stops, 2, D2D1_GAMMA.D2D1_GAMMA_2_2,
                D2D1_EXTEND_MODE.D2D1_EXTEND_MODE_CLAMP, &stopCollection);
            var props = new D2D1_LINEAR_GRADIENT_BRUSH_PROPERTIES
            {
                startPoint = new D2D_POINT_2F { x = bounds.X + bounds.Width * brush.StartX, y = bounds.Y + bounds.Height * brush.StartY },
                endPoint = new D2D_POINT_2F { x = bounds.X + bounds.Width * brush.EndX, y = bounds.Y + bounds.Height * brush.EndY }
            };
            context->CreateLinearGradientBrush(&props, null, stopCollection, &linearBrush);
            ownsBrush = true;
            return (ID2D1Brush*)linearBrush;
        }
        finally
        {
            WindowsComOwner.Release(stopCollection);
        }
    }

    public void DrawLine(
        ID2D1DeviceContext* context, float startX, float startY, float endX, float endY, float width, D2D1_COLOR_F color)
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

        ID2D1SolidColorBrush* brush = GetSolidBrush(color);
        var start = new D2D_POINT_2F { x = startX, y = startY };
        var end = new D2D_POINT_2F { x = endX, y = endY };
        context->DrawLine(start, end, (ID2D1Brush*)brush, width, null);
    }

    public void DrawEllipse(
        ID2D1DeviceContext* context, DrawRect bounds, D2D1_COLOR_F? fill, D2D1_COLOR_F? stroke, float strokeWidth)
    {
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Ellipse bounds must be finite and non-negative.");
        }

        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        if (stroke is not null && (!float.IsFinite(strokeWidth) || strokeWidth < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(strokeWidth), "Stroke width must be finite and non-negative.");
        }

        var ellipse = new D2D1_ELLIPSE
        {
            point = new D2D_POINT_2F { x = bounds.X + bounds.Width * 0.5f, y = bounds.Y + bounds.Height * 0.5f },
            radiusX = bounds.Width * 0.5f,
            radiusY = bounds.Height * 0.5f
        };

        if (fill is { } fillColor)
        {
            context->FillEllipse(&ellipse, (ID2D1Brush*)GetSolidBrush(fillColor));
        }

        if (stroke is { } strokeColor && strokeWidth > 0)
        {
            context->DrawEllipse(&ellipse, (ID2D1Brush*)GetSolidBrush(strokeColor), strokeWidth, null);
        }
    }

    public void DrawPath(
        ID2D1DeviceContext* context, PathCommand path, D2D1_COLOR_F? fill, D2D1_COLOR_F? stroke)
    {
        ArgumentNullException.ThrowIfNull(path.Figures);
        if (path.Figures.Count == 0)
        {
            return;
        }

        bool hasFill = fill is not null;
        bool hasStroke = stroke is not null && path.StrokeWidth > 0;
        if (!hasFill && !hasStroke)
        {
            return;
        }

        if (stroke is not null && (!float.IsFinite(path.StrokeWidth) || path.StrokeWidth < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(path), "Stroke width must be finite and non-negative.");
        }

        var lookupKey = new PathGeometryKey(path.Figures, path.FillRule, hasFill);
        if (!pathGeometries.TryGetValue(lookupKey, out nint cachedGeometry))
        {
            ID2D1PathGeometry* created = CreatePathGeometry(path, hasFill);
            cachedGeometry = (nint)created;
            pathGeometries.Add(lookupKey.Snapshot(), cachedGeometry);
        }

        ID2D1PathGeometry* geometry = (ID2D1PathGeometry*)cachedGeometry;
        if (fill is { } fillColor)
        {
            context->FillGeometry((ID2D1Geometry*)geometry, (ID2D1Brush*)GetSolidBrush(fillColor), null);
        }

        if (stroke is { } strokeColor && path.StrokeWidth > 0)
        {
            context->DrawGeometry((ID2D1Geometry*)geometry, (ID2D1Brush*)GetSolidBrush(strokeColor), path.StrokeWidth, null);
        }
    }

    private ID2D1PathGeometry* CreatePathGeometry(PathCommand path, bool hasFill)
    {
        ID2D1PathGeometry* geometry = null;
        ID2D1GeometrySink* sink = null;
        try
        {
            Factory->CreatePathGeometry(&geometry);
            geometry->Open(&sink);
            sink->SetFillMode(path.FillRule == PathFillRule.NonZero
                ? D2D1_FILL_MODE.D2D1_FILL_MODE_WINDING
                : D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE);

            foreach (PathFigure figure in path.Figures)
            {
                ValidatePoint(figure.Start);
                sink->BeginFigure(
                    new D2D_POINT_2F { x = figure.Start.X, y = figure.Start.Y },
                    hasFill ? D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_FILLED : D2D1_FIGURE_BEGIN.D2D1_FIGURE_BEGIN_HOLLOW);

                foreach (PathSegment segment in figure.Segments)
                {
                    switch (segment)
                    {
                        case LineToSegment line:
                            ValidateFinite(line.X, line.Y);
                            sink->AddLine(new D2D_POINT_2F { x = line.X, y = line.Y });
                            break;

                        case QuadraticBezierToSegment quad:
                            ValidateFinite(quad.ControlX, quad.ControlY);
                            ValidateFinite(quad.EndX, quad.EndY);
                            var quadSeg = new D2D1_QUADRATIC_BEZIER_SEGMENT
                            {
                                point1 = new D2D_POINT_2F { x = quad.ControlX, y = quad.ControlY },
                                point2 = new D2D_POINT_2F { x = quad.EndX, y = quad.EndY }
                            };
                            sink->AddQuadraticBezier(&quadSeg);
                            break;

                        case CubicBezierToSegment cubic:
                            ValidateFinite(cubic.Control1X, cubic.Control1Y);
                            ValidateFinite(cubic.Control2X, cubic.Control2Y);
                            ValidateFinite(cubic.EndX, cubic.EndY);
                            var cubicSeg = new D2D1_BEZIER_SEGMENT
                            {
                                point1 = new D2D_POINT_2F { x = cubic.Control1X, y = cubic.Control1Y },
                                point2 = new D2D_POINT_2F { x = cubic.Control2X, y = cubic.Control2Y },
                                point3 = new D2D_POINT_2F { x = cubic.EndX, y = cubic.EndY }
                            };
                            sink->AddBezier(&cubicSeg);
                            break;

                        case ArcToSegment arc:
                            ValidateFinite(arc.EndX, arc.EndY);
                            ValidateFinite(arc.RadiusX, arc.RadiusY);
                            if (!float.IsFinite(arc.RotationDegrees) || arc.RadiusX < 0 || arc.RadiusY < 0)
                            {
                                throw new ArgumentOutOfRangeException(nameof(path), "Arc radii must be finite and non-negative.");
                            }

                            var arcSeg = new D2D1_ARC_SEGMENT
                            {
                                point = new D2D_POINT_2F { x = arc.EndX, y = arc.EndY },
                                size = new D2D_SIZE_F { width = arc.RadiusX, height = arc.RadiusY },
                                rotationAngle = arc.RotationDegrees,
                                sweepDirection = arc.SweepClockwise
                                    ? D2D1_SWEEP_DIRECTION.D2D1_SWEEP_DIRECTION_CLOCKWISE
                                    : D2D1_SWEEP_DIRECTION.D2D1_SWEEP_DIRECTION_COUNTER_CLOCKWISE,
                                arcSize = arc.IsLargeArc
                                    ? D2D1_ARC_SIZE.D2D1_ARC_SIZE_LARGE
                                    : D2D1_ARC_SIZE.D2D1_ARC_SIZE_SMALL
                            };
                            sink->AddArc(&arcSeg);
                            break;

                        default:
                            throw new NotSupportedException($"Unsupported path segment '{segment.GetType().Name}'.");
                    }
                }

                sink->EndFigure(figure.IsClosed
                    ? D2D1_FIGURE_END.D2D1_FIGURE_END_CLOSED
                    : D2D1_FIGURE_END.D2D1_FIGURE_END_OPEN);
            }

            sink->Close();
            ID2D1PathGeometry* result = geometry;
            geometry = null;
            return result;
        }
        finally
        {
            WindowsComOwner.Release(sink);
            WindowsComOwner.Release(geometry);
        }
    }

    private static void ValidatePoint(DrawPoint point) => ValidateFinite(point.X, point.Y);

    private static void ValidateFinite(float x, float y)
    {
        if (!float.IsFinite(x) || !float.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(x), "Path coordinates must be finite.");
        }
    }

    public void FillRoundedBorder(ID2D1DeviceContext* context, InsideBorderGeometry geometry, D2D1_COLOR_F color)
    {
        ID2D1SolidColorBrush* brush = GetSolidBrush(color);
        D2D1_ROUNDED_RECT outerBounds = Rounded(geometry.OuterBounds, geometry.OuterRadius);

        if (geometry.InnerBounds is not { } innerBounds)
        {
            context->FillRoundedRectangle(&outerBounds, (ID2D1Brush*)brush);
            return;
        }

        if (geometry.OuterRadius == 0)
        {
            float halfWidth = geometry.BorderWidth / 2;
            var midRect = new D2D_RECT_F
            {
                left = geometry.OuterBounds.X + halfWidth,
                top = geometry.OuterBounds.Y + halfWidth,
                right = geometry.OuterBounds.Right - halfWidth,
                bottom = geometry.OuterBounds.Bottom - halfWidth
            };
            context->DrawRectangle(&midRect, (ID2D1Brush*)brush, geometry.BorderWidth, null);
            return;
        }

        if (geometry.OuterRadius >= geometry.BorderWidth)
        {
            float halfWidth = geometry.BorderWidth / 2;
            float midRadius = geometry.OuterRadius - halfWidth;
            var midRounded = new D2D1_ROUNDED_RECT
            {
                rect = new D2D_RECT_F
                {
                    left = geometry.OuterBounds.X + halfWidth,
                    top = geometry.OuterBounds.Y + halfWidth,
                    right = geometry.OuterBounds.Right - halfWidth,
                    bottom = geometry.OuterBounds.Bottom - halfWidth
                },
                radiusX = midRadius,
                radiusY = midRadius
            };
            context->DrawRoundedRectangle(&midRounded, (ID2D1Brush*)brush, geometry.BorderWidth, null);
            return;
        }

        ID2D1RoundedRectangleGeometry* outer = null;
        ID2D1RoundedRectangleGeometry* inner = null;
        ID2D1GeometryGroup* ring = null;
        try
        {
            Factory->CreateRoundedRectangleGeometry(&outerBounds, &outer);
            D2D1_ROUNDED_RECT innerRectangle = Rounded(innerBounds, geometry.InnerRadius);
            Factory->CreateRoundedRectangleGeometry(&innerRectangle, &inner);
            ID2D1Geometry** geometries = stackalloc ID2D1Geometry*[2]
            {
                (ID2D1Geometry*)outer,
                (ID2D1Geometry*)inner
            };
            Factory->CreateGeometryGroup(D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE, geometries, 2, &ring);
            context->FillGeometry((ID2D1Geometry*)ring, (ID2D1Brush*)brush, null);
        }
        finally
        {
            WindowsComOwner.Release(ring);
            WindowsComOwner.Release(inner);
            WindowsComOwner.Release(outer);
        }
    }

    public void Dispose()
    {
        ReleaseCachedSolidBrushes();
        pathGeometries.Clear();
        owner.Dispose();
    }

    internal void TrimCaches()
    {
        pathGeometries.Clear();
        foreach (nint brush in cachedSolidBrushes.Values)
        {
            WindowsComOwner.Release(brush);
        }

        cachedSolidBrushes.Clear();
    }

    private static D2D1_ROUNDED_RECT Rounded(DrawRect bounds, float radius) => new()
    {
        rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
        radiusX = radius,
        radiusY = radius
    };
}

internal readonly struct PathGeometryKey : IEquatable<PathGeometryKey>
{
    public IReadOnlyList<PathFigure> Figures { get; }
    public PathFillRule FillRule { get; }
    public bool HasFill { get; }
    public int Hash { get; }

    public PathGeometryKey(IReadOnlyList<PathFigure> figures, PathFillRule fillRule, bool hasFill)
    {
        Figures = figures;
        FillRule = fillRule;
        HasFill = hasFill;
        var hash = new HashCode();
        hash.Add(fillRule);
        hash.Add(hasFill);
        hash.Add(figures.Count);
        for (int i = 0; i < figures.Count; i++)
        {
            PathFigure figure = figures[i];
            hash.Add(figure.Start);
            hash.Add(figure.IsClosed);
            hash.Add(figure.Segments.Count);
            for (int j = 0; j < figure.Segments.Count; j++)
            {
                hash.Add(figure.Segments[j]);
            }
        }

        Hash = hash.ToHashCode();
    }

    private PathGeometryKey(IReadOnlyList<PathFigure> figures, PathFillRule fillRule, bool hasFill, int hash)
    {
        Figures = figures;
        FillRule = fillRule;
        HasFill = hasFill;
        Hash = hash;
    }

    public PathGeometryKey Snapshot()
    {
        var figures = new PathFigure[Figures.Count];
        for (int i = 0; i < Figures.Count; i++)
        {
            PathFigure figure = Figures[i];
            var segments = new PathSegment[figure.Segments.Count];
            for (int j = 0; j < figure.Segments.Count; j++)
            {
                segments[j] = figure.Segments[j];
            }

            figures[i] = new PathFigure(figure.Start, segments, figure.IsClosed);
        }

        return new PathGeometryKey(figures, FillRule, HasFill, Hash);
    }

    public bool Equals(PathGeometryKey other)
    {
        if (Hash != other.Hash || FillRule != other.FillRule || HasFill != other.HasFill)
        {
            return false;
        }

        if (ReferenceEquals(Figures, other.Figures))
        {
            return true;
        }

        if (Figures.Count != other.Figures.Count)
        {
            return false;
        }

        for (int i = 0; i < Figures.Count; i++)
        {
            PathFigure left = Figures[i];
            PathFigure right = other.Figures[i];
            if (left.Start != right.Start || left.IsClosed != right.IsClosed ||
                left.Segments.Count != right.Segments.Count)
            {
                return false;
            }

            if (ReferenceEquals(left.Segments, right.Segments))
            {
                continue;
            }

            for (int j = 0; j < left.Segments.Count; j++)
            {
                if (!Equals(left.Segments[j], right.Segments[j]))
                {
                    return false;
                }
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => obj is PathGeometryKey other && Equals(other);

    public override int GetHashCode() => Hash;
}

internal readonly record struct InsideBorderGeometry(
    DrawRect OuterBounds, float OuterRadius, DrawRect? InnerBounds, float InnerRadius, float BorderWidth)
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
            return new InsideBorderGeometry(bounds, outerRadius, null, 0, width);
        }

        DrawRect inner = new(bounds.X + width, bounds.Y + width,
            bounds.Width - 2 * width, bounds.Height - 2 * width);
        float innerRadius = MathF.Min(MathF.Max(outerRadius - width, 0), MathF.Min(inner.Width, inner.Height) / 2);
        return new InsideBorderGeometry(bounds, outerRadius, inner, innerRadius, width);
    }
}