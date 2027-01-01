using System.Numerics;
using System.Runtime.InteropServices;

namespace ScratchGround;

/// <summary>What a <see cref="MetalQuad"/> draws. In step with <c>MetalShaders</c>.</summary>
internal enum MetalQuadKind
{
    /// <summary>A filled rectangle, with rounded corners when the radius is above 0.</summary>
    Fill,
    /// <summary>A border just inside a rectangle.</summary>
    Ring,
    Ellipse,
    /// <summary>An outline centred on an ellipse's edge.</summary>
    EllipseRing,
    /// <summary>A line from <see cref="MetalQuad.Source"/>'s first point to its second.</summary>
    Line,
    /// <summary>Pixels from <see cref="MetalQuad.Source"/>, a rectangle in the texture.</summary>
    Image,
    /// <summary>Part of a circle's outline: <see cref="MetalQuad.Source"/> is the start angle and the turn, in
    /// radians, clockwise from the right.</summary>
    Arc,
    /// <summary>An analytic Gaussian soft drop shadow behind a rounded rectangle; <see cref="MetalQuad.Shape"/>.Z is sigma.</summary>
    Shadow,
}

/// <summary>One shape on the screen, as the shader reads it: 80 bytes, everything in physical pixels.</summary>
/// <param name="Bounds">Left, top, right, bottom.</param>
/// <param name="Source">For an image, left, top, right, bottom in the texture's pixels; for a line, its two points.</param>
/// <param name="Color">Red, green, blue and alpha, premultiplied.</param>
/// <param name="Clip">Left, top, right, bottom of what may show.</param>
/// <param name="Shape">The kind, the corner radius, and the border or line width; the last is unused.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct MetalQuad(Vector4 Bounds, Vector4 Source, Vector4 Color, Vector4 Clip, Vector4 Shape)
{
    internal const int Bytes = 80;

    internal MetalQuadKind Kind => (MetalQuadKind)(int)Shape.X;
}

/// <summary>Neighbouring quads drawn in one call. <see cref="Texture"/> is <see cref="NoTexture"/> when none of them
/// has an image.</summary>
internal readonly record struct MetalBatch(int Texture, int First, int Count)
{
    internal const int NoTexture = -1;
}

/// <summary>Where an image's pixels are: a texture, and the rectangle in its pixels.</summary>
internal readonly record struct MetalImageSlot(int Texture, int X, int Y, int Width, int Height);

/// <summary>Puts images into textures.</summary>
internal interface IMetalImages
{
    MetalImageSlot Prepare(PixelImage image);
}

/// <summary>Text or a path drawn in white, to be tinted.</summary>
/// <param name="Image">The pixels.</param>
/// <param name="X">Where its left edge is from the place it was asked for, in pixels.</param>
/// <param name="Y">Where its top edge is from there: for text, from the baseline.</param>
/// <param name="OwnColors">True when it has colours of its own (emoji) and is only faded.</param>
internal readonly record struct InkPicture(PixelImage Image, int X, int Y, bool OwnColors);

/// <summary>Draws what the shader can't into pictures.</summary>
internal interface IMetalInk
{
    /// <summary>The run in white, or, when it has emoji in it, in <paramref name="color"/> beside them.</summary>
    InkPicture Text(TextStyle style, string text, float scale, DrawColor color);

    /// <summary>The path's outline filled, or stroked when the width (in pixels) is above 0.</summary>
    InkPicture Path(PathOutline outline, float strokeWidth, PathFillRule rule);
}

/// <summary>
/// Turns a frame's <see cref="DrawCommand"/> list into quads in drawing order, with as few draw calls as their
/// textures allow. Clips travel with each quad, so opening and closing one doesn't break a batch.
/// </summary>
/// <remarks>Plain C# with no Metal in it, so the tests check it on any machine.</remarks>
internal sealed class MetalQuadBuilder(IMetalImages images, TextLineService text, IMetalInk ink)
{
    private readonly List<MetalBatch> batches = [];
    private readonly Stack<Vector4> clips = [];
    private readonly Stack<Vector2> transforms = [];
    private MetalQuad[] quads = new MetalQuad[256];
    private int count;
    private int batchStart;
    private int batchTexture = MetalBatch.NoTexture;
    private float scale = 1;
    private Vector4 clip;
    private Vector2 offset;

