using System.Runtime.InteropServices;
using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Dxgi.Common;

namespace ScratchGround;

internal sealed unsafe class WindowsCommandRenderer(WindowsGraphicsDevice devices, WindowsTextService text) : IDisposable
{
    private const int MaxCachedBitmaps = 64;
    private const int MaxCachedSharedTextures = 16;

    private sealed class CachedBitmapEntry(object key, nint bitmap, int width, int height, ulong version)
    {
        public object Key { get; } = key;
        public nint Bitmap { get; set; } = bitmap;
        public int Width { get; set; } = width;
        public int Height { get; set; } = height;
        public ulong Version { get; set; } = version;
    }

    private readonly record struct SharedTextureCacheKey(object Surface, ulong TextureId);

    private sealed class CachedSharedTextureEntry(
        SharedTextureCacheKey key,
        nint bitmap,
        int textureWidth,
        int textureHeight)
    {
        public SharedTextureCacheKey Key { get; } = key;
        public nint Bitmap { get; } = bitmap;
        public int TextureWidth { get; } = textureWidth;
        public int TextureHeight { get; } = textureHeight;
    }

    private readonly Dictionary<object, LinkedListNode<CachedBitmapEntry>> bitmapCache =
        new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<CachedBitmapEntry> bitmapLru = new();
    private readonly Dictionary<SharedTextureCacheKey, LinkedListNode<CachedSharedTextureEntry>> sharedTextureCache = [];
    private readonly LinkedList<CachedSharedTextureEntry> sharedTextureLru = new();
    private readonly RenderCommandBuffer commandBuffer = new();
    private readonly WindowsGlyphAtlas glyphAtlas = new(devices, text);
    private bool disposed;

    public bool HasPendingAtlasWork => glyphAtlas.HasPendingWork;

    public bool PrepareEncoded(ReadOnlySpan<RenderCommand> commands, uint dpi) =>
        glyphAtlas.Prepare(commands, dpi);

    public bool PrepareFrame(IReadOnlyList<DrawCommand> commands, uint dpi)
    {
        commandBuffer.Encode(commands);
        return glyphAtlas.Prepare(commandBuffer.Commands, dpi);
    }

    public void DrawPrepared(ID2D1DeviceContext* context, uint dpi) =>
        Draw(commandBuffer.Commands, context, dpi);

    public void Draw(IReadOnlyList<DrawCommand> commands, ID2D1DeviceContext* context)
    {
        commandBuffer.Encode(commands);
        Draw(commandBuffer.Commands, context);
    }

    public void Draw(ReadOnlySpan<RenderCommand> commands, ID2D1DeviceContext* context, uint dpi = 96)
    {
        int clipDepth = 0;
        try
        {
            for (int index = 0; index < commands.Length; index++)
            {
                ref readonly RenderCommand command = ref commands[index];
                switch (command.Kind)
                {
                    case RenderCommandKind.RoundedRectangle:
                        devices.FillRoundedRectangle(context, command.Bounds, command.Scalar1,
                            NativeColor(command.PrimaryColor));
                        break;

                    case RenderCommandKind.RoundedBorder:
                        if (InsideBorderGeometry.Create(command.Bounds, command.Scalar1, command.Scalar2)
                            is { } geometry)
                        {
                            devices.FillRoundedBorder(context, geometry, NativeColor(command.PrimaryColor));
                        }

                        break;

                    case RenderCommandKind.LineSegment:
                        devices.DrawLine(context, command.Bounds.X, command.Bounds.Y,
                            command.Bounds.Width, command.Bounds.Height,
                            command.Scalar1, NativeColor(command.PrimaryColor));
                        break;

                    case RenderCommandKind.Ellipse:
                        devices.DrawEllipse(context, command.Bounds,
                            command.HasPrimary ? NativeColor(command.PrimaryColor) : null,
                            command.HasSecondary ? NativeColor(command.SecondaryColor) : null,
                            command.Scalar1);
                        break;

                    case RenderCommandKind.Path:
                        devices.DrawPath(context, (PathCommand)command.Payload!,
                            command.HasPrimary ? NativeColor(command.PrimaryColor) : null,
                            command.HasSecondary ? NativeColor(command.SecondaryColor) : null);
                        break;

                    case RenderCommandKind.PushClip:
                        var nativeClip = new D2D_RECT_F
                        {
                            left = command.Bounds.X,
                            top = command.Bounds.Y,
                            right = command.Bounds.Right,
                            bottom = command.Bounds.Bottom
                        };
                        context->PushAxisAlignedClip(&nativeClip,
                            D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_ALIASED);
                        clipDepth++;
                        break;

                    case RenderCommandKind.PopClip:
                        context->PopAxisAlignedClip();
                        clipDepth--;
                        break;

                    case RenderCommandKind.Image:
                        DrawImage(context, command.Bounds, (PixelImage)command.Payload!);
                        break;

                    case RenderCommandKind.SharedTexture:
                        DrawSharedTexture(context, command.Bounds, (SharedTextureFrame)command.Payload!);
                        break;

                    case RenderCommandKind.TextBox:
                        // A box with no room (a label shrunk to nothing, or hand-built bounds that went non-finite)
                        // has nothing to draw; DirectWrite would reject its size.
                        if (!HasRoom(command.Bounds))
                        {
                            break;
                        }

                        if (!WindowsGlyphAtlas.ShouldCache(in command) || !glyphAtlas.TryDraw(context, in command, dpi))
                        {
                            text.DrawInBox(context, devices.SolidBrush, (string)command.Payload!,
                                command.TextStyle!.Value, command.Bounds.X, command.Bounds.Y,
                                command.Bounds.Width, command.Bounds.Height, command.Wrap,
                                command.PrimaryColor, command.TextRuns, brushPool: devices);
                        }

                        break;

                    case RenderCommandKind.TextEditor:
                        var snapshot = (TextEditorSnapshot)command.Payload!;
                        TextEditorAppearance appearance = snapshot.Appearance;
                        devices.FillRoundedRectangle(context, command.Bounds, appearance.CornerRadius,
                            NativeColor(appearance.BackgroundColor));
                        DrawRect borderBounds = command.Bounds;
                        DrawColor borderColor = snapshot.Focused
                            ? appearance.FocusBorderColor
                            : appearance.BorderColor;
                        if (InsideBorderGeometry.Create(borderBounds, appearance.CornerRadius, appearance.BorderWidth)
                            is { } editorBorder)
                        {
                            devices.FillRoundedBorder(context, editorBorder, NativeColor(borderColor));
                        }

                        text.DrawEditor(context, devices.SolidBrush, command.Bounds, snapshot);
                        break;

                    default:
                        throw new NotSupportedException("Unsupported drawing command.");
                }
            }
        }
        finally
        {
            while (clipDepth > 0)
            {
                context->PopAxisAlignedClip();
                clipDepth--;
            }
        }
    }

