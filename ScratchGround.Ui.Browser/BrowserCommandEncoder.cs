using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>
/// Turns a frame's <see cref="DrawCommand"/> list into the flat op buffer and string table that scratchground.js
/// replays on the canvas, so drawing a frame is one call into JavaScript.
/// </summary>
/// <remarks>
/// Text is laid out here, with the same <see cref="TextLineService"/> that measured it, and sent as one op per
/// drawn row (or per styled run on a row), so JavaScript only places strings. Images are uploaded once per version
/// and drawn by id. Keep the opcodes in step with wwwroot/scratchground.js.
/// </remarks>
internal sealed class BrowserCommandEncoder
{
    internal const double FillRoundRect = 1;
    internal const double RoundBorder = 2;
    internal const double Line = 3;
    internal const double Ellipse = 4;
    internal const double Path = 5;
    internal const double PushClip = 6;
    internal const double PopClip = 7;
    internal const double Image = 8;
    internal const double Text = 9;
    internal const double FillRect = 10;
    internal const double PushTransform = 11;
    internal const double PopTransform = 12;
    internal const double LinearGradientRect = 13;
    internal const double GradientBorder = 14;
    internal const double BoxShadow = 15;
    internal const double PushRoundedClip = 16;
    internal const double Surface = 17;

    private readonly TextLineService text;
    private readonly IBrowserImageCache images;
    private readonly BrowserFonts fonts = new();
    private readonly List<string> strings = [];
    private readonly Dictionary<string, int> stringIndex = new(StringComparer.Ordinal);
    private double[] ops = new double[1024];
    private int count;

    internal BrowserCommandEncoder(TextLineService text, IBrowserImageCache images)
    {
        this.text = text;
        this.images = images;
    }

    internal ReadOnlySpan<double> Ops => ops.AsSpan(0, count);
    internal Span<double> OpsBuffer => ops.AsSpan(0, count);
    internal IReadOnlyList<string> Strings => strings;

    internal string[] StringsArray() => [.. strings];

    internal void Encode(IReadOnlyList<DrawCommand> commands)
    {
        count = 0;
        strings.Clear();
        stringIndex.Clear();
        foreach (DrawCommand command in commands)
        {
            switch (command)
            {
                case RoundedRectangleCommand rect:
                    Add(FillRoundRect, rect.Bounds, rect.Radius);
                    AddColor(rect.Color);
                    break;
                case RoundedBorderCommand border:
                    Add(RoundBorder, border.Bounds, border.Radius);
                    Add(border.Width);
                    AddColor(border.Color);
                    break;
                case LineSegmentCommand line:
                    Add(Line);
                    Add(line.StartX, line.StartY, line.EndX, line.EndY);
                    Add(line.Width);
                    AddColor(line.Color);
                    break;
                case EllipseCommand ellipse:
                    Add(Ellipse, ellipse.Bounds);
                    AddOptionalColor(ellipse.Fill);
                    AddOptionalColor(ellipse.Stroke);
                    Add(ellipse.StrokeWidth);
                    break;
                case PathCommand path:
                    Add(Path);
                    Add(String(SvgPath(path.Figures)));
                    Add(path.FillRule == PathFillRule.EvenOdd ? 0 : 1);
                    AddOptionalColor(path.Fill);
                    AddOptionalColor(path.Stroke);
                    Add(path.StrokeWidth);
                    break;
                case PushClipCommand clip:
                    Add(PushClip, clip.Bounds);
                    break;
                case PopClipCommand:
                    Add(PopClip);
                    break;
                case PushRoundedClipCommand roundedClip:
                    Add(PushRoundedClip, roundedClip.Bounds);
                    Add(roundedClip.Corners.TopLeft, roundedClip.Corners.TopRight, roundedClip.Corners.BottomRight, roundedClip.Corners.BottomLeft);
                    break;
                case LinearGradientRectCommand gradRect:
                    Add(LinearGradientRect, gradRect.Bounds);
                    Add(gradRect.Corners.TopLeft, gradRect.Corners.TopRight, gradRect.Corners.BottomRight, gradRect.Corners.BottomLeft);
                    AddBrush(gradRect.Brush);
                    break;
                case GradientBorderCommand gradBorder:
                    Add(GradientBorder, gradBorder.Bounds);
                    Add(gradBorder.Corners.TopLeft, gradBorder.Corners.TopRight, gradBorder.Corners.BottomRight, gradBorder.Corners.BottomLeft);
                    Add(gradBorder.Width);
                    AddBrush(gradBorder.Brush);
                    break;
                case BoxShadowCommand shadow:
                    Add(BoxShadow, shadow.Bounds);
                    Add(shadow.Corners.TopLeft, shadow.Corners.TopRight, shadow.Corners.BottomRight, shadow.Corners.BottomLeft);
                    Add(shadow.OffsetX, shadow.OffsetY, shadow.BlurRadius, shadow.Spread);
                    AddColor(shadow.Color);
                    break;
                case SurfaceCommand surface:
                    EncodeSurface(surface);
                    break;
                case PushTransformCommand transform:
                    System.Numerics.Matrix3x2 m = transform.Effective;
                    Add(PushTransform);
                    Add(m.M11, m.M12, m.M21, m.M22);
                    Add(m.M31, m.M32);
                    break;
                case PopTransformCommand:
                    Add(PopTransform);
                    break;
                case ImageCommand image:
                    if (image.Bounds.Width > 0 && image.Bounds.Height > 0)
                    {
                        Add(Image, image.Bounds);
                        Add(images.Prepare(image.Image));
                    }

                    break;
                case TextBoxCommand label:
                    EncodeTextBox(label);
                    break;
                case TextEditorCommand editor:
                    EncodeEditor(editor.Bounds, editor.Snapshot);
                    break;
                case SharedTextureCommand:
                    // Shared GPU textures are DXGI handles; there is no browser equivalent, so they draw nothing.
                    break;
                default:
                    throw new NotSupportedException($"The browser host can't draw {command.GetType().Name}.");
            }
        }
    }