    internal ReadOnlySpan<MetalQuad> Quads => quads.AsSpan(0, count);

    internal IReadOnlyList<MetalBatch> Batches => batches;

    /// <summary>Builds the quads for a frame.</summary>
    /// <param name="commands">The frame's commands, in DIPs.</param>
    /// <param name="pixelWidth">The surface's width in physical pixels.</param>
    /// <param name="pixelHeight">The surface's height in physical pixels.</param>
    /// <param name="pixelsPerDip">Physical pixels per DIP.</param>
    internal void Build(IReadOnlyList<DrawCommand> commands, int pixelWidth, int pixelHeight, float pixelsPerDip)
    {
        DrawingClipScope.Validate(commands);
        batches.Clear();
        clips.Clear();
        transforms.Clear();
        count = 0;
        batchStart = 0;
        batchTexture = MetalBatch.NoTexture;
        scale = pixelsPerDip;
        clip = new Vector4(0, 0, pixelWidth, pixelHeight);
        offset = Vector2.Zero;
        for (int i = 0; i < commands.Count; i++)
        {
            switch (commands[i])
            {
                case RoundedRectangleCommand rect:
                    Add(MetalQuadKind.Fill, Pixels(rect.Bounds), default, rect.Color, rect.Radius * scale, 0);
                    break;
                case RoundedBorderCommand border:
                    if (border.Width > 0)
                    {
                        Add(MetalQuadKind.Ring, Pixels(border.Bounds), default, border.Color, border.Radius * scale,
                            border.Width * scale);
                    }

                    break;
                case LinearGradientRectCommand gradRect:
                    if (gradRect.Brush.Kind == DrawBrushKind.LinearGradient && gradRect.Brush.StartColor != gradRect.Brush.EndColor)
                    {
                        AddGradient(MetalQuadKind.Fill, Pixels(gradRect.Bounds), gradRect.Brush.StartColor,
                            gradRect.Brush.EndColor, gradRect.Corners.Max * scale, 0);
                    }
                    else
                    {
                        Add(MetalQuadKind.Fill, Pixels(gradRect.Bounds), default, gradRect.Brush.StartColor,
                            gradRect.Corners.Max * scale, 0);
                    }

                    break;
                case GradientBorderCommand gradBorder:
                    if (gradBorder.Width > 0)
                    {
                        if (gradBorder.Brush.Kind == DrawBrushKind.LinearGradient && gradBorder.Brush.StartColor != gradBorder.Brush.EndColor)
                        {
                            AddGradient(MetalQuadKind.Ring, Pixels(gradBorder.Bounds), gradBorder.Brush.StartColor,
                                gradBorder.Brush.EndColor, gradBorder.Corners.Max * scale, gradBorder.Width * scale);
                        }
                        else
                        {
                            Add(MetalQuadKind.Ring, Pixels(gradBorder.Bounds), default, gradBorder.Brush.StartColor,
                                gradBorder.Corners.Max * scale, gradBorder.Width * scale);
                        }
                    }

                    break;
                case BoxShadowCommand shadow:
                {
                    float spread = shadow.Spread * scale;
                    float blur = MathF.Max(0.5f, shadow.BlurRadius * scale * 0.55f);
                    Vector4 b = Pixels(new DrawRect(
                        shadow.Bounds.X + shadow.OffsetX - shadow.Spread,
                        shadow.Bounds.Y + shadow.OffsetY - shadow.Spread,
                        MathF.Max(0, shadow.Bounds.Width + shadow.Spread * 2),
                        MathF.Max(0, shadow.Bounds.Height + shadow.Spread * 2)));
                    Add(MetalQuadKind.Shadow, b, default, shadow.Color, MathF.Max(0, shadow.Corners.Max * scale + spread), blur);
                    break;
                }
                case PushRoundedClipCommand roundedClip:
                    clips.Push(clip);
                    Vector4 rc = Pixels(roundedClip.Bounds);
                    clip = new Vector4(Math.Max(clip.X, rc.X), Math.Max(clip.Y, rc.Y), Math.Min(clip.Z, rc.Z), Math.Min(clip.W, rc.W));
                    break;
                case PushTransformCommand pushTransform:
                    transforms.Push(offset);
                    offset += new Vector2(pushTransform.Effective.M31, pushTransform.Effective.M32);
                    break;
                case PopTransformCommand:
                    offset = transforms.Pop();
                    break;
                case LineSegmentCommand line:
                    AddLine(line);
                    break;
                case EllipseCommand ellipse:
                    if (ellipse.Bounds.Width <= 0 || ellipse.Bounds.Height <= 0)
                    {
                        break;
                    }

                    if (ellipse.Fill is { } fill)
                    {
                        Add(MetalQuadKind.Ellipse, Pixels(ellipse.Bounds), default, fill, 0, 0);
                    }

                    if (ellipse.Stroke is { } stroke && ellipse.StrokeWidth > 0)
                    {
                        Add(MetalQuadKind.EllipseRing, Pixels(ellipse.Bounds), default, stroke, 0, ellipse.StrokeWidth * scale);
                    }

                    break;
                case ImageCommand image:
                    AddImage(image);
                    break;
                case PushClipCommand push:
                    clips.Push(clip);
                    clip = Intersect(clip, Pixels(push.Bounds));
                    break;
                case PopClipCommand:
                    clip = clips.Pop();
                    break;
                case SharedTextureCommand:
                    // Shared GPU textures are DXGI handles; there is no counterpart here, so they draw nothing.
                    break;
                case PathCommand path:
                    AddPath(path);
                    break;
                case TextBoxCommand label:
                    AddTextBox(label);
                    break;
                case TextEditorCommand editor:
                    AddEditor(editor.Bounds, editor.Snapshot);
                    break;
                case SurfaceCommand surface:
                    AddSurface(surface);
                    break;
                default:
                    throw new NotSupportedException($"The iOS host can't draw {commands[i].GetType().Name}.");
            }
        }

        EndBatch();
    }