    private void DrawImage(ID2D1DeviceContext* context, DrawRect bounds, PixelImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Image bounds must be finite and non-negative.");
        }

        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        ID2D1Bitmap1* bitmap = GetOrCreateBitmap(context, image);
        var destination = new D2D_RECT_F
        {
            left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom
        };
        context->DrawBitmap((ID2D1Bitmap*)bitmap, &destination, 1,
            D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, null, null);
    }

    private void DrawSharedTexture(ID2D1DeviceContext* context, DrawRect bounds, SharedTextureFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), "Shared texture bounds must be finite and non-negative.");
        }

        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

        CachedSharedTextureEntry? entry = GetOrCreateSharedTextureBitmap(context, frame);
        if (entry is null || entry.Bitmap == 0)
        {
            return;
        }

        float srcWidth = Math.Min(frame.Width, entry.TextureWidth);
        float srcHeight = Math.Min(frame.Height, entry.TextureHeight);
        if (srcWidth <= 0 || srcHeight <= 0)
        {
            return;
        }

        var destination = new D2D_RECT_F
        {
            left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom
        };
        var source = new D2D_RECT_F
        {
            left = 0, top = 0, right = srcWidth, bottom = srcHeight
        };
        context->DrawBitmap((ID2D1Bitmap*)entry.Bitmap, &destination, 1,
            D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR, &source, null);
    }

    private CachedSharedTextureEntry? GetOrCreateSharedTextureBitmap(ID2D1DeviceContext* context, SharedTextureFrame frame)
    {
        if (frame.TextureId != 0)
        {
            var key = new SharedTextureCacheKey(frame.Owner, frame.TextureId);
            if (sharedTextureCache.TryGetValue(key, out LinkedListNode<CachedSharedTextureEntry>? existing))
            {
                sharedTextureLru.Remove(existing);
                sharedTextureLru.AddFirst(existing);
                return existing.Value;
            }
        }

        nint sharedHandle = frame.Owner.SharedHandle;
        if (sharedHandle == 0)
        {
            return null;
        }

        if (!devices.TryCreateBitmapFromSharedHandle(
                context,
                sharedHandle,
                frame.Format,
                out ID2D1Bitmap1* bitmap,
                out int textureWidth,
                out int textureHeight,
                out int hresult))
        {
            if (WindowsGraphicsDevice.IsDeviceLost(hresult))
            {
                throw new COMException("Graphics device lost while opening shared texture.", hresult);
            }

            frame.Owner.RecordOpenFailure(hresult);
            return null;
        }

        var cacheKey = new SharedTextureCacheKey(frame.Owner, frame.TextureId != 0 ? frame.TextureId : frame.Version);
        var created = new CachedSharedTextureEntry(cacheKey, (nint)bitmap, textureWidth, textureHeight);
        var node = new LinkedListNode<CachedSharedTextureEntry>(created);
        sharedTextureLru.AddFirst(node);
        sharedTextureCache[cacheKey] = node;

        while (sharedTextureLru.Count > MaxCachedSharedTextures && sharedTextureLru.Last is { } oldest)
        {
            sharedTextureLru.RemoveLast();
            sharedTextureCache.Remove(oldest.Value.Key);
            WindowsComOwner.Release(oldest.Value.Bitmap);
        }

        return created;
    }

    private ID2D1Bitmap1* GetOrCreateBitmap(ID2D1DeviceContext* context, PixelImage image)
    {
        object cacheKey = image.CacheKey;
        if (bitmapCache.TryGetValue(cacheKey, out LinkedListNode<CachedBitmapEntry>? existing))
        {
            bitmapLru.Remove(existing);
            bitmapLru.AddFirst(existing);
            CachedBitmapEntry entry = existing.Value;

            if (entry.Version == image.Version && entry.Width == image.Width && entry.Height == image.Height)
            {
                return (ID2D1Bitmap1*)entry.Bitmap;
            }

            if (entry.Width == image.Width && entry.Height == image.Height)
            {
                var existingBitmap = (ID2D1Bitmap1*)entry.Bitmap;
                fixed (byte* pixels = image.Pixels)
                {
                    existingBitmap->CopyFromMemory(null, pixels, (uint)image.Stride);
                }

                entry.Version = image.Version;
                return existingBitmap;
            }

            WindowsComOwner.Release(entry.Bitmap);
            ID2D1Bitmap1* resizedBitmap = CreateNativeBitmap(context, image);
            entry.Bitmap = (nint)resizedBitmap;
            entry.Width = image.Width;
            entry.Height = image.Height;
            entry.Version = image.Version;
            return resizedBitmap;
        }

        ID2D1Bitmap1* bitmap = CreateNativeBitmap(context, image);
        var node = new LinkedListNode<CachedBitmapEntry>(
            new CachedBitmapEntry(cacheKey, (nint)bitmap, image.Width, image.Height, image.Version));
        bitmapLru.AddFirst(node);
        bitmapCache[cacheKey] = node;

        while (bitmapLru.Count > MaxCachedBitmaps && bitmapLru.Last is { } oldest)
        {
            bitmapLru.RemoveLast();
            bitmapCache.Remove(oldest.Value.Key);
            WindowsComOwner.Release(oldest.Value.Bitmap);
        }

        return bitmap;
    }

    private static ID2D1Bitmap1* CreateNativeBitmap(ID2D1DeviceContext* context, PixelImage image)
    {
        var properties = new D2D1_BITMAP_PROPERTIES1
        {
            pixelFormat = new D2D1_PIXEL_FORMAT
            {
                format = DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
                alphaMode = D2D1_ALPHA_MODE.D2D1_ALPHA_MODE_PREMULTIPLIED
            },
            dpiX = 96,
            dpiY = 96
        };

        ID2D1Bitmap1* bitmap = null;
        fixed (byte* pixels = image.Pixels)
        {
            context->CreateBitmap(new D2D_SIZE_U { width = (uint)image.Width, height = (uint)image.Height },
                pixels, (uint)image.Stride, &properties, &bitmap);
        }

        return bitmap;
    }

    public void TrimCaches()
    {
        if (disposed)
        {
            return;
        }

        foreach (CachedBitmapEntry entry in bitmapLru)
        {
            WindowsComOwner.Release(entry.Bitmap);
        }

        bitmapLru.Clear();
        bitmapCache.Clear();

        foreach (CachedSharedTextureEntry entry in sharedTextureLru)
        {
            WindowsComOwner.Release(entry.Bitmap);
        }

        sharedTextureLru.Clear();
        sharedTextureCache.Clear();
        commandBuffer.Clear();
        glyphAtlas.Clear();
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        foreach (CachedBitmapEntry entry in bitmapLru)
        {
            WindowsComOwner.Release(entry.Bitmap);
        }

        bitmapLru.Clear();
        bitmapCache.Clear();

        foreach (CachedSharedTextureEntry entry in sharedTextureLru)
        {
            WindowsComOwner.Release(entry.Bitmap);
        }

        sharedTextureLru.Clear();
        sharedTextureCache.Clear();
        glyphAtlas.Dispose();
    }

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };

    private static bool HasRoom(DrawRect bounds) =>
        float.IsFinite(bounds.X) && float.IsFinite(bounds.Y) &&
        float.IsFinite(bounds.Width) && float.IsFinite(bounds.Height) &&
        bounds.Width > 0 && bounds.Height > 0;
}
