using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.Graphics.Dxgi.Common;

namespace ScratchGround;

internal sealed unsafe class WindowsCommandRenderer(WindowsGraphicsDevice devices, WindowsTextService text)
{
    public void Draw(IReadOnlyList<DrawCommand> commands, ID2D1DeviceContext context)
    {
        DrawingClipScope.Validate(commands);
        int clipDepth = 0;
        try
        {
            foreach (DrawCommand command in commands)
            {
                switch (command)
                {
                    case RoundedRectangleCommand rounded:
                        devices.FillRoundedRectangle(context, rounded.Bounds, rounded.Radius, NativeColor(rounded.Color));
                        break;

                    case RoundedBorderCommand border:
                        if (InsideBorderGeometry.Create(border.Bounds, border.Radius, border.Width) is { } geometry)
                        {
                            devices.FillRoundedBorder(context, geometry, NativeColor(border.Color));
                        }

                        break;

                    case LineSegmentCommand line:
                        devices.DrawLine(context, line.StartX, line.StartY, line.EndX, line.EndY,
                            line.Width, NativeColor(line.Color));
                        break;

                    case EllipseCommand ellipse:
                        devices.DrawEllipse(context, ellipse.Bounds,
                            ellipse.Fill is { } eFill ? NativeColor(eFill) : null,
                            ellipse.Stroke is { } eStroke ? NativeColor(eStroke) : null,
                            ellipse.StrokeWidth);
                        break;

                    case PathCommand path:
                        devices.DrawPath(context, path,
                            path.Fill is { } pFill ? NativeColor(pFill) : null,
                            path.Stroke is { } pStroke ? NativeColor(pStroke) : null);
                        break;

                    case PushClipCommand clip:
                        var nativeClip = new D2D_RECT_F
                        {
                            left = clip.Bounds.X,
                            top = clip.Bounds.Y,
                            right = clip.Bounds.Right,
                            bottom = clip.Bounds.Bottom
                        };
                        context.PushAxisAlignedClip(&nativeClip,
                            D2D1_ANTIALIAS_MODE.D2D1_ANTIALIAS_MODE_PER_PRIMITIVE);
                        clipDepth++;
                        break;

                    case PopClipCommand:
                        context.PopAxisAlignedClip();
                        clipDepth--;
                        break;

                    case ImageCommand image:
                        DrawImage(context, image);
                        break;

                    case TextBoxCommand label:
                        text.DrawInBox(context, label.Text, label.Style,
                            label.Bounds.X, label.Bounds.Y, label.Bounds.Width, label.Bounds.Height,
                            label.Wrap, label.Color);
                        break;

                    case TextEditorCommand editor:
                        TextEditorAppearance appearance = editor.Snapshot.Appearance;
                        devices.FillRoundedRectangle(context, editor.Bounds, appearance.CornerRadius,
                            NativeColor(appearance.BackgroundColor));
                        DrawRect borderBounds = editor.Bounds;
                        DrawColor borderColor = editor.Snapshot.Focused
                            ? appearance.FocusBorderColor
                            : appearance.BorderColor;
                        if (InsideBorderGeometry.Create(borderBounds, appearance.CornerRadius, appearance.BorderWidth)
                            is { } editorBorder)
                        {
                            devices.FillRoundedBorder(context, editorBorder, NativeColor(borderColor));
                        }

                        text.DrawEditor(context, editor.Bounds, editor.Snapshot);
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
                context.PopAxisAlignedClip();
                clipDepth--;
            }
        }
    }

    private static void DrawImage(ID2D1DeviceContext context, ImageCommand command)
    {
        ArgumentNullException.ThrowIfNull(command.Image);
        DrawRect bounds = command.Bounds;
        if (!float.IsFinite(bounds.X) || !float.IsFinite(bounds.Y) ||
            !float.IsFinite(bounds.Width) || !float.IsFinite(bounds.Height) ||
            bounds.Width < 0 || bounds.Height < 0 ||
            !float.IsFinite(bounds.Right) || !float.IsFinite(bounds.Bottom))
        {
            throw new ArgumentOutOfRangeException(nameof(command), "Image bounds must be finite and non-negative.");
        }

        if (bounds.Width == 0 || bounds.Height == 0)
        {
            return;
        }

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
        using var owner = new WindowsComOwner();
        fixed (byte* pixels = command.Image.Pixels)
        {
            context.CreateBitmap(new D2D_SIZE_U { width = (uint)command.Image.Width, height = (uint)command.Image.Height },
                pixels, (uint)command.Image.Stride, in properties, out ID2D1Bitmap1 bitmap);
            owner.Add(bitmap);
            var destination = new D2D_RECT_F
            {
                left = bounds.X, top = bounds.Y, right = bounds.Right, bottom = bounds.Bottom
            };
            context.DrawBitmap(bitmap, &destination, 1, D2D1_INTERPOLATION_MODE.D2D1_INTERPOLATION_MODE_LINEAR,
                null, null);
        }
    }

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };
}