    private void EncodeTextBox(TextBoxCommand label)
    {
        DrawRect bounds = label.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0 || label.Text.Length == 0)
        {
            return;
        }

        TextShape shape = label.Wrap ? TextShape.WrappedTo(bounds.Width) : TextShape.SingleLine;
        TextLineLayout layout = text.Layout(label.Text, label.Style, shape);
        bool clip = layout.Height > bounds.Height + 0.5f || (!label.Wrap && layout.Width > bounds.Width + 0.5f);
        if (clip)
        {
            Add(PushClip, bounds);
        }

        for (int row = 0; row < layout.Lines.Count; row++)
        {
            TextLine line = layout.Lines[row];
            float top = bounds.Y + row * layout.LineHeight;
            if (top > bounds.Bottom)
            {
                break;
            }

            if (line.VisibleLength == 0)
            {
                continue;
            }

            float baseline = top + layout.Ascent;
            if (label.Runs is { } runs)
            {
                EncodeStyledRow(layout, line, runs, bounds.X, top, baseline, label.Color, label.Style.Size);
                continue;
            }

            string content = label.Text.Substring(line.Start, line.VisibleLength);
            if (!label.Wrap && line.Width > bounds.Width)
            {
                content = text.Ellipsize(content, layout.Style, bounds.Width);
            }

            AddText(bounds.X, baseline, fonts.Font(layout.Style), content, label.Color, 0, 0, label.Style.Size);
        }

