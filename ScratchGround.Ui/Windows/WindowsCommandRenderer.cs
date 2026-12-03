using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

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

    private static D2D1_COLOR_F NativeColor(DrawColor color) => new()
    {
        r = color.R,
        g = color.G,
        b = color.B,
        a = color.A
    };
}