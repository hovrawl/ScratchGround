using Windows.Win32.Graphics.Direct2D.Common;

namespace ScratchGround;

/// <summary>
/// Replays the small drawing vocabulary through the existing backend. Coordinates stay in logical units;
/// the current draw callback's target, DPI, transform, and dirty clip still belong to GraphicsDevices.
/// Borrows the devices and text service; does not own or dispose them.
/// </summary>
internal sealed class D2DDrawingRenderer(GraphicsDevices devices, TextService text)
{
    /// <summary>Call only from a surface draw callback, in command order (back to front).</summary>
    public void Draw(IReadOnlyList<DrawCommand> commands)
    {
        foreach (DrawCommand command in commands)
        {
            switch (command)
            {
                case RoundedRectangleCommand rounded:
                    devices.FillRoundedRectangle(
                        rounded.Bounds.X, rounded.Bounds.Y, rounded.Bounds.Right, rounded.Bounds.Bottom,
                        rounded.Radius, NativeColor(rounded.Color));
                    break;

                case RoundedBorderCommand border:
                    if (BorderGeometry.Create(border.Bounds, border.Radius, border.Width) is { } geometry)
                    {
                        devices.FillRoundedBorder(geometry, NativeColor(border.Color));
                    }
                    break;

                case TextBoxCommand label:
                    // The existing text service owns measuring, layouts, ellipsis/wrapping, clipping,
                    // Unicode shaping, and pixel alignment; a command does not implement a second text path.
                    text.DrawInBox(label.Text, label.Style,
                        label.Bounds.X, label.Bounds.Y, label.Bounds.Width, label.Bounds.Height,
                        label.Wrap, NativeColor(label.Color));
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