        if (clip)
        {
            Add(PopClip);
        }
    }

    private void EncodeStyledRow(TextLineLayout layout, TextLine line, TextRuns runs, float x, float top,
        float baseline, DrawColor color, float size)
    {
        int rowEnd = line.Start + line.VisibleLength;
        int position = line.Start;
        while (position < rowEnd)
        {
            TextRun? run = RunAt(runs, position);
            int next = run is { } current ? Math.Min(rowEnd, current.Start + current.Length) : NextRunStart(runs, position, rowEnd);
            float left = x + layout.XAt(line, position);
            float right = x + layout.XAt(line, next);
            if (run?.Background is { } background)
            {
                Add(FillRect, left, top, right - left, layout.LineHeight);
                AddColor(background);
            }

            int flags = (run?.Underline == true ? 1 : 0) | (run?.Strikethrough == true ? 2 : 0);
            AddText(left, baseline, fonts.Font(layout.Style), layout.Text[position..next], run?.Color ?? color, flags,
                right - left, size);
            position = next;
        }
    }

    private static TextRun? RunAt(TextRuns runs, int index)
    {
        foreach (TextRun run in runs.Runs)
        {
            if (index >= run.Start && index < run.Start + run.Length)
            {
                return run;
            }
        }

        return null;
    }

    private static int NextRunStart(TextRuns runs, int index, int limit)
    {
        int next = limit;
        foreach (TextRun run in runs.Runs)
        {
            if (run.Start > index && run.Start < next)
            {
                next = run.Start;
            }
        }

        return next;
    }

    /// <summary>Draws an editor the way the Windows host does: background, border (the focus colour while focused),
    /// then inside a clip the selection, the text, the caret and, for multi-line editors, the scroll thumb.</summary>
    private void EncodeEditor(DrawRect bounds, TextEditorSnapshot snapshot)
    {
        TextEditorAppearance appearance = snapshot.Appearance;
        Add(FillRoundRect, bounds, appearance.CornerRadius);
        AddColor(appearance.BackgroundColor);
        if (appearance.BorderWidth > 0)
        {
            Add(RoundBorder, bounds, appearance.CornerRadius);
            Add(appearance.BorderWidth);
            AddColor(snapshot.Focused ? appearance.FocusBorderColor : appearance.BorderColor);
        }

        float width = Math.Max(1, bounds.Width - 2 * appearance.HorizontalInset -
                                  (snapshot.MultiLine ? appearance.ScrollbarGutter : 0));
        TextShape shape = snapshot.MultiLine ? TextShape.WrappedTo(width) : TextShape.SingleLine;
        TextLineLayout layout = text.Layout(snapshot.Text, snapshot.Style, shape);
        float lineHeight = text.MaxLineHeight(snapshot.Text, snapshot.Style, shape);
        float originX = bounds.X + appearance.HorizontalInset - snapshot.HorizontalScroll;
        float originY = snapshot.MultiLine
            ? bounds.Y + appearance.VerticalInset - snapshot.VerticalScroll
            : bounds.Y + (bounds.Height - lineHeight) / 2;
        float clipLeft = bounds.X + appearance.BorderWidth;
        float clipTop = bounds.Y + appearance.BorderWidth;
        float clipRight = Math.Max(clipLeft, bounds.Right - appearance.BorderWidth -
                                             (snapshot.MultiLine ? appearance.ScrollbarGutter : 0));
        float clipBottom = Math.Max(clipTop, bounds.Bottom - appearance.BorderWidth);
        Add(PushClip, new DrawRect(clipLeft, clipTop, clipRight - clipLeft, clipBottom - clipTop));

        if (snapshot.Focused && snapshot.SelectionLength > 0)
        {
            foreach (TextRect rect in layout.RangeRects(snapshot.SelectionStart, snapshot.SelectionLength))
            {
                Add(FillRect, originX + rect.Left, originY + rect.Top, rect.Width, rect.Height);
                AddColor(appearance.SelectionColor);
            }
        }

        for (int row = 0; row < layout.Lines.Count; row++)
        {
            TextLine line = layout.Lines[row];
            float top = originY + row * layout.LineHeight;
            if (line.ContentLength == 0 || top > clipBottom || top + layout.LineHeight < clipTop)
            {
                continue;
            }

            AddText(originX, top + layout.Ascent, fonts.Font(layout.Style), snapshot.Text.Substring(line.Start, line.ContentLength),
                appearance.TextColor, 0, 0, snapshot.Style.Size);
        }

        if (snapshot.CaretVisible)
        {
            CaretPosition caret = layout.CaretAt(snapshot.CaretIndex, snapshot.CaretTrailing);
            Add(FillRect, MathF.Round(originX + caret.X), originY + caret.Y, 1, caret.Height);
            AddColor(appearance.CaretColor);
        }

        if (snapshot.MultiLine)
        {
            float trackHeight = Math.Max(0, bounds.Height - 2 * appearance.VerticalInset);
            float maxOffset = Math.Max(0, layout.Height - trackHeight);
            if (maxOffset > 0 && trackHeight > 0)
            {
                float thumbHeight = Math.Clamp(trackHeight * trackHeight / layout.Height, Math.Min(12, trackHeight),
                    trackHeight);
                float thumbY = bounds.Y + appearance.VerticalInset +
                               (trackHeight - thumbHeight) * snapshot.VerticalScroll / maxOffset;
                float x = bounds.Right - appearance.ScrollbarGutter / 2 - appearance.ScrollbarWidth / 2;
                Add(PopClip);
                Add(FillRect, x, thumbY, appearance.ScrollbarWidth, thumbHeight);
                AddColor(appearance.ScrollbarColor);
                return;
            }
        }

        Add(PopClip);
    }

    private void AddText(float x, float baseline, string font, string content, DrawColor color, int flags,
        float width, float size)
    {
        Add(Text);
        Add(x, baseline);
        Add(String(font));
        Add(String(content));
        AddColor(color);
        Add(flags);
        Add(width);
        Add(size);
    }

    /// <summary>Writes path figures as SVG path data, which the canvas's Path2D understands, including elliptical arcs
    /// with the same parameters as <see cref="ArcToSegment"/>.</summary>
    internal static string SvgPath(IReadOnlyList<PathFigure> figures)
    {
        var path = new StringBuilder();
        foreach (PathFigure figure in figures)
        {
            path.Append('M').Append(Number(figure.Start.X)).Append(' ').Append(Number(figure.Start.Y));
            foreach (PathSegment segment in figure.Segments)
            {
                switch (segment)
                {
                    case LineToSegment line:
                        path.Append(" L").Append(Number(line.X)).Append(' ').Append(Number(line.Y));
                        break;
                    case QuadraticBezierToSegment quadratic:
                        path.Append(" Q").Append(Number(quadratic.ControlX)).Append(' ')
                            .Append(Number(quadratic.ControlY)).Append(' ').Append(Number(quadratic.EndX)).Append(' ')
                            .Append(Number(quadratic.EndY));
                        break;
                    case CubicBezierToSegment cubic:
                        path.Append(" C").Append(Number(cubic.Control1X)).Append(' ').Append(Number(cubic.Control1Y))
                            .Append(' ').Append(Number(cubic.Control2X)).Append(' ').Append(Number(cubic.Control2Y))
                            .Append(' ').Append(Number(cubic.EndX)).Append(' ').Append(Number(cubic.EndY));
                        break;
                    case ArcToSegment arc:
                        path.Append(" A").Append(Number(arc.RadiusX)).Append(' ').Append(Number(arc.RadiusY))
                            .Append(' ').Append(Number(arc.RotationDegrees)).Append(' ')
                            .Append(arc.IsLargeArc ? '1' : '0').Append(' ').Append(arc.SweepClockwise ? '1' : '0')
                            .Append(' ').Append(Number(arc.EndX)).Append(' ').Append(Number(arc.EndY));
                        break;
                    default:
                        throw new NotSupportedException($"The browser host can't draw {segment.GetType().Name}.");
                }
            }

            if (figure.IsClosed)
            {
                path.Append(" Z");
            }

            path.Append(' ');
        }

        return path.ToString();
    }

    private static string Number(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private int String(string value)
    {
        if (!stringIndex.TryGetValue(value, out int index))
        {
            index = strings.Count;
            strings.Add(value);
            stringIndex[value] = index;
        }

        return index;
    }

    private void Add(double op, DrawRect bounds)
    {
        Add(op);
        Add(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    private void Add(double op, DrawRect bounds, float radius)
    {
        Add(op, bounds);
        Add(radius);
    }

    private void Add(double op, float x, float y, float width, float height)
    {
        Add(op);
        Add(x, y, width, height);
    }

    private void Add(float a, float b, float c, float d)
    {
        Ensure(4);
        ops[count++] = a;
        ops[count++] = b;
        ops[count++] = c;
        ops[count++] = d;
    }

    private void Add(float a, float b)
    {
        Ensure(2);
        ops[count++] = a;
        ops[count++] = b;
    }

    private void Add(double value)
    {
        Ensure(1);
        ops[count++] = value;
    }

    private void AddColor(DrawColor color) => Add(color.R, color.G, color.B, color.A);

    private void AddBrush(DrawBrush brush)
    {
        Add(brush.Kind == DrawBrushKind.LinearGradient ? 1 : 0);
        Add(brush.StartX, brush.StartY, brush.EndX, brush.EndY);
        AddColor(brush.StartColor);
        AddColor(brush.EndColor);
    }

    private void EncodeSurface(SurfaceCommand surface)
    {
        SurfaceStyle s = surface.Style;
        Add(Surface, surface.Bounds);
        Add((int)s.Shape);
        Add(s.Corners.TopLeft, s.Corners.TopRight, s.Corners.BottomRight, s.Corners.BottomLeft);
        Add(s.Chamfer, s.SlantDegrees);
        AddBrush(s.Fill);
        AddColor(s.OutlineColor);
        Add(s.OutlineWidth);
        AddColor(s.RimColor);
        Add(s.RimWidth, s.RimFadeFraction);
        AddColor(s.GlossColor);
        Add(s.GlossHeightFraction, s.GlossSideInset);
        Add((int)s.Pattern);
        AddColor(s.PatternColor);
        Add(s.PatternSpacing, s.PatternRadius, s.PatternFadeFrom, s.PatternFadeTo);
        Add(s.ShadowOffsetX, s.ShadowOffsetY);
        Add(s.ShadowBlur);
        AddColor(s.ShadowColor);
    }

    private void AddOptionalColor(DrawColor? color)
    {
        Add(color is null ? 0 : 1);
        AddColor(color ?? default);
    }

    private void Ensure(int extra)
    {
        if (count + extra > ops.Length)
        {
            Array.Resize(ref ops, Math.Max(ops.Length * 2, count + extra));
        }
    }
}

/// <summary>Keeps the browser's copy of each image, uploading pixels only when an image is new or changed.</summary>
internal interface IBrowserImageCache
{
    /// <summary>The id scratchground.js draws the image by, uploading it first if needed.</summary>
    int Prepare(PixelImage image);
}