    private void AddImage(ImageCommand image) => AddPicture(image.Image, Pixels(image.Bounds), new DrawColor(1, 1, 1));

    private void AddPicture(PixelImage image, Vector4 bounds, DrawColor tint)
    {
        if (tint.A <= 0 || Hidden(bounds))
        {
            return;
        }

        MetalImageSlot slot = images.Prepare(image);
        if (batchTexture != slot.Texture)
        {
            if (batchTexture != MetalBatch.NoTexture)
            {
                EndBatch();
            }

            batchTexture = slot.Texture;
        }

        Add(MetalQuadKind.Image, bounds, new Vector4(slot.X, slot.Y, slot.X + slot.Width, slot.Y + slot.Height),
            tint, 0, 0);
    }

    private void AddInk(InkPicture picture, float x, float y, DrawColor color)
    {
        // On whole pixels, where the picture was drawn to be.
        float left = MathF.Round(x) + picture.X, top = MathF.Round(y) + picture.Y;
        AddPicture(picture.Image, new Vector4(left, top, left + picture.Image.Width, top + picture.Image.Height),
            picture.OwnColors ? new DrawColor(1, 1, 1, color.A) : color);
    }

    private void AddPath(PathCommand path)
    {
        bool stroked = path.Stroke is not null && path.StrokeWidth > 0;
        if (path.Figures.Count == 0 || (path.Fill is null && !stroked))
        {
            return;
        }

        if (path.Fill is null && AddArc(path))
        {
            return;
        }

        var outline = new PathOutline(path.Figures, scale);
        float ox = outline.OriginX + offset.X * scale;
        float oy = outline.OriginY + offset.Y * scale;
        float room = stroked ? path.StrokeWidth * scale * 2 : 0;
        if (Hidden(new Vector4(ox - room - 1, oy - room - 1,
                ox + outline.Width + room + 1, oy + outline.Height + room + 1)))
        {
            return;
        }

        if (path.Fill is { } fill)
        {
            AddInk(ink.Path(outline, 0, path.FillRule), ox, oy, fill);
        }

        if (stroked)
        {
            AddInk(ink.Path(outline, path.StrokeWidth * scale, path.FillRule), ox, oy, path.Stroke!.Value);
        }
    }

