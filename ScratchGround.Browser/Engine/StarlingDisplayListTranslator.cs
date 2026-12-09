using System.Runtime.CompilerServices;
using ScratchGround;
using Starling.Common.Image;
using Starling.Css.Values;
using Starling.Layout;
using Starling.Layout.Text;
using Starling.Paint.DisplayList;

namespace ScratchGround.Browser.Engine;

/// <summary>
/// Translates a Starling <see cref="DisplayList"/> into GPU-rendered <see cref="DrawCommand"/>s
/// in viewport-local DIPs for Direct2D / DirectWrite compositing via <see cref="ScratchGround"/>.
/// </summary>
public sealed class StarlingDisplayListTranslator
{
    private static readonly DrawColor PageCanvasBackground = new(1f, 1f, 1f, 1f);

    private readonly ConditionalWeakTable<DecodedImage, PixelImage> imageCache = new();

    public IReadOnlyList<DrawCommand> Translate(
        DisplayList displayList,
        double viewportWidth,
        double viewportHeight,
        double scrollX,
        double scrollY)
    {
        ArgumentNullException.ThrowIfNull(displayList);

        float vpWidth = Math.Max(1f, (float)viewportWidth);
        float vpHeight = Math.Max(1f, (float)viewportHeight);

        var commands = new List<DrawCommand>(Math.Min(displayList.Items.Count + 2, 4096))
        {
            new RoundedRectangleCommand(new DrawRect(0f, 0f, vpWidth, vpHeight), 0f, PageCanvasBackground)
        };

        var transformStack = new Stack<Affine2D>();
        var currentTransform = Affine2D.Identity;
        var opacityStack = new Stack<float>();
        float currentOpacity = 1f;
        int openClips = 0;

        foreach (DisplayItem item in displayList.Items)
        {
            switch (item)
            {
                case PushTransform pushTransform:
                    transformStack.Push(currentTransform);
                    currentTransform = Affine2D.Multiply(currentTransform, ToAffine(pushTransform.Matrix));
                    break;

                case PopTransform:
                    currentTransform = transformStack.Count > 0 ? transformStack.Pop() : Affine2D.Identity;
                    break;

                case PushFilter pushFilter:
                    opacityStack.Push(currentOpacity);
                    foreach (FilterFunction filter in pushFilter.Filters)
                    {
                        if (filter.Kind == FilterFunctionKind.Opacity)
                        {
                            currentOpacity *= (float)Math.Clamp(filter.Amount, 0.0, 1.0);
                        }
                    }
                    break;

                case PopFilter:
                    currentOpacity = opacityStack.Count > 0 ? opacityStack.Pop() : 1f;
                    break;

                case PushClip pushClip:
                    DrawRect clipRect = MapRect(pushClip.Bounds, scrollX, scrollY, currentTransform);
                    clipRect = SanitizeClipRect(clipRect);
                    commands.Add(new PushClipCommand(clipRect));
                    openClips++;
                    break;

                case PopClip:
                    if (openClips > 0)
                    {
                        commands.Add(new PopClipCommand());
                        openClips--;
                    }
                    break;

                case FillRect fillRect:
                    EmitFillRect(commands, fillRect.Bounds, CornerRadii.None, fillRect.Color, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case FillRoundedRect fillRounded:
                    EmitFillRect(commands, fillRounded.Bounds, fillRounded.Radii, fillRounded.Color, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case StrokeRect strokeRect:
                    EmitStrokeRect(commands, strokeRect.Bounds, CornerRadii.None, strokeRect.Color, strokeRect.Width, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case StrokeRoundedRect strokeRounded:
                    EmitStrokeRect(commands, strokeRounded.Bounds, strokeRounded.Radii, strokeRounded.Color, strokeRounded.Width, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case DrawBorderSides borderSides:
                    EmitBorderSides(commands, borderSides, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case DrawBoxShadow shadow:
                    EmitBoxShadow(commands, shadow, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case DrawBackgroundLayer backgroundLayer:
                    EmitBackgroundLayer(commands, backgroundLayer, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case DrawImage drawImage:
                    EmitImage(commands, drawImage, scrollX, scrollY, currentTransform, vpWidth, vpHeight);
                    break;

                case DrawTextShadow textShadow:
                    EmitTextRun(
                        commands,
                        textShadow.Text,
                        textShadow.X + textShadow.OffsetX,
                        textShadow.BaselineY + textShadow.OffsetY,
                        textShadow.FontSize,
                        textShadow.Color,
                        textShadow.Font,
                        scrollX,
                        scrollY,
                        currentTransform,
                        currentOpacity * 0.65f,
                        vpWidth,
                        vpHeight);
                    break;

                case DrawText drawText:
                    EmitTextRun(
                        commands,
                        drawText.Text,
                        drawText.X,
                        drawText.BaselineY,
                        drawText.FontSize,
                        drawText.Color,
                        drawText.Font,
                        scrollX,
                        scrollY,
                        currentTransform,
                        currentOpacity,
                        vpWidth,
                        vpHeight);
                    break;

                case DrawTextDecoration decoration:
                    EmitTextDecoration(commands, decoration, scrollX, scrollY, currentTransform, currentOpacity, vpWidth, vpHeight);
                    break;

                case StrokeSegments segments:
                    EmitStrokeSegments(commands, segments, scrollX, scrollY, currentTransform, currentOpacity);
                    break;
            }
        }

        while (openClips > 0)
        {
            commands.Add(new PopClipCommand());
            openClips--;
        }

        return commands;
    }

    private static void EmitFillRect(
        List<DrawCommand> commands,
        Rect bounds,
        CornerRadii radii,
        CssColor cssColor,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        DrawColor color = ToDrawColor(cssColor, opacity);
        if (color.A <= 0.001f)
        {
            return;
        }

        DrawRect rect = MapRect(bounds, scrollX, scrollY, transform);
        if (!IsVisible(rect, vpWidth, vpHeight))
        {
            return;
        }

        float radius = AverageRadius(radii, rect);
        commands.Add(new RoundedRectangleCommand(rect, radius, color));
    }

    private static void EmitStrokeRect(
        List<DrawCommand> commands,
        Rect bounds,
        CornerRadii radii,
        CssColor cssColor,
        double width,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        DrawColor color = ToDrawColor(cssColor, opacity);
        float strokeWidth = (float)Math.Max(0.0, width);
        if (color.A <= 0.001f || strokeWidth <= 0f)
        {
            return;
        }

        DrawRect rect = MapRect(bounds, scrollX, scrollY, transform);
        if (!IsVisible(rect, vpWidth, vpHeight))
        {
            return;
        }

        float radius = AverageRadius(radii, rect);
        commands.Add(new RoundedBorderCommand(rect, radius, strokeWidth, color));
    }

    private static void EmitBorderSides(
        List<DrawCommand> commands,
        DrawBorderSides sides,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        DrawRect rect = MapRect(sides.Bounds, scrollX, scrollY, transform);
        if (!IsVisible(rect, vpWidth, vpHeight))
        {
            return;
        }

        if (sides.TopStyle != BorderSideStyle.None && sides.TopWidth > 0)
        {
            DrawColor c = ToDrawColor(sides.TopColor, opacity);
            if (c.A > 0.001f)
            {
                float w = (float)sides.TopWidth;
                float y = rect.Y + w * 0.5f;
                commands.Add(new LineSegmentCommand(rect.X, y, rect.Right, y, w, c));
            }
        }

        if (sides.BottomStyle != BorderSideStyle.None && sides.BottomWidth > 0)
        {
            DrawColor c = ToDrawColor(sides.BottomColor, opacity);
            if (c.A > 0.001f)
            {
                float w = (float)sides.BottomWidth;
                float y = rect.Bottom - w * 0.5f;
                commands.Add(new LineSegmentCommand(rect.X, y, rect.Right, y, w, c));
            }
        }

        if (sides.LeftStyle != BorderSideStyle.None && sides.LeftWidth > 0)
        {
            DrawColor c = ToDrawColor(sides.LeftColor, opacity);
            if (c.A > 0.001f)
            {
                float w = (float)sides.LeftWidth;
                float x = rect.X + w * 0.5f;
                commands.Add(new LineSegmentCommand(x, rect.Y, x, rect.Bottom, w, c));
            }
        }

        if (sides.RightStyle != BorderSideStyle.None && sides.RightWidth > 0)
        {
            DrawColor c = ToDrawColor(sides.RightColor, opacity);
            if (c.A > 0.001f)
            {
                float w = (float)sides.RightWidth;
                float x = rect.Right - w * 0.5f;
                commands.Add(new LineSegmentCommand(x, rect.Y, x, rect.Bottom, w, c));
            }
        }
    }

    private static void EmitBoxShadow(
        List<DrawCommand> commands,
        DrawBoxShadow shadow,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        if (shadow.Inset)
        {
            return;
        }

        DrawColor color = ToDrawColor(shadow.Color, opacity * 0.55f);
        if (color.A <= 0.001f)
        {
            return;
        }

        double expand = shadow.Spread + shadow.Blur * 0.35;
        var shadowRect = new Rect(
            shadow.Bounds.X + shadow.OffsetX - expand,
            shadow.Bounds.Y + shadow.OffsetY - expand,
            Math.Max(0, shadow.Bounds.Width + expand * 2),
            Math.Max(0, shadow.Bounds.Height + expand * 2));

        DrawRect rect = MapRect(shadowRect, scrollX, scrollY, transform);
        if (!IsVisible(rect, vpWidth, vpHeight))
        {
            return;
        }

        float radius = AverageRadius(shadow.Radii, rect);
        commands.Add(new RoundedRectangleCommand(rect, radius, color));
    }

    private void EmitBackgroundLayer(
        List<DrawCommand> commands,
        DrawBackgroundLayer layer,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        switch (layer.Image)
        {
            case BackgroundTileImage.Gradient gradient when gradient.Value.Stops.Count > 0:
                CssColor stopColor = gradient.Value.Stops[0].Color;
                EmitFillRect(commands, layer.PaintingArea, layer.Radii, stopColor, scrollX, scrollY, transform, opacity, vpWidth, vpHeight);
                break;

            case BackgroundTileImage.Raster raster:
                EmitImage(commands, new DrawImage(layer.PaintingArea, raster.Source), scrollX, scrollY, transform, vpWidth, vpHeight);
                break;
        }
    }

    private void EmitImage(
        List<DrawCommand> commands,
        DrawImage drawImage,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float vpWidth,
        float vpHeight)
    {
        DrawRect rect = MapRect(drawImage.Bounds, scrollX, scrollY, transform);
        if (!IsVisible(rect, vpWidth, vpHeight) ||
            drawImage.Source.Width <= 0 ||
            drawImage.Source.Height <= 0 ||
            drawImage.Source.Pixels.Length == 0)
        {
            return;
        }

        PixelImage pixelImage = GetOrConvertImage(drawImage.Source);
        commands.Add(new ImageCommand(rect, pixelImage));
    }

    private PixelImage GetOrConvertImage(DecodedImage source)
    {
        return imageCache.GetValue(source, static img =>
            PixelFrameConverter.ToPremultipliedBgra(img.Width, img.Height, img.Pixels.Span));
    }

    private static void EmitTextRun(
        List<DrawCommand> commands,
        string text,
        double x,
        double baselineY,
        double fontSize,
        CssColor cssColor,
        FontSpec font,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        if (string.IsNullOrEmpty(text) || fontSize <= 0.5)
        {
            return;
        }

        DrawColor color = ToDrawColor(cssColor, opacity);
        if (color.A <= 0.001f)
        {
            return;
        }

        (double tx, double ty) = transform.TransformPoint(x, baselineY);
        float dipX = (float)(tx - scrollX);
        float dipBaselineY = (float)(ty - scrollY);
        float size = (float)Math.Clamp(fontSize * transform.ApproximateScale, 4.0, 256.0);

        // Position box top above alphabetic baseline (~0.85 * fontSize for Segoe UI / standard Latin metrics).
        float dipTop = dipBaselineY - size * 0.85f;
        float boxHeight = Math.Max(size * 1.5f, 2f);
        float boxWidth = Math.Max(size * text.Length * 1.25f + 64f, 512f);

        if (dipTop > vpHeight + 64f || dipTop + boxHeight < -64f || dipX > vpWidth + 64f || dipX + boxWidth < -64f)
        {
            return;
        }

        string family = ResolveFontFamily(font.Families);
        int weight = Math.Clamp((int)Math.Round(font.Selection.Weight), 100, 900);
        var style = new TextStyle(family, size, weight);
        commands.Add(new TextBoxCommand(text, style, new DrawRect(dipX, dipTop, boxWidth, boxHeight), Wrap: false, color));
    }

    private static void EmitTextDecoration(
        List<DrawCommand> commands,
        DrawTextDecoration decoration,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity,
        float vpWidth,
        float vpHeight)
    {
        if (decoration.Lines == TextDecorationLines.None || decoration.Width <= 0)
        {
            return;
        }

        DrawColor color = ToDrawColor(decoration.Color, opacity);
        if (color.A <= 0.001f)
        {
            return;
        }

        float thickness = (float)Math.Clamp(decoration.Thickness > 0 ? decoration.Thickness : decoration.FontSize / 14.0, 1.0, 8.0);
        (double sx, double baseY) = transform.TransformPoint(decoration.X, decoration.BaselineY);
        (double ex, _) = transform.TransformPoint(decoration.X + decoration.Width, decoration.BaselineY);

        float x1 = (float)(sx - scrollX);
        float x2 = (float)(ex - scrollX);
        float by = (float)(baseY - scrollY);

        if (x2 < -16f || x1 > vpWidth + 16f || by < -64f || by > vpHeight + 64f)
        {
            return;
        }

        if ((decoration.Lines & TextDecorationLines.Underline) != 0)
        {
            float y = by + (float)Math.Max(1.5, decoration.FontSize * 0.12 + decoration.UnderlineOffset);
            commands.Add(new LineSegmentCommand(x1, y, x2, y, thickness, color));
        }

        if ((decoration.Lines & TextDecorationLines.LineThrough) != 0)
        {
            float y = by - (float)(decoration.FontSize * 0.30);
            commands.Add(new LineSegmentCommand(x1, y, x2, y, thickness, color));
        }

        if ((decoration.Lines & TextDecorationLines.Overline) != 0)
        {
            float y = by - (float)(decoration.FontSize * 0.82);
            commands.Add(new LineSegmentCommand(x1, y, x2, y, thickness, color));
        }
    }

    private static void EmitStrokeSegments(
        List<DrawCommand> commands,
        StrokeSegments segments,
        double scrollX,
        double scrollY,
        Affine2D transform,
        float opacity)
    {
        DrawColor color = ToDrawColor(segments.Color, opacity);
        float width = (float)Math.Max(1.0, segments.Width);
        if (color.A <= 0.001f)
        {
            return;
        }

        (double x0, double y0) = transform.TransformPoint(segments.X0, segments.Y0);
        (double x1, double y1) = transform.TransformPoint(segments.X1, segments.Y1);
        (double x2, double y2) = transform.TransformPoint(segments.X2, segments.Y2);

        commands.Add(new LineSegmentCommand((float)(x0 - scrollX), (float)(y0 - scrollY), (float)(x1 - scrollX), (float)(y1 - scrollY), width, color));
        commands.Add(new LineSegmentCommand((float)(x1 - scrollX), (float)(y1 - scrollY), (float)(x2 - scrollX), (float)(y2 - scrollY), width, color));
    }

    internal static string ResolveFontFamily(IReadOnlyList<string>? families)
    {
        if (families is not null)
        {
            foreach (string raw in families)
            {
                string trimmed = raw.Trim().Trim('"', '\'');
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }

                string lower = trimmed.ToLowerInvariant();
                if (lower is "monospace" or "ui-monospace")
                {
                    return "Consolas";
                }

                if (lower is "serif" or "ui-serif")
                {
                    return "Georgia";
                }

                if (lower is "sans-serif" or "system-ui" or "ui-sans-serif" or "-apple-system" or "blinkmacsystemfont" or "arial" or "helvetica" or "roboto")
                {
                    return "Segoe UI";
                }

                return trimmed;
            }
        }

        return "Segoe UI";
    }

    private static DrawColor ToDrawColor(CssColor color, float opacity) => new(
        color.R / 255f,
        color.G / 255f,
        color.B / 255f,
        Math.Clamp((color.A / 255f) * opacity, 0f, 1f));

    private static float AverageRadius(CornerRadii radii, DrawRect rect)
    {
        if (radii.IsZero)
        {
            return 0f;
        }

        double avg = (radii.TopLeftX + radii.TopRightX + radii.BottomRightX + radii.BottomLeftX) * 0.25;
        float maxRadius = Math.Min(rect.Width, rect.Height) * 0.5f;
        return (float)Math.Clamp(avg, 0.0, maxRadius);
    }

    private static DrawRect MapRect(Rect rect, double scrollX, double scrollY, Affine2D transform)
    {
        (double x1, double y1) = transform.TransformPoint(rect.X, rect.Y);
        (double x2, double y2) = transform.TransformPoint(rect.X + rect.Width, rect.Y + rect.Height);
        double minX = Math.Min(x1, x2) - scrollX;
        double minY = Math.Min(y1, y2) - scrollY;
        double width = Math.Max(0.0, Math.Abs(x2 - x1));
        double height = Math.Max(0.0, Math.Abs(y2 - y1));
        return new DrawRect((float)minX, (float)minY, (float)width, (float)height);
    }

    private static DrawRect SanitizeClipRect(DrawRect rect)
    {
        float x = float.IsFinite(rect.X) ? rect.X : 0f;
        float y = float.IsFinite(rect.Y) ? rect.Y : 0f;
        float w = float.IsFinite(rect.Width) && rect.Width >= 0f ? rect.Width : 0f;
        float h = float.IsFinite(rect.Height) && rect.Height >= 0f ? rect.Height : 0f;
        return new DrawRect(x, y, w, h);
    }

    private static bool IsVisible(DrawRect rect, float vpWidth, float vpHeight) =>
        rect.Width > 0f &&
        rect.Height > 0f &&
        float.IsFinite(rect.X) &&
        float.IsFinite(rect.Y) &&
        rect.Right >= -32f &&
        rect.Bottom >= -32f &&
        rect.X <= vpWidth + 32f &&
        rect.Y <= vpHeight + 32f;

    private static Affine2D ToAffine(Matrix2D m) => new(m.A, m.B, m.C, m.D, m.E, m.F);

    private readonly record struct Affine2D(double A, double B, double C, double D, double E, double F)
    {
        public static Affine2D Identity { get; } = new(1, 0, 0, 1, 0, 0);

        public double ApproximateScale => Math.Sqrt(Math.Max(0.01, Math.Abs(A * D - B * C)));

        public (double X, double Y) TransformPoint(double x, double y) =>
            (A * x + C * y + E, B * x + D * y + F);

        public static Affine2D Multiply(Affine2D lhs, Affine2D rhs) => new(
            lhs.A * rhs.A + lhs.C * rhs.B,
            lhs.B * rhs.A + lhs.D * rhs.B,
            lhs.A * rhs.C + lhs.C * rhs.D,
            lhs.B * rhs.C + lhs.D * rhs.D,
            lhs.A * rhs.E + lhs.C * rhs.F + lhs.E,
            lhs.B * rhs.E + lhs.D * rhs.F + lhs.F);
    }
}
