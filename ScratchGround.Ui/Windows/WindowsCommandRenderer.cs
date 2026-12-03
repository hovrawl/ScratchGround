using Windows.Win32.Graphics.Direct2D;
using Windows.Win32.Graphics.Direct2D.Common;

namespace ScratchGround;

internal sealed class WindowsCommandRenderer(WindowsGraphicsDevice devices, WindowsTextService text)
{
    public void Draw(IReadOnlyList<DrawCommand> commands, ID2D1DeviceContext context)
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

                case TextBoxCommand label:
                    text.DrawInBox(context, label.Text, label.Style,
                        label.Bounds.X, label.Bounds.Y, label.Bounds.Width, label.Bounds.Height,
                        label.Wrap, label.Color);
                    break;

                default:
                    throw new NotSupportedException("Unsupported drawing command.");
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