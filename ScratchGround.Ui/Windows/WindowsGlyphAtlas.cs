using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Dxgi.Common;

namespace ScratchGround;

/// <summary>
/// Persistent GPU Direct2D bitmap atlas that rasterizes opt-in <see cref="TextBoxCommand"/> runs
/// (such as COLRv1 color emojis) once into paged <c>ID2D1Bitmap1</c> textures and blits them on subsequent frames.
/// Supports frame-budgeted rasterization so cold misses never stall the UI thread.
/// </summary>
internal sealed unsafe class WindowsGlyphAtlas(WindowsGraphicsDevice devices, WindowsTextService text) : IDisposable
{
    private const int PageSize = 1024;
    private const int SlotPadding = 1;
    private const int MaxPages = 16;
    private const int MaxCachedDimensionPixels = 256;
    private const int MaxRasterizationsPerFrame = 12;
    private const double FrameBudgetMilliseconds = 5.0;

    private readonly record struct GlyphAtlasKey(
        string Text,
        TextStyle Style,
        int PixelWidth,
        int PixelHeight,
        bool Wrap,
        DrawColor Color);

    private readonly record struct PendingGlyph(
        GlyphAtlasKey Key,
        float WidthDips,
        float HeightDips);

    private readonly record struct BatchedGlyph(
        GlyphAtlasKey Key,
        GlyphAtlasSlot Slot,
        float WidthDips,
        float HeightDips);

    private readonly GlyphAtlasPacker packer = new(PageSize, PageSize, SlotPadding, MaxPages);
    private readonly Dictionary<GlyphAtlasKey, GlyphAtlasSlot> slots = [];
    private readonly List<nint> pageBitmaps = [];
    private readonly List<PendingGlyph> pending = [];
    private readonly HashSet<GlyphAtlasKey> pendingSet = [];
    private readonly List<BatchedGlyph> batch = [];
    private uint currentDpi;
    private bool disposed;

    public bool HasPendingWork { get; private set; }

    internal static bool ShouldCache(in RenderCommand command) =>
        command.TextRuns is null &&
        (command.CacheBitmap ||
         (command.Payload is string content && WindowsTextService.NeedsColorFont(content)));

    /// <summary>
    /// Rasterizes up to the per-frame budget of unseen cached text commands before the surface BeginDraw pass.
    /// Returns <see langword="false"/> if the graphics device was lost and needs recovery.
    /// </summary>
    public bool Prepare(ReadOnlySpan<RenderCommand> commands, uint dpi)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (dpi == 0)
        {
            dpi = 96;
        }

        if (currentDpi != dpi)
        {
            Clear();
            currentDpi = dpi;
        }

        pending.Clear();
        pendingSet.Clear();

        for (int i = 0; i < commands.Length; i++)
        {
            ref readonly RenderCommand command = ref commands[i];
            if (command.Kind != RenderCommandKind.TextBox || !ShouldCache(in command))
            {
                continue;
            }

            if (!TryBuildKey(in command, dpi, out GlyphAtlasKey key))
            {
                continue;
            }

            if (slots.ContainsKey(key) || !pendingSet.Add(key))
            {
                continue;
            }

            pending.Add(new PendingGlyph(key, command.Bounds.Width, command.Bounds.Height));
        }

        if (pending.Count == 0)
        {
            HasPendingWork = false;
            return true;
        }

        long startTimestamp = Stopwatch.GetTimestamp();
        double ticksToMilliseconds = 1000.0 / Stopwatch.Frequency;
        int nextPendingIndex = 0;
        int rasterizedCount = 0;

