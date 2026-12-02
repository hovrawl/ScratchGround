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

namespace ScratchGround;

/// <summary>
/// The graphics device chain shared by every window: a Direct3D 11 device, the Direct2D device and
/// immediate context built on it, and the DirectComposition device. It also holds the drawing
/// helpers that need that context, written in logical units. Everything must be used on the single
/// UI thread that created it.
/// </summary>
/// <remarks>
/// Not handled yet: device loss. If the graphics device is removed, every surface must be recreated.
/// </remarks>
internal sealed unsafe class GraphicsDevices : IDisposable
{
    private readonly ComOwner owner = new();
    private readonly Dictionary<ShadowKey, ID2D1Bitmap1> shadowTiles = [];

    private readonly record struct ShadowKey(uint Dpi, ShadowStyle Style);

    public GraphicsDevices()
    {
        try
        {
            // BGRA support is required for Direct2D interop.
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

            // The DXGI view of the same device is what Direct2D and DirectComposition consume.
            var dxgiDevice = owner.Add((IDXGIDevice)d3dDevice);

            PInvoke.D2D1CreateDevice(dxgiDevice, default(D2D1_CREATION_PROPERTIES?), out ID2D1Device d2dDevice)
                .ThrowOnFailure();
            owner.Add(d2dDevice);

            d2dDevice.CreateDeviceContext(
                D2D1_DEVICE_CONTEXT_OPTIONS.D2D1_DEVICE_CONTEXT_OPTIONS_NONE,
                out ID2D1DeviceContext context);
            Context = owner.Add(context);

            Guid compositionDeviceId = typeof(IDCompositionDevice).GUID;
            PInvoke.DCompositionCreateDevice2(dxgiDevice, &compositionDeviceId, out object compositionObject)
                .ThrowOnFailure();
            Composition = owner.Add((IDCompositionDevice)compositionObject);
        }
        catch
        {
            owner.Dispose();
            throw;
        }
    }

    /// <summary>
    /// An optional diagnostic sink. When set, a partial update reports when the offset the composition surface
    /// hands back (relative to the rectangle's own origin) is different from the previous partial update's.
    /// </summary>
    public Action<string>? Trace { get; set; }

    private int lastDeltaX;
    private int lastDeltaY;
    private bool haveLastDelta;

    /// <summary>The Direct2D immediate context. Its DPI is set on every draw, never assumed.</summary>
    public ID2D1DeviceContext Context { get; }

    public IDCompositionDevice Composition { get; }

    public void Dispose()
    {
        // Tiles are registered with the owner, so releasing the owner releases them too.
        shadowTiles.Clear();
        owner.Dispose();
    }

    /// <summary>A premultiplied-alpha composition surface of the given size in physical pixels.</summary>
    public IDCompositionSurface CreateSurface(int widthPixels, int heightPixels)
    {
        Composition.CreateSurface(
            (uint)widthPixels,
            (uint)heightPixels,
            DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
            DXGI_ALPHA_MODE.DXGI_ALPHA_MODE_PREMULTIPLIED,
            out IDCompositionSurface surface);
        return surface;
    }

