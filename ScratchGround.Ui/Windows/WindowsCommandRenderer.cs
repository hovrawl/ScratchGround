using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Dxgi.Common;

namespace ScratchGround;

internal sealed unsafe class WindowsCommandRenderer(WindowsGraphicsDevice devices, WindowsTextService text) : IDisposable
{
    private const int MaxCachedBitmaps = 64;

    private sealed class CachedBitmapEntry(object key, nint bitmap, int width, int height, ulong version)
    {
        public object Key { get; } = key;
        public nint Bitmap { get; set; } = bitmap;
        public int Width { get; set; } = width;
        public int Height { get; set; } = height;
        public ulong Version { get; set; } = version;
    }

    private readonly Dictionary<object, LinkedListNode<CachedBitmapEntry>> bitmapCache =
        new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<CachedBitmapEntry> bitmapLru = new();
    private readonly RenderCommandBuffer commandBuffer = new();
    private bool disposed;

    public void Draw(IReadOnlyList<DrawCommand> commands, ID2D1DeviceContext* context)
    {
        commandBuffer.Encode(commands);
        Draw(commandBuffer.Commands, context);
    }

    public void Draw(ReadOnlySpan<RenderCommand> commands, ID2D1DeviceContext* context)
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
                            D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
                        clipDepth++;
                        break;

                    case RenderCommandKind.PopClip:
                        context->PopAxisAlignedClip();
                        clipDepth--;
                        break;

                    case RenderCommandKind.Image:
                        DrawImage(context, command.Bounds, (PixelImage)command.Payload!);
                        break;

                    case RenderCommandKind.TextBox:
                        text.DrawInBox(context, devices.SolidBrush, (string)command.Payload!, command.TextStyle!.Value,
                            command.Bounds.X, command.Bounds.Y, command.Bounds.Width, command.Bounds.Height,
                            command.Wrap, command.PrimaryColor);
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
    }

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };
}