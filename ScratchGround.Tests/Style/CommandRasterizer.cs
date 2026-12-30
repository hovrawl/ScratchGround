using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>
/// A small software renderer for test pictures: draws a frame's commands into a picture with the style painter, so
/// a headless test can show what the hosts would draw. Images are sampled bilinearly; paths use the polygon field.
/// Text is not drawn. It is a stand-in for checking layout and composition by eye, not a reference for the hosts.
/// </summary>
internal static class CommandRasterizer
{
    public static PixelImage Render(IReadOnlyList<DrawCommand> commands, float width, float height, float scale,
        DrawColor background)
    {
        int w = (int)MathF.Ceiling(width * scale), h = (int)MathF.Ceiling(height * scale);
        var buffer = new PaintBuffer(w, h);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                buffer.Blend(x, y, background, 1);
            }
        }

        var clips = new Stack<(int X0, int Y0, int X1, int Y1)>();
        clips.Push((0, 0, w, h));
        foreach (DrawCommand command in commands)
        {
            switch (command)
            {
                case PushClipCommand push:
                {
                    var c = clips.Peek();
                    var r = Pixels(push.Bounds, scale);
                    clips.Push((Math.Max(c.X0, r.X0), Math.Max(c.Y0, r.Y0), Math.Min(c.X1, r.X1), Math.Min(c.Y1, r.Y1)));
                    break;
                }

                case PopClipCommand:
                    clips.Pop();
                    break;
                case ImageCommand image:
                    DrawImage(buffer, image, scale, clips.Peek());
                    break;
                case RoundedRectangleCommand rect:
                    DrawField(buffer, new ShapeField(new StyleShape(StyleShapeKind.RoundedBox, rect.Radius * scale),
                        rect.Bounds.X * scale, rect.Bounds.Y * scale, rect.Bounds.Width * scale, rect.Bounds.Height * scale),
                        Grow(rect.Bounds, 1), scale, clips.Peek(), rect.Color, null, 0);
                    break;
                case RoundedBorderCommand border:
                    var field = new ShapeField(new StyleShape(StyleShapeKind.RoundedBox, border.Radius * scale),
                        border.Bounds.X * scale, border.Bounds.Y * scale, border.Bounds.Width * scale, border.Bounds.Height * scale);
                    Draw(buffer, Grow(border.Bounds, 1), scale, clips.Peek(),
                        (x, y) => (border.Color, Coverage.Band(field.Distance(x, y), 0, -border.Width * scale)));
                    break;
                case PathCommand path:
                {
                    PolygonField polygon = PolygonField.FromFigures(path.Figures, 0, 0, scale);
                    DrawRect bounds = Bounds(path.Figures, path.StrokeWidth / 2 + 1);
                    DrawField(buffer, polygon, bounds, scale, clips.Peek(), path.Fill, path.Stroke, path.StrokeWidth * scale);
                    break;
                }

                case EllipseCommand ellipse:
                    DrawField(buffer, new ShapeField(new StyleShape(StyleShapeKind.Circle), ellipse.Bounds.X * scale,
                        ellipse.Bounds.Y * scale, ellipse.Bounds.Width * scale, ellipse.Bounds.Height * scale),
                        Grow(ellipse.Bounds, ellipse.StrokeWidth + 1), scale, clips.Peek(), ellipse.Fill, ellipse.Stroke,
                        ellipse.StrokeWidth * scale);
                    break;
            }
        }

        return buffer.ToPixelImage();
    }

    private static void DrawField(PaintBuffer buffer, DistanceField field, DrawRect bounds, float scale,
        (int X0, int Y0, int X1, int Y1) clip, DrawColor? fill, DrawColor? stroke, float strokeWidth)
    {
        if (fill is { } f)
        {
            Draw(buffer, bounds, scale, clip, (x, y) => (f, Coverage.Edge(field.Distance(x, y))));
        }

        if (stroke is { } s && strokeWidth > 0)
        {
            Draw(buffer, bounds, scale, clip, (x, y) => (s, Coverage.Band(field.Distance(x, y), strokeWidth / 2, -strokeWidth / 2)));
        }
    }

    private static void Draw(PaintBuffer buffer, DrawRect bounds, float scale, (int X0, int Y0, int X1, int Y1) clip,
        Func<float, float, (DrawColor Color, float Coverage)> shade)
    {
        var r = Pixels(bounds, scale);
        for (int y = Math.Max(r.Y0, clip.Y0); y < Math.Min(r.Y1, clip.Y1); y++)
        {
            for (int x = Math.Max(r.X0, clip.X0); x < Math.Min(r.X1, clip.X1); x++)
            {
                (DrawColor color, float coverage) = shade(x + 0.5f, y + 0.5f);
                buffer.Blend(x, y, color, coverage);
            }
        }
    }

    private static void DrawImage(PaintBuffer buffer, ImageCommand command, float scale, (int X0, int Y0, int X1, int Y1) clip)
    {
        PixelImage image = command.Image;
        ReadOnlySpan<byte> px = image.Pixels;
        float dx = command.Bounds.X * scale, dy = command.Bounds.Y * scale;
        float dw = command.Bounds.Width * scale, dh = command.Bounds.Height * scale;
        var r = Pixels(command.Bounds, scale);
        for (int y = Math.Max(r.Y0, clip.Y0); y < Math.Min(r.Y1, clip.Y1); y++)
        {
            for (int x = Math.Max(r.X0, clip.X0); x < Math.Min(r.X1, clip.X1); x++)
            {
                // Which part of the pixel the image covers (its edges may fall inside a pixel).
                float cover = Overlap(x, dx, dx + dw) * Overlap(y, dy, dy + dh);
                if (cover <= 0)
                {
                    continue;
                }

                float u = (x + 0.5f - dx) / dw * image.Width - 0.5f, v = (y + 0.5f - dy) / dh * image.Height - 0.5f;
                int x0 = (int)MathF.Floor(u), y0 = (int)MathF.Floor(v);
                float fx = u - x0, fy = v - y0;
                Span<float> sum = stackalloc float[4];
                for (int j = 0; j < 2; j++)
                {
                    for (int i = 0; i < 2; i++)
                    {
                        float weight = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy);
                        int sx = Math.Clamp(x0 + i, 0, image.Width - 1), sy = Math.Clamp(y0 + j, 0, image.Height - 1);
                        int s = (sy * image.Width + sx) * 4;
                        for (int c = 0; c < 4; c++)
                        {
                            sum[c] += px[s + c] / 255f * weight;
                        }
                    }
                }

                float a = sum[3];
                if (a > 0)
                {
                    buffer.Blend(x, y, new DrawColor(sum[2] / a, sum[1] / a, sum[0] / a, a), cover);
                }
            }
        }
    }

    private static float Overlap(int pixel, float from, float to) => Math.Clamp(MathF.Min(pixel + 1, to) - MathF.Max(pixel, from), 0, 1);

    private static (int X0, int Y0, int X1, int Y1) Pixels(DrawRect rect, float scale) =>
        ((int)MathF.Floor(rect.X * scale), (int)MathF.Floor(rect.Y * scale),
            (int)MathF.Ceiling(rect.Right * scale), (int)MathF.Ceiling(rect.Bottom * scale));

    private static DrawRect Grow(DrawRect rect, float by) =>
        new(rect.X - by, rect.Y - by, rect.Width + 2 * by, rect.Height + 2 * by);

    private static DrawRect Bounds(IReadOnlyList<PathFigure> figures, float grow)
    {
        float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
        foreach (PathFigure figure in figures)
        {
            foreach (DrawPoint p in PolygonField.Flatten(figure))
            {
                x0 = MathF.Min(x0, p.X);
                y0 = MathF.Min(y0, p.Y);
                x1 = MathF.Max(x1, p.X);
                y1 = MathF.Max(y1, p.Y);
            }
        }

        return new DrawRect(x0 - grow, y0 - grow, x1 - x0 + 2 * grow, y1 - y0 + 2 * grow);
    }
}
