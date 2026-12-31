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

/// <summary>
/// Turns a frame's <see cref="DrawCommand"/> list into quads in drawing order, with as few draw calls as their
/// textures allow. Clips travel with each quad, so opening and closing one doesn't break a batch.
/// </summary>
/// <remarks>Plain C# with no Metal in it, so the tests check it on any machine.</remarks>
internal sealed class MetalQuadBuilder(IMetalImages images)
{
    private readonly List<MetalBatch> batches = [];
    private readonly Stack<Vector4> clips = [];
    private MetalQuad[] quads = new MetalQuad[256];
    private int count;
    private int batchStart;
    private int batchTexture = MetalBatch.NoTexture;
    private float scale = 1;
    private Vector4 clip;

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
        count = 0;
        batchStart = 0;
        batchTexture = MetalBatch.NoTexture;
        scale = pixelsPerDip;
        clip = new Vector4(0, 0, pixelWidth, pixelHeight);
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
                case TextBoxCommand or TextEditorCommand or PathCommand:
                    // Text and paths come with the host's next checkpoint.
                    break;
                default:
                    throw new NotSupportedException($"The iOS host can't draw {commands[i].GetType().Name}.");
            }
        }

        EndBatch();
    }

    private void AddImage(ImageCommand image)
    {
        Vector4 bounds = Pixels(image.Bounds);
        if (Hidden(bounds))
        {
            return;
        }

        MetalImageSlot slot = images.Prepare(image.Image);
        if (batchTexture != slot.Texture)
        {
            if (batchTexture != MetalBatch.NoTexture)
            {
                EndBatch();
            }

            batchTexture = slot.Texture;
        }

        Add(MetalQuadKind.Image, bounds, new Vector4(slot.X, slot.Y, slot.X + slot.Width, slot.Y + slot.Height),
            new DrawColor(1, 1, 1), 0, 0);
    }

    private void AddLine(LineSegmentCommand line)
    {
        if (!(line.Width > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(line), "A line's width must be above 0.");
        }

        var source = new Vector4(line.StartX, line.StartY, line.EndX, line.EndY) * scale;
        float half = line.Width * scale / 2;
        var bounds = new Vector4(Math.Min(source.X, source.Z) - half, Math.Min(source.Y, source.W) - half,
            Math.Max(source.X, source.Z) + half, Math.Max(source.Y, source.W) + half);
        Add(MetalQuadKind.Line, bounds, source, line.Color, 0, line.Width * scale);
    }

    private void Add(MetalQuadKind kind, Vector4 bounds, Vector4 source, DrawColor color, float radius, float width)
    {
        // An ellipse's outline reaches past its bounds; everything else stays inside.
        float reach = kind == MetalQuadKind.EllipseRing ? width / 2 : 0;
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

    private Vector4 Pixels(DrawRect r) => new Vector4(r.X, r.Y, r.Right, r.Bottom) * scale;

    private static Vector4 Intersect(Vector4 a, Vector4 b) => new(
        Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Min(a.Z, b.Z), Math.Min(a.W, b.W));
}