    /// <summary>
    /// Draws into a composition surface. With a dirty rectangle (physical pixels, surface
    /// coordinates), only that rectangle is updated; its previous contents are undefined, so it is
    /// cleared and the callback is replayed clipped to it. The callback receives the surface size in
    /// logical units and draws in logical units.
    /// </summary>
    public void DrawIntoSurface(
        IDCompositionSurface surface,
        int widthPixels,
        int heightPixels,
        uint dpi,
        RECT? dirtyRect,
        Action<float, float> draw)
    {
        RECT dirty = dirtyRect
            ?? new RECT { left = 0, top = 0, right = widthPixels, bottom = heightPixels };

        Guid surfaceId = typeof(IDXGISurface).GUID;
        Point offset;

        // The offset is where the dirty rectangle's top-left lives inside the returned texture. It is
        // not necessarily the rectangle's own position, so drawing is translated by it. It can also differ
        // between updates of the very same rectangle (it was seen alternating by one pixel), and the
        // translation in logical units is then not exactly integral in device space, which can move text
        // that Direct2D snaps. Text is therefore aligned and drawn unsnapped (see TextService.Draw).
        // Set Trace to see when the offset changes.
        surface.BeginDraw(dirtyRect.HasValue ? &dirty : null, &surfaceId, out object updateObject, &offset);

        var dxgiSurface = (IDXGISurface)updateObject;
        ID2D1Bitmap1? target = null;

        if (Trace is not null && dirtyRect.HasValue)
        {
            int deltaX = offset.X - dirty.left;
            int deltaY = offset.Y - dirty.top;

            if (!haveLastDelta || deltaX != lastDeltaX || deltaY != lastDeltaY)
            {
                Trace($"partial update: texture offset minus the rectangle's origin is ({deltaX}, {deltaY}) (offset ({offset.X}, {offset.Y}), rectangle origin ({dirty.left}, {dirty.top})){(haveLastDelta ? ", CHANGED" : string.Empty)}.");
                lastDeltaX = deltaX;
                lastDeltaY = deltaY;
                haveLastDelta = true;
            }
        }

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

            Context.CreateBitmapFromDxgiSurface(dxgiSurface, &bitmapProperties, out target);
            Context.SetTarget(target);

            // SetTarget does not change the context's DPI, and the bitmap's DPI is not used for
            // drawing. Without this call logical units would be drawn as raw pixels.
            Context.SetDpi(dpi, dpi);

            float scale = (float)Placement.BaseDpi / dpi;

            // Surface point (x, y) lands at texture point (offset + (x, y) - dirty.TopLeft).
            var transform = new D2D_MATRIX_3X2_F();
            transform.m11 = 1;
            transform.m22 = 1;
            transform.dx = (offset.X - dirty.left) * scale;
            transform.dy = (offset.Y - dirty.top) * scale;

            Context.BeginDraw();
            Context.SetTransform(&transform);

            bool clipped = dirtyRect.HasValue;

            if (clipped)
            {
                var clip = new D2D_RECT_F
                {
                    left = dirty.left * scale,
                    top = dirty.top * scale,
                    right = dirty.right * scale,
                    bottom = dirty.bottom * scale
                };
                Context.PushAxisAlignedClip(&clip, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
            }

            var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
            Context.Clear(&transparent);

            draw(widthPixels * scale, heightPixels * scale);

            if (clipped)
            {
                Context.PopAxisAlignedClip();
            }

            Context.EndDraw(null, null).ThrowOnFailure();
        }
        finally
        {
            Context.SetTarget(null);
            ReleaseCom(target);
            Marshal.FinalReleaseComObject(dxgiSurface);
            surface.EndDraw();
        }
    }