    /// <summary>A lone stretch of a circle, such as a ring that fills up, is drawn by the shader: its length changes every
    /// frame, and each would be a new picture.</summary>
    private bool AddArc(PathCommand path)
    {
        if (path.Figures is not [{ IsClosed: false, Segments: [ArcToSegment arc], Start: var start }] ||
            ArcTurn.From(start.X * scale, start.Y * scale, arc, scale) is not { } turn ||
            MathF.Abs(turn.RadiusX - turn.RadiusY) > 0.01f)
        {
            return false;
        }

        float r = turn.RadiusX;
        float cx = turn.CentreX + offset.X * scale;
        float cy = turn.CentreY + offset.Y * scale;
        (float from, float sweep) = turn.Sweep < 0 ? (turn.Start + turn.Sweep, -turn.Sweep) : (turn.Start, turn.Sweep);
        Add(MetalQuadKind.Arc, new Vector4(cx - r, cy - r, cx + r, cy + r),
            new Vector4(from + turn.Rotation, sweep, 0, 0), path.Stroke!.Value, 0, path.StrokeWidth * scale);
        return true;
    }

    /// <summary>The rows the host measured, each drawn as it was measured.</summary>
    private void AddTextBox(TextBoxCommand label)
    {
        DrawRect bounds = label.Bounds;
        if (!(bounds.Width > 0) || !(bounds.Height > 0) || label.Text.Length == 0)
        {
            return;
        }

        TextLineLayout layout = text.Layout(label.Text, label.Style,
            label.Wrap ? TextShape.WrappedTo(bounds.Width) : TextShape.SingleLine);
        bool cut = layout.Height > bounds.Height + 0.5f || (!label.Wrap && layout.Width > bounds.Width + 0.5f);
        Vector4 before = clip;
        if (cut)
        {
            clip = Intersect(clip, Pixels(bounds));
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
                AddStyledRow(layout, line, runs, bounds.X, top, baseline, label.Color);
                continue;
            }

            string content = label.Text.Substring(line.Start, line.VisibleLength);
            if (!label.Wrap && line.Width > bounds.Width)
            {
                content = text.Ellipsize(content, layout.Style, bounds.Width);
            }

            AddText(layout.Style, content, bounds.X, baseline, label.Color);
        }