        try
        {
            while (nextPendingIndex < pending.Count)
            {
                if (rasterizedCount > 0)
                {
                    double elapsedMs = (Stopwatch.GetTimestamp() - startTimestamp) * ticksToMilliseconds;
                    if (rasterizedCount >= MaxRasterizationsPerFrame || elapsedMs >= FrameBudgetMilliseconds)
                    {
                        break;
                    }
                }

                PendingGlyph first = pending[nextPendingIndex];
                if (!packer.TryAllocate(first.Key.PixelWidth, first.Key.PixelHeight, out GlyphAtlasSlot firstSlot))
                {
                    // Atlas page budget exhausted; draw path will fall back to direct DrawInBox for this glyph.
                    nextPendingIndex++;
                    continue;
                }

                if (!RasterizePageSlice(
                        firstSlot.PageIndex,
                        first,
                        firstSlot,
                        ref nextPendingIndex,
                        ref rasterizedCount,
                        startTimestamp,
                        ticksToMilliseconds,
                        dpi))
                {
                    HasPendingWork = false;
                    return false;
                }
            }
        }
        finally
        {
            batch.Clear();
        }

        HasPendingWork = nextPendingIndex < pending.Count;
        return true;
    }

    /// <summary>
    /// Draws a cached text command from the GPU atlas.
    /// Returns <see langword="true"/> if handled (either blitted from the atlas or intentionally deferred
    /// for next frame's budget); returns <see langword="false"/> if the caller should fall back to direct text rendering.
    /// </summary>
    public bool TryDraw(ID2D1DeviceContext* context, in RenderCommand command, uint dpi)
    {
        if (dpi == 0)
        {
            dpi = 96;
        }

        if (currentDpi != dpi || !TryBuildKey(in command, dpi, out GlyphAtlasKey key))
        {
            return false;
        }

        if (!slots.TryGetValue(key, out GlyphAtlasSlot slot))
        {
            // When still working through the per-frame budget, skip this cell for 1-2 frames
            // instead of falling back to synchronous COLRv1 rasterization on the UI thread.
            return HasPendingWork;
        }

        if (slot.PageIndex < 0 || slot.PageIndex >= pageBitmaps.Count)
        {
            return false;
        }

        nint bitmapHandle = pageBitmaps[slot.PageIndex];
        if (bitmapHandle == 0)
        {
            return false;
        }

        float scale = 96f / dpi;
        float srcLeft = slot.X * scale;
        float srcTop = slot.Y * scale;
        var source = new D2D_RECT_F
        {
            left = srcLeft,
            top = srcTop,
            right = srcLeft + command.Bounds.Width,
            bottom = srcTop + command.Bounds.Height
        };
        var destination = new D2D_RECT_F
        {
            left = command.Bounds.X,
            top = command.Bounds.Y,
            right = command.Bounds.Right,
            bottom = command.Bounds.Bottom
        };

        context->DrawBitmap(
            (ID2D1Bitmap*)bitmapHandle,
            &destination,
            1f,
            D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR,
            &source,
            null);
        return true;
    }

    public void Clear()
    {
        for (int i = 0; i < pageBitmaps.Count; i++)
        {
            WindowsComOwner.Release(pageBitmaps[i]);
        }

        pageBitmaps.Clear();
        slots.Clear();
        packer.Clear();
        pending.Clear();
        pendingSet.Clear();
        batch.Clear();
        HasPendingWork = false;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Clear();
    }

    private bool RasterizePageSlice(
        int pageIndex,
        PendingGlyph firstItem,
        GlyphAtlasSlot firstSlot,
        ref int nextPendingIndex,
        ref int rasterizedCount,
        long startTimestamp,
        double ticksToMilliseconds,
        uint dpi)
    {
        bool newlyCreated = false;
        while (pageBitmaps.Count <= pageIndex)
        {
            ID2D1Bitmap1* created = CreatePageBitmap(dpi);
            pageBitmaps.Add((nint)created);
            if (pageBitmaps.Count - 1 == pageIndex)
            {
                newlyCreated = true;
            }
        }

        ID2D1Bitmap1* pageBitmap = (ID2D1Bitmap1*)pageBitmaps[pageIndex];
        ID2D1DeviceContext* context = devices.Context;
        bool drawing = false;
        bool deviceLost = false;
        float scale = 96f / dpi;
        batch.Clear();

        try
        {
            context->SetTarget((ID2D1Image*)pageBitmap);
            context->SetDpi(dpi, dpi);
            var identity = new D2D_MATRIX_3X2_F { m11 = 1f, m22 = 1f };
            context->BeginDraw();
            drawing = true;
            context->SetTransform(&identity);

            if (newlyCreated)
            {
                var transparent = new D2D1_COLOR_F { r = 0, g = 0, b = 0, a = 0 };
                context->Clear(&transparent);
            }

            PendingGlyph currentItem = firstItem;
            GlyphAtlasSlot currentSlot = firstSlot;
            nextPendingIndex++;

            while (true)
            {
                DrawSlot(context, currentItem, currentSlot, scale);
                batch.Add(new BatchedGlyph(currentItem.Key, currentSlot, currentItem.WidthDips, currentItem.HeightDips));
                rasterizedCount++;

                if (nextPendingIndex >= pending.Count)
                {
                    break;
                }

                double elapsedMs = (Stopwatch.GetTimestamp() - startTimestamp) * ticksToMilliseconds;
                if (rasterizedCount >= MaxRasterizationsPerFrame || elapsedMs >= FrameBudgetMilliseconds)
                {
                    break;
                }

                PendingGlyph candidate = pending[nextPendingIndex];
                if (!packer.TryAllocateOnPage(pageIndex, candidate.Key.PixelWidth, candidate.Key.PixelHeight, out GlyphAtlasSlot nextSlot))
                {
                    // Page is full for this item; finish this page's BeginDraw and let the outer loop open the next page.
                    break;
                }

                currentItem = candidate;
                currentSlot = nextSlot;
                nextPendingIndex++;
            }
        }
        catch (COMException exception) when (WindowsGraphicsDevice.IsDeviceLost(exception.HResult))
        {
            deviceLost = true;
        }
        finally
        {
            try
            {
                if (drawing)
                {
                    HRESULT endResult = context->EndDraw(null, null);
                    if (WindowsGraphicsDevice.IsDeviceLost(endResult.Value))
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
                context->SetTarget(null);
            }
        }

        if (deviceLost)
        {
            return false;
        }

        for (int i = 0; i < batch.Count; i++)
        {
            slots[batch[i].Key] = batch[i].Slot;
        }

        return true;
    }

    private void DrawSlot(ID2D1DeviceContext* context, PendingGlyph item, GlyphAtlasSlot slot, float scale)
    {
        float dipX = slot.X * scale;
        float dipY = slot.Y * scale;
        var clipRect = new D2D_RECT_F
        {
            left = dipX,
            top = dipY,
            right = dipX + slot.Width * scale,
            bottom = dipY + slot.Height * scale
        };

        context->PushAxisAlignedClip(&clipRect, D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
        try
        {
            text.DrawInBox(
                context,
                devices.SolidBrush,
                item.Key.Text,
                item.Key.Style,
                dipX,
                dipY,
                item.WidthDips,
                item.HeightDips,
                item.Key.Wrap,
                item.Key.Color,
                warnOnUncachedColorFont: false);
        }
        finally
        {
            context->PopAxisAlignedClip();
        }
    }

    private ID2D1Bitmap1* CreatePageBitmap(uint dpi)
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

        ID2D1Bitmap1* bitmap = null;
        devices.Context->CreateBitmap(
            new D2D_SIZE_U { width = PageSize, height = PageSize },
            null,
            0,
            &properties,
            &bitmap);
        return bitmap;
    }

    private static bool TryBuildKey(in RenderCommand command, uint dpi, out GlyphAtlasKey key)
    {
        if (command.Payload is not string content || content.Length == 0 || command.TextStyle is not { } style)
        {
            key = default;
            return false;
        }

        float width = command.Bounds.Width;
        float height = command.Bounds.Height;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
        {
            key = default;
            return false;
        }

        int pixelWidth = Math.Max(1, (int)MathF.Ceiling(width * dpi / 96f));
        int pixelHeight = Math.Max(1, (int)MathF.Ceiling(height * dpi / 96f));
        if (pixelWidth > MaxCachedDimensionPixels || pixelHeight > MaxCachedDimensionPixels)
        {
            key = default;
            return false;
        }

        key = new GlyphAtlasKey(
            content,
            style,
            pixelWidth,
            pixelHeight,
            command.Wrap,
            command.PrimaryColor);
        return true;
    }
}