    /// <summary>Clips following drawing to a rectangle in logical units, until <see cref="PopClip"/>. Call only from a draw callback.</summary>
    public void PushClip(float left, float top, float right, float bottom)
    {
        var rect = new D2D_RECT_F { left = left, top = top, right = right, bottom = bottom };
        Context.PushAxisAlignedClip(&rect, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
    }

    public void PopClip()
    {
        Context.PopAxisAlignedClip();
    }

    /// <summary>Fills a rounded rectangle in logical units. Call only from a draw callback.</summary>
    public void FillRoundedRectangle(
        float left,
        float top,
        float right,
        float bottom,
        float radius,
        D2D1_COLOR_F color)
    {
        Context.CreateSolidColorBrush(&color, null, out ID2D1SolidColorBrush brush);

        try
        {
            var roundedRectangle = new D2D1_ROUNDED_RECT
            {
                rect = new D2D_RECT_F { left = left, top = top, right = right, bottom = bottom },
                radiusX = radius,
                radiusY = radius
            };

            Context.FillRoundedRectangle(&roundedRectangle, brush);
        }
        finally
        {
            ReleaseCom(brush);
        }
    }

    /// <summary>Fills an inside border without painting its center. Call only from a draw callback.</summary>
    public void FillRoundedBorder(BorderGeometry geometry, D2D1_COLOR_F color)
    {
        ID2D1Factory? factory = null;
        ID2D1RoundedRectangleGeometry? outer = null;
        ID2D1RoundedRectangleGeometry? inner = null;
        ID2D1GeometryGroup? ring = null;
        ID2D1SolidColorBrush? brush = null;
        try
        {
            Context.GetFactory(out factory);
            D2D1_ROUNDED_RECT outerRectangle = RoundedRectangle(geometry.OuterBounds, geometry.OuterRadius);
            factory.CreateRoundedRectangleGeometry(&outerRectangle, out outer);
            Context.CreateSolidColorBrush(&color, null, out brush);

            if (geometry.InnerBounds is { } innerBounds)
            {
                D2D1_ROUNDED_RECT innerRectangle = RoundedRectangle(innerBounds, geometry.InnerRadius);
                factory.CreateRoundedRectangleGeometry(&innerRectangle, out inner);
                // A single alternate-fill geometry leaves the center untouched, including for translucent colors.
                factory.CreateGeometryGroup(D2D1_FILL_MODE.D2D1_FILL_MODE_ALTERNATE,
                    [outer, inner], 2, out ring);
                Context.FillGeometry(ring, brush, null);
            }
            else
            {
                Context.FillGeometry(outer, brush, null);
            }
        }
        finally
        {
            ReleaseCom(brush);
            ReleaseCom(ring);
            ReleaseCom(inner);
            ReleaseCom(outer);
            // GetFactory adds a reference, but its RCW can be shared: release only this acquisition.
            if (factory is not null)
            {
                Marshal.ReleaseComObject(factory);
            }
        }
    }

    private static D2D1_ROUNDED_RECT RoundedRectangle(DrawRect bounds, float radius) => new()
    {
        rect = new D2D_RECT_F { left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom },
        radiusX = radius,
        radiusY = radius
    };

    /// <summary>
    /// Draws a shadow into a surface by stretching a pre-blurred tile with nine regions. The surface is
    /// the shape plus the style's margin on every side, so it must be at least twice the border in each
    /// direction (a tall enough bar plus its margin always is).
    /// </summary>
    public void DrawShadow(
        IDCompositionSurface surface,
        int widthPixels,
        int heightPixels,
        uint dpi,
        ShadowStyle style)
    {
        ID2D1Bitmap1 tile = GetShadowTile(dpi, style);
        IReadOnlyList<SliceRect> slices = NineSlice.Compute(
            widthPixels,
            heightPixels,
            style.TileSizePixels(dpi),
            style.BorderPixels(dpi));

        DrawIntoSurface(
            surface,
            widthPixels,
            heightPixels,
            dpi,
            null,
            (_, _) => DrawSlices(tile, slices, dpi));
    }

    private void DrawSlices(ID2D1Bitmap1 tile, IReadOnlyList<SliceRect> slices, uint dpi)
    {
        float scale = (float)Placement.BaseDpi / dpi;

        foreach (SliceRect slice in slices)
        {
            if (slice.Destination.Width == 0 || slice.Destination.Height == 0)
            {
                continue;
            }

            var destination = new D2D_RECT_F
            {
                left = slice.Destination.X * scale,
                top = slice.Destination.Y * scale,
                right = slice.Destination.Right * scale,
                bottom = slice.Destination.Bottom * scale
            };
            var source = new D2D_RECT_F
            {
                left = slice.Source.X * scale,
                top = slice.Source.Y * scale,
                right = slice.Source.Right * scale,
                bottom = slice.Source.Bottom * scale
            };

            Context.DrawBitmap(
                tile,
                &destination,
                1f,
                D2D1_BITMAP_INTERPOLATION_MODE.D2D1_BITMAP_INTERPOLATION_MODE_LINEAR,
                &source);
        }
    }

    /// <summary>
    /// The pre-blurred tile for a shadow style at a DPI, built once with the Direct2D Shadow effect:
    /// a small silhouette is blurred and rendered into a bitmap that the nine regions are cut from.
    /// </summary>
    private ID2D1Bitmap1 GetShadowTile(uint dpi, ShadowStyle style)
    {
        var key = new ShadowKey(dpi, style);

        if (shadowTiles.TryGetValue(key, out ID2D1Bitmap1? cached))
        {
            return cached;
        }

        float scale = (float)Placement.BaseDpi / dpi;
        int margin = style.MarginPixels(dpi);
        int reach = style.ReachPixels(dpi);
        int tileSize = style.TileSizePixels(dpi);
        float marginLogical = margin * scale;
        float cardLogical = (2 * reach + 2) * scale;
        var black = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 1 };

        ID2D1Bitmap1 silhouette = CreateTargetBitmap(tileSize, tileSize, dpi);
        ID2D1Bitmap1 tile = CreateTargetBitmap(tileSize, tileSize, dpi);
        ID2D1Effect? effect = null;
        ID2D1Image? output = null;

        try
        {
            DrawIntoBitmap(
                silhouette,
                dpi,
                () => FillRoundedRectangle(
                    marginLogical,
                    marginLogical,
                    marginLogical + cardLogical,
                    marginLogical + cardLogical,
                    style.CornerRadius,
                    black));

            effect = CreateShadowEffect(silhouette, style);
            effect.GetOutput(out output);
            ID2D1Image image = output;
            DrawIntoBitmap(tile, dpi, () => DrawEffectOutput(image));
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

        owner.Add(tile);
        shadowTiles[key] = tile;
        return tile;
    }

    private ID2D1Effect CreateShadowEffect(ID2D1Bitmap1 silhouette, ShadowStyle style)
    {
        Guid shadowId = PInvoke.CLSID_D2D1Shadow;
        Context.CreateEffect(&shadowId, out ID2D1Effect effect);
        effect.SetInput(0, silhouette, true);

        effect.SetValue(
            (uint)D2D1_SHADOW_PROP.D2D1_SHADOW_PROP_BLUR_STANDARD_DEVIATION,
            D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN,
            BitConverter.GetBytes(style.Sigma),
            sizeof(float));

        float[] color = [0, 0, 0, style.Opacity];
        effect.SetValue(
            (uint)D2D1_SHADOW_PROP.D2D1_SHADOW_PROP_COLOR,
            D2D1_PROPERTY_TYPE.D2D1_PROPERTY_TYPE_UNKNOWN,
            MemoryMarshal.AsBytes<float>(color).ToArray(),
            4 * sizeof(float));

        return effect;
    }

    private void DrawEffectOutput(ID2D1Image image)
    {
        Context.DrawImage(
            image,
            null,
            null,
            D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR,
            D2D1_COMPOSITE_MODE.D2D1_COMPOSITE_MODE_SOURCE_OVER);
    }

    /// <summary>A premultiplied BGRA bitmap Direct2D can render to and draw from.</summary>
    private ID2D1Bitmap1 CreateTargetBitmap(int widthPixels, int heightPixels, uint dpi)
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

        Context.CreateBitmap(
            new D2D_SIZE_U { width = (uint)widthPixels, height = (uint)heightPixels },
            null,
            0,
            in properties,
            out ID2D1Bitmap1 bitmap);
        return bitmap;
    }

    /// <summary>Renders into an ordinary bitmap, in logical units, clearing it first.</summary>
    private void DrawIntoBitmap(ID2D1Bitmap1 bitmap, uint dpi, Action draw)
    {
        Context.SetTarget(bitmap);
        Context.SetDpi(dpi, dpi);

        var identity = new D2D_MATRIX_3X2_F();
        identity.m11 = 1;
        identity.m22 = 1;

        Context.BeginDraw();

        try
        {
            Context.SetTransform(&identity);

            var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
            Context.Clear(&transparent);

            draw();

            Context.EndDraw(null, null).ThrowOnFailure();
        }
        finally
        {
            Context.SetTarget(null);
        }
    }

    private static void ReleaseCom(object? comObject)
    {
        if (comObject is not null)
        {
            Marshal.FinalReleaseComObject(comObject);
        }
    }
}