        clip = before;
    }

    private void AddStyledRow(TextLineLayout layout, TextLine line, TextRuns runs, float x, float top, float baseline, DrawColor color)
    {
        int end = line.Start + line.VisibleLength, position = line.Start;
        while (position < end)
        {
            // Null between runs; then the plain stretch goes on to the next one.
            TextRun? run = null;
            int next = end;
            foreach (TextRun candidate in runs.Runs)
            {
                if (position >= candidate.Start && position < candidate.Start + candidate.Length)
                {
                    run = candidate;
                    next = Math.Min(end, candidate.Start + candidate.Length);
                    break;
                }

                if (candidate.Start > position)
                {
                    next = Math.Min(end, candidate.Start);
                    break;
                }
            }

            float left = x + layout.XAt(line, position), width = x + layout.XAt(line, next) - left;
            float size = layout.Style.Size, thickness = Math.Max(1, size / 14);
            if (run?.Background is { } background)
            {
                AddBox(left, top, width, layout.LineHeight, background);
            }

            DrawColor own = run?.Color ?? color;
            AddText(layout.Style, layout.Text[position..next], left, baseline, own);
            if (run?.Underline == true)
            {
                AddBox(left, baseline + size * 0.12f, width, thickness, own);
            }

            if (run?.Strikethrough == true)
            {
                AddBox(left, baseline - size * 0.3f, width, thickness, own);
            }

            position = next;
        }
    }

    /// <summary>An editor as the other hosts draw it: background and border, then inside a clip the selection, the
    /// text and the caret, and the scroll thumb of one with several lines.</summary>
    private void AddEditor(DrawRect bounds, TextEditorSnapshot editor)
    {
        TextEditorAppearance look = editor.Appearance;
        Add(MetalQuadKind.Fill, Pixels(bounds), default, look.BackgroundColor, look.CornerRadius * scale, 0);
        if (look.BorderWidth > 0)
        {
            Add(MetalQuadKind.Ring, Pixels(bounds), default, editor.Focused ? look.FocusBorderColor : look.BorderColor,
                look.CornerRadius * scale, look.BorderWidth * scale);
        }

        float gutter = editor.MultiLine ? look.ScrollbarGutter : 0;
        TextShape shape = editor.MultiLine
            ? TextShape.WrappedTo(Math.Max(1, bounds.Width - 2 * look.HorizontalInset - gutter))
            : TextShape.SingleLine;
        TextLineLayout layout = text.Layout(editor.Text, editor.Style, shape);
        float originX = bounds.X + look.HorizontalInset - editor.HorizontalScroll;
        float originY = editor.MultiLine
            ? bounds.Y + look.VerticalInset - editor.VerticalScroll
            : bounds.Y + (bounds.Height - text.MaxLineHeight(editor.Text, editor.Style, shape)) / 2;
        Vector4 before = clip;
        clip = Intersect(clip, Pixels(new DrawRect(
            bounds.X + look.BorderWidth,
            bounds.Y + look.BorderWidth,
            MathF.Max(0, bounds.Width - look.BorderWidth * 2 - gutter),
            MathF.Max(0, bounds.Height - look.BorderWidth * 2))));

        if (editor.Focused && editor.SelectionLength > 0)
        {
            foreach (TextRect rect in layout.RangeRects(editor.SelectionStart, editor.SelectionLength))
            {
                AddBox(originX + rect.Left, originY + rect.Top, rect.Width, rect.Height, look.SelectionColor);
            }
        }

        for (int row = 0; row < layout.Lines.Count; row++)
        {
            TextLine line = layout.Lines[row];
            if (line.ContentLength > 0)
            {
                float rowTop = originY + row * layout.LineHeight;
                float baseline = rowTop + layout.Ascent;
                if (editor.Runs is { } runs && line.VisibleLength > 0)
                {
                    AddStyledRow(layout, line, runs, originX, rowTop, baseline, look.TextColor);
                }
                else
                {
                    AddText(layout.Style, editor.Text.Substring(line.Start, line.ContentLength), originX,
                        baseline, look.TextColor);
                }
            }
        }

        if (editor.CaretVisible)
        {
            CaretPosition caret = layout.CaretAt(editor.CaretIndex, editor.CaretTrailing);
            AddBox(MathF.Round((originX + caret.X) * scale) / scale, originY + caret.Y, 1, caret.Height, look.CaretColor);
        }

        clip = before;
        float track = Math.Max(0, bounds.Height - 2 * look.VerticalInset), hidden = layout.Height - track;
        if (editor.MultiLine && hidden > 0 && track > 0)
        {
            float thumb = Math.Clamp(track * track / layout.Height, Math.Min(12, track), track);
            AddBox(bounds.Right - look.ScrollbarGutter / 2 - look.ScrollbarWidth / 2,
                bounds.Y + look.VerticalInset + (track - thumb) * editor.VerticalScroll / hidden, look.ScrollbarWidth, thumb,
                look.ScrollbarColor);
        }
    }

    private void AddBox(float x, float y, float width, float height, DrawColor color) =>
        Add(MetalQuadKind.Fill, Pixels(new DrawRect(x, y, width, height)), default, color, 0, 0);

    private void AddText(TextStyle style, string content, float x, float baseline, DrawColor color)
    {
        // Off the clip altogether, such as a row scrolled away: don't draw a picture of it.
        float px = (x + offset.X) * scale;
        float py = (baseline + offset.Y) * scale;
        float size = style.Size * scale;
        if (color.A <= 0 || content.Length == 0 || py + size < clip.Y || py - 2 * size > clip.W)
        {
            return;
        }

        AddInk(ink.Text(style, content, scale, color), px, py, color);
    }

    private void AddSurface(SurfaceCommand surface)
    {
        SurfaceStyle style = surface.Style;
        DrawRect bounds = surface.Bounds;
        if (style is null || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        float radius = style.Shape == SurfaceShapeKind.Pill
            ? MathF.Min(bounds.Width, bounds.Height) * 0.5f
            : style.Corners.Max;

        // 1. Soft analytic GPU shadow.
        if (style.HasShadow)
        {
            Vector4 shadowBounds = Pixels(new DrawRect(
                bounds.X + style.ShadowOffsetX, bounds.Y + style.ShadowOffsetY, bounds.Width, bounds.Height));
            float sigma = MathF.Max(0.5f, style.ShadowBlur * 0.55f) * scale;
            Add(MetalQuadKind.Shadow, shadowBounds, default, style.ShadowColor, radius * scale, sigma);
        }

        float outlineW = MathF.Max(0f, style.OutlineWidth);
        bool hasOutline = outlineW > 0f && style.OutlineColor.A > 0f;

        if (style.Shape is SurfaceShapeKind.ChamferedBox or SurfaceShapeKind.SlantedBox)
        {
            PathFigure figure = CreatePolygonFigure(bounds, style);
            DrawColor fill = style.Fill.StartColor;
            AddPath(new PathCommand([figure], fill.A > 0f ? fill : null,
                hasOutline ? style.OutlineColor : null, hasOutline ? outlineW : 0f));
            return;
        }

        // 2. Outer outline shell underneath inset body.
        Vector4 outer = Pixels(bounds);
        if (hasOutline)
        {
            Add(MetalQuadKind.Fill, outer, default, style.OutlineColor, radius * scale, 0);
        }

        DrawRect innerRect = hasOutline && bounds.Width > outlineW * 2f && bounds.Height > outlineW * 2f
            ? new DrawRect(bounds.X + outlineW, bounds.Y + outlineW, bounds.Width - outlineW * 2f, bounds.Height - outlineW * 2f)
            : bounds;
        float innerRadius = MathF.Max(0f, radius - outlineW);
        Vector4 inner = Pixels(innerRect);

        // 3. Body fill (solid or vertical gradient).
        if (style.Fill.Kind == DrawBrushKind.LinearGradient && style.Fill.StartColor != style.Fill.EndColor)
        {
            AddGradient(MetalQuadKind.Fill, inner, style.Fill.StartColor, style.Fill.EndColor, innerRadius * scale, 0);
        }
        else if (style.Fill.StartColor.A > 0f)
        {
            Add(MetalQuadKind.Fill, inner, default, style.Fill.StartColor, innerRadius * scale, 0);
        }

        // 4. Specular gloss pill.
        if (style.GlossColor.A > 0f && style.GlossHeightFraction > 0f)
        {
            float insetX = innerRect.Height * Math.Clamp(style.GlossSideInset, 0f, 0.45f);
            float glossW = innerRect.Width - insetX * 2f;
            float glossH = innerRect.Height * Math.Clamp(style.GlossHeightFraction, 0.05f, 0.85f);
            if (glossW > 2f && glossH > 1f)
            {
                var glossRect = new DrawRect(innerRect.X + insetX, innerRect.Y + 1.5f, glossW, glossH);
                AddGradient(MetalQuadKind.Fill, Pixels(glossRect),
                    style.GlossColor, style.GlossColor with { A = style.GlossColor.A * 0.15f },
                    glossH * 0.5f * scale, 0);
            }
        }

        // 5. Inner rim highlight (fades vertically when RimFadeFraction < 1).
        if (style.RimColor.A > 0f && style.RimWidth > 0f)
        {
            if (style.RimFadeFraction >= 0.99f)
            {
                Add(MetalQuadKind.Ring, inner, default, style.RimColor, innerRadius * scale, style.RimWidth * scale);
            }
            else
            {
                AddGradient(MetalQuadKind.Ring, inner, style.RimColor, style.RimColor with { A = 0f },
                    innerRadius * scale, style.RimWidth * scale);
            }
        }
    }

    private static PathFigure CreatePolygonFigure(DrawRect rect, SurfaceStyle style)
    {
        if (style.Shape == SurfaceShapeKind.ChamferedBox)
        {
            float c = Math.Clamp(style.Chamfer, 0f, MathF.Min(rect.Width, rect.Height) * 0.5f);
            return new PathFigure(new DrawPoint(rect.X + c, rect.Y),
            [
                new LineToSegment(rect.Right - c, rect.Y),
                new LineToSegment(rect.Right, rect.Y + c),
                new LineToSegment(rect.Right, rect.Bottom - c),
                new LineToSegment(rect.Right - c, rect.Bottom),
                new LineToSegment(rect.X + c, rect.Bottom),
                new LineToSegment(rect.X, rect.Bottom - c),
                new LineToSegment(rect.X, rect.Y + c),
            ]);
        }

        float skew = Math.Clamp(MathF.Tan(style.SlantDegrees * MathF.PI / 180f) * rect.Height, -rect.Width * 0.45f, rect.Width * 0.45f);
        float a = MathF.Max(skew, 0f), b = MathF.Max(-skew, 0f);
        return new PathFigure(new DrawPoint(rect.X + a, rect.Y),
        [
            new LineToSegment(rect.Right - b, rect.Y),
            new LineToSegment(rect.Right - a, rect.Bottom),
            new LineToSegment(rect.X + b, rect.Bottom),
        ]);
    }

    private void AddLine(LineSegmentCommand line)
    {
        if (!(line.Width > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(line), "A line's width must be above 0.");
        }

        var source = new Vector4(line.StartX + offset.X, line.StartY + offset.Y, line.EndX + offset.X, line.EndY + offset.Y) * scale;
        float half = line.Width * scale / 2;
        var bounds = new Vector4(Math.Min(source.X, source.Z) - half, Math.Min(source.Y, source.W) - half,
            Math.Max(source.X, source.Z) + half, Math.Max(source.Y, source.W) + half);
        Add(MetalQuadKind.Line, bounds, source, line.Color, 0, line.Width * scale);
    }

    private void Add(MetalQuadKind kind, Vector4 bounds, Vector4 source, DrawColor color, float radius, float width)
    {
        // An outline centred on an edge reaches past it; shadows reach past by 3*sigma; everything else stays inside.
        float reach = kind == MetalQuadKind.Shadow ? width * 3f : kind is MetalQuadKind.EllipseRing or MetalQuadKind.Arc ? width / 2 : 0;
        if (color.A <= 0 || Hidden(bounds + new Vector4(-reach, -reach, reach, reach)))
        {
            return;
        }

        if (count == quads.Length)
        {
            Array.Resize(ref quads, count * 2);
        }

        float a = color.A;
        quads[count++] = new MetalQuad(bounds, source, new Vector4(color.R * a, color.G * a, color.B * a, a), clip,
            new Vector4((float)kind, radius, width, 0));
    }

    private void AddGradient(MetalQuadKind kind, Vector4 bounds, DrawColor startColor, DrawColor endColor, float radius, float width)
    {
        if ((startColor.A <= 0 && endColor.A <= 0) || Hidden(bounds))
        {
            return;
        }

        if (count == quads.Length)
        {
            Array.Resize(ref quads, count * 2);
        }

        float a1 = startColor.A, a2 = endColor.A;
        quads[count++] = new MetalQuad(
            bounds,
            new Vector4(endColor.R * a2, endColor.G * a2, endColor.B * a2, a2),
            new Vector4(startColor.R * a1, startColor.G * a1, startColor.B * a1, a1),
            clip,
            new Vector4((float)kind, radius, width, 1));
    }

    private bool Hidden(Vector4 b)
    {
        if (!float.IsFinite(b.X) || !float.IsFinite(b.Y) || !float.IsFinite(b.Z) || !float.IsFinite(b.W))
        {
            throw new ArgumentOutOfRangeException(nameof(b), "Drawing bounds must be finite.");
        }

        return b.Z <= b.X || b.W <= b.Y || b.Z <= clip.X || b.X >= clip.Z || b.W <= clip.Y || b.Y >= clip.W;
    }

    private void EndBatch()
    {
        if (count > batchStart)
        {
            batches.Add(new MetalBatch(batchTexture, batchStart, count - batchStart));
        }

        batchStart = count;
        batchTexture = MetalBatch.NoTexture;
    }

    private Vector4 Pixels(DrawRect r) =>
        new Vector4(r.X + offset.X, r.Y + offset.Y, r.Right + offset.X, r.Bottom + offset.Y) * scale;

    private static Vector4 Intersect(Vector4 a, Vector4 b) => new(
        Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Min(a.Z, b.Z), Math.Min(a.W, b.W));
}
