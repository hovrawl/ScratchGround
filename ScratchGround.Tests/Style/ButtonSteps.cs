using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>
/// The six steps of a painted button, each adding one rule on the distance field: the field itself, a crisp edge, an
/// outline, gradient with rim and gloss, halftone dots, a soft shadow. Each step is a 160 by 72 pixel picture.
/// </summary>
internal static class ButtonSteps
{
    public const int Count = 6;
    public const int Width = 160;
    public const int Height = 72;

    private static readonly DrawColor Outline = Hex(0x1B2340);
    private static readonly DrawColor Light = Hex(0x9BE36A);
    private static readonly DrawColor Base = Hex(0x3FA34D);
    private static readonly DrawColor Flat = Hex(0x55B85A);
    private static readonly DrawColor Shadow = new(0, 0, 0, 0.4f);

    private const float OutlineWidth = 3;
    private const float BoxX = 14, BoxY = 10, BoxW = 132, BoxH = 46;

    public static readonly string[] Names = ["field", "edge", "outline", "gradient, rim, gloss", "halftone", "shadow"];

    public static void Paint(PaintBuffer buffer, int step)
    {
        var button = new ShapeField(new StyleShape(StyleShapeKind.Pill), BoxX, BoxY, BoxW, BoxH);
        if (step == 0)
        {
            PaintField(buffer, button);
            return;
        }

        if (step >= 5)
        {
            PaintLayers.Shadow(buffer, button, 0, 4, 3, Shadow);
        }

        if (step == 1)
        {
            PaintLayers.Fill(buffer, button, Flat);
            return;
        }

        // From the outline on: fill in the outline colour, then the body inset by its width.
        PaintLayers.Fill(buffer, button, Outline);
        if (step == 2)
        {
            PaintLayers.Fill(buffer, button, Flat, inset: OutlineWidth);
            return;
        }

        PaintLayers.VerticalGradient(buffer, button, Light, Base, BoxY + OutlineWidth, BoxY + BoxH - OutlineWidth,
            inset: OutlineWidth);
        PaintLayers.InnerRim(buffer, button, 1.5f, new DrawColor(1, 1, 1, 0.55f), untilY: BoxY + BoxH * 0.55f,
            fadeHeight: 10, inset: OutlineWidth);
        var gloss = new ShapeField(new StyleShape(StyleShapeKind.Pill), BoxX + 14, BoxY + OutlineWidth + 2,
            BoxW - 28, BoxH * 0.38f);
        PaintLayers.Gloss(buffer, gloss, button, new DrawColor(1, 1, 1, 0.22f), maskInset: OutlineWidth);
        if (step >= 4)
        {
            PaintLayers.Dots(buffer, button, new DotGrid(5, 1.6f, 45, BoxY + BoxH * 0.35f, BoxY + BoxH),
                new DrawColor(0, 0.15f, 0, 0.22f), inset: OutlineWidth);
        }
    }

    /// <summary>Shows the field's numbers: blue inside, orange outside, a line every 4 pixels and white at 0.</summary>
    private static void PaintField(PaintBuffer buffer, DistanceField field)
    {
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                float d = field.Distance(x + 0.5f, y + 0.5f);
                float shade = 1 - MathF.Min(MathF.Abs(d) / 30, 0.75f);
                DrawColor color = d < 0 ? new(0.2f * shade, 0.45f * shade, 0.95f * shade) : new(0.95f * shade, 0.55f * shade, 0.2f * shade);
                buffer.Blend(x, y, color, 1);
                float toLine = MathF.Abs(d - 4 * MathF.Round(d / 4));
                buffer.Blend(x, y, new DrawColor(0, 0, 0, 0.35f), Coverage.Edge(toLine - 0.4f));
                buffer.Blend(x, y, new DrawColor(1, 1, 1), Coverage.Edge(MathF.Abs(d) - 0.6f));
            }
        }
    }

    /// <summary>All six steps side by side on a light background, as one image.</summary>
    public static PixelImage Strip()
    {
        const int gap = 8;
        int width = Count * Width + (Count + 1) * gap, height = Height + 2 * gap;
        var sheet = new byte[width * height * 4];
        Fill(sheet, width, 0, 0, width, height, 0xF2, 0xEE, 0xE4);
        for (int step = 0; step < Count; step++)
        {
            var buffer = new PaintBuffer(Width, Height);
            Paint(buffer, step);
            DrawOver(sheet, width, gap + step * (Width + gap), gap, buffer.ToPremultipliedBgra(), Width, Height);
        }

        return new PixelImage(width, height, sheet);
    }

    internal static void Fill(byte[] sheet, int sheetWidth, int x0, int y0, int w, int h, byte r, byte g, byte b)
    {
        for (int y = y0; y < y0 + h; y++)
        {
            for (int x = x0; x < x0 + w; x++)
            {
                int i = (y * sheetWidth + x) * 4;
                sheet[i] = b;
                sheet[i + 1] = g;
                sheet[i + 2] = r;
                sheet[i + 3] = 255;
            }
        }
    }

    /// <summary>Premultiplied "over" of one BGRA picture onto an opaque sheet.</summary>
    internal static void DrawOver(byte[] sheet, int sheetWidth, int left, int top, byte[] source, int w, int h)
    {
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int s = (y * w + x) * 4, d = ((top + y) * sheetWidth + left + x) * 4;
                int keep = 255 - source[s + 3];
                for (int c = 0; c < 4; c++)
                {
                    sheet[d + c] = (byte)(source[s + c] + (sheet[d + c] * keep + 127) / 255);
                }
            }
        }
    }

    internal static DrawColor Hex(int rgb) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
}
