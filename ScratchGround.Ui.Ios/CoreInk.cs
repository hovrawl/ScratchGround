using CoreGraphics;
using CoreText;
using UIKit;

namespace ScratchGround;

/// <summary>
/// Draws runs of text with Core Text, and paths with Core Graphics, into pictures that are then drawn like any other.
/// Each is drawn once, in white, and tinted where it is used, so a label that fades or changes colour costs nothing
/// more. A run with emoji in it keeps its colours, so it is drawn again for each colour of the letters beside them.
/// </summary>
internal sealed class CoreInk : IMetalInk
{
    private const int MaxPictures = 1024;

    private readonly Dictionary<(TextStyle Style, string Text, float Scale), InkPicture> texts = [];
    private readonly Dictionary<(TextStyle Style, string Text, float Scale, DrawColor Color), InkPicture> withEmoji = [];
    private readonly Dictionary<(PathOutline Outline, float Stroke, bool Winding), InkPicture> paths = [];

    public InkPicture Text(TextStyle style, string text, float scale, DrawColor color)
    {
        // Fading is done where the picture is used.
        color = color with { A = 1 };
        if (texts.TryGetValue((style, text, scale), out InkPicture picture) || withEmoji.TryGetValue((style, text, scale, color), out picture))
        {
            return picture;
        }

        if (texts.Count + withEmoji.Count >= MaxPictures)
        {
            Clear();
        }

        using CTLine white = CoreTextMeasure.Line(style, text, UIColor.White);
        if (!HasEmoji(white))
        {
            return texts[(style, text, scale)] = Paint(white, style, scale, false);
        }

        using CTLine colored = CoreTextMeasure.Line(style, text, UIColor.FromRGB(color.R, color.G, color.B));
        return withEmoji[(style, text, scale, color)] = Paint(colored, style, scale, true);
    }

    private static InkPicture Paint(CTLine line, TextStyle style, float scale, bool ownColors)
    {
        double width = line.GetTypographicBounds(out nfloat ascent, out nfloat descent, out _);
        // Letters may lean or reach past their own box, so there is room around it.
        int room = (int)MathF.Ceiling(style.Size * scale * 0.25f) + 1;
        int above = (int)Math.Ceiling(ascent * scale) + room;
        int wide = (int)Math.Ceiling(width * scale) + 2 * room, high = above + (int)Math.Ceiling(descent * scale) + room;
        PixelImage image = Paint(wide, high, context =>
        {
            // Core Graphics counts up from the bottom.
            context.TranslateCTM(room, high - above);
            context.ScaleCTM(scale, scale);
            context.TextPosition = CGPoint.Empty;
            line.Draw(context);
        });
        return new InkPicture(image, -room, -above, ownColors);
    }

    public InkPicture Path(PathOutline outline, float strokeWidth, PathFillRule rule)
    {
        var key = (outline, strokeWidth, rule == PathFillRule.NonZero);
        if (paths.TryGetValue(key, out InkPicture picture))
        {
            return picture;
        }

        if (paths.Count >= MaxPictures)
        {
            paths.Clear();
        }

        // A sharp corner's stroke may reach two widths past the outline before the miter limit cuts it.
        int room = (int)MathF.Ceiling(strokeWidth * 2) + 1;
        int wide = (int)MathF.Ceiling(outline.Width) + 2 * room, high = (int)MathF.Ceiling(outline.Height) + 2 * room;
        PixelImage image = Paint(wide, high, context =>
        {
            context.TranslateCTM(room, high - room);
            context.ScaleCTM(1, -1);
            using var path = new CGPath();
            int at = 0;
            CGPoint Next() => new(outline.Numbers[at++], outline.Numbers[at++]);
            foreach (PathStep step in outline.Steps)
            {
                switch (step)
                {
                    case PathStep.Move:
                        path.MoveToPoint(Next());
                        break;
                    case PathStep.Line:
                        path.AddLineToPoint(Next());
                        break;
                    case PathStep.Cubic:
                        CGPoint first = Next(), second = Next(), end = Next();
                        path.AddCurveToPoint(first, second, end);
                        break;
                    case PathStep.Close:
                        path.CloseSubpath();
                        break;
                }
            }

            context.AddPath(path);
            context.SetFillColor(1, 1, 1, 1);
            context.SetStrokeColor(1, 1, 1, 1);
            if (strokeWidth > 0)
            {
                context.SetLineWidth(strokeWidth);
                context.SetMiterLimit(4);
                context.StrokePath();
            }
            else if (rule == PathFillRule.EvenOdd)
            {
                context.EOFillPath();
            }
            else
            {
                context.FillPath();
            }
        });
        // Measured from the outline's own corner: the same picture serves the shape wherever it is.
        picture = new InkPicture(image, -room, -room, false);
        paths[key] = picture;
        return picture;
    }

    /// <summary>Forgets the pictures of text, for when the app adds fonts.</summary>
    internal void Clear()
    {
        texts.Clear();
        withEmoji.Clear();
    }

    private static bool HasEmoji(CTLine line)
    {
        foreach (CTRun run in line.GetGlyphRuns())
        {
            if (run.GetAttributes()?.Font is { } font && font.PostScriptName?.Contains("Emoji", StringComparison.Ordinal) == true)
            {
                return true;
            }
        }

        return false;
    }

    private static unsafe PixelImage Paint(int width, int height, Action<CGContext> draw)
    {
        byte[] pixels = new byte[width * height * 4];
        fixed (byte* data = pixels)
        {
            using CGColorSpace? srgb = CGColorSpace.CreateSrgb();
            using var context = new CGBitmapContext((nint)data, width, height, 8, width * 4, srgb,
                CGBitmapFlags.PremultipliedFirst | CGBitmapFlags.ByteOrder32Little);
            draw(context);
            context.Flush();
        }

        // Straight from Core Graphics, premultiplied already, so the pixels aren't checked or copied.
        return new PixelImage(width, height, pixels, pixels.Length, new object(), 0);
    }
}
