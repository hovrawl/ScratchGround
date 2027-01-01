using System.Runtime.InteropServices;

namespace ScratchGround;

internal enum RenderCommandKind : byte
{
    RoundedRectangle,
    RoundedBorder,
    LineSegment,
    Ellipse,
    Path,
    PushClip,
    PopClip,
    Image,
    SharedTexture,
    TextBox,
    TextEditor,
    /// <summary>Bounds hold M11, M12, M21, M22 and Scalar1, Scalar2 hold M31, M32 of the whole transform.</summary>
    PushTransform,
    PopTransform,
    LinearGradientRect,
    GradientBorder,
    BoxShadow,
    PushRoundedClip,
    Surface
}

internal readonly struct RenderCommand
{
    public const byte FlagPrimary = 1 << 0;
    public const byte FlagSecondary = 1 << 1;

    public RenderCommandKind Kind { get; init; }
    public DrawRect Bounds { get; init; }
    public DrawColor PrimaryColor { get; init; }
    public DrawColor SecondaryColor { get; init; }
    public float Scalar1 { get; init; }
    public float Scalar2 { get; init; }
    public byte Flags { get; init; }
    public object? Payload { get; init; }
    public TextStyle? TextStyle { get; init; }
    public TextRuns? TextRuns { get; init; }

    public bool HasPrimary => (Flags & FlagPrimary) != 0;
    public bool HasSecondary => (Flags & FlagSecondary) != 0;
    public bool Wrap => HasPrimary;
    public bool CacheBitmap => HasSecondary;

    /// <summary>The whole transform of a <see cref="RenderCommandKind.PushTransform"/>.</summary>
    public System.Numerics.Matrix3x2 Transform =>
        new(Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Scalar1, Scalar2);
}

/// <summary>
/// Reusable flat value-type command buffer that encodes <see cref="DrawCommand"/> sequences
/// without per-frame list allocations or boxed enumerators.
/// </summary>
internal sealed class RenderCommandBuffer
{
    private readonly List<RenderCommand> commands = [];

    public int Count => commands.Count;

    public ReadOnlySpan<RenderCommand> Commands => CollectionsMarshal.AsSpan(commands);

    public void Clear() => commands.Clear();

    public void Encode(IReadOnlyList<DrawCommand> source)
    {
        DrawingClipScope.Validate(source);
        commands.Clear();
        if (commands.Capacity < source.Count)
        {
            commands.Capacity = source.Count;
        }

        for (int index = 0; index < source.Count; index++)
        {
            DrawCommand command = source[index];
            switch (command)
            {
                case RoundedRectangleCommand rounded:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.RoundedRectangle,
                        Bounds = rounded.Bounds,
                        PrimaryColor = rounded.Color,
                        Scalar1 = rounded.Radius
                    });
                    break;

                case RoundedBorderCommand border:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.RoundedBorder,
                        Bounds = border.Bounds,
                        PrimaryColor = border.Color,
                        Scalar1 = border.Radius,
                        Scalar2 = border.Width
                    });
                    break;

                case LineSegmentCommand line:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.LineSegment,
                        Bounds = new DrawRect(line.StartX, line.StartY, line.EndX, line.EndY),
                        PrimaryColor = line.Color,
                        Scalar1 = line.Width
                    });
                    break;

                case EllipseCommand ellipse:
                    byte ellipseFlags = 0;
                    if (ellipse.Fill is not null)
                    {
                        ellipseFlags |= RenderCommand.FlagPrimary;
                    }

                    if (ellipse.Stroke is not null)
                    {
                        ellipseFlags |= RenderCommand.FlagSecondary;
                    }

                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.Ellipse,
                        Bounds = ellipse.Bounds,
                        PrimaryColor = ellipse.Fill ?? default,
                        SecondaryColor = ellipse.Stroke ?? default,
                        Scalar1 = ellipse.StrokeWidth,
                        Flags = ellipseFlags
                    });
                    break;

                case PathCommand path:
                    byte pathFlags = 0;
                    if (path.Fill is not null)
                    {
                        pathFlags |= RenderCommand.FlagPrimary;
                    }

                    if (path.Stroke is not null)
                    {
                        pathFlags |= RenderCommand.FlagSecondary;
                    }

                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.Path,
                        PrimaryColor = path.Fill ?? default,
                        SecondaryColor = path.Stroke ?? default,
                        Scalar1 = path.StrokeWidth,
                        Flags = pathFlags,
                        Payload = path
                    });
                    break;

                case PushClipCommand clip:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.PushClip,
                        Bounds = clip.Bounds
                    });
                    break;

                case PopClipCommand:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.PopClip
                    });
                    break;

                case PushRoundedClipCommand roundedClip:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.PushRoundedClip,
                        Bounds = roundedClip.Bounds,
                        Payload = roundedClip
                    });
                    break;

                case SurfaceCommand surface:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.Surface,
                        Bounds = surface.Bounds,
                        Payload = surface
                    });
                    break;

                case LinearGradientRectCommand gradientRect:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.LinearGradientRect,
                        Bounds = gradientRect.Bounds,
                        PrimaryColor = gradientRect.Brush.StartColor,
                        SecondaryColor = gradientRect.Brush.EndColor,
                        Payload = gradientRect
                    });
                    break;

                case GradientBorderCommand gradientBorder:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.GradientBorder,
                        Bounds = gradientBorder.Bounds,
                        PrimaryColor = gradientBorder.Brush.StartColor,
                        SecondaryColor = gradientBorder.Brush.EndColor,
                        Scalar1 = gradientBorder.Width,
                        Payload = gradientBorder
                    });
                    break;

                case BoxShadowCommand shadow:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.BoxShadow,
                        Bounds = shadow.Bounds,
                        PrimaryColor = shadow.Color,
                        Scalar1 = shadow.BlurRadius,
                        Scalar2 = shadow.Spread,
                        Payload = shadow
                    });
                    break;

                case PushTransformCommand transform:
                    System.Numerics.Matrix3x2 m = transform.Effective;
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.PushTransform,
                        Bounds = new DrawRect(m.M11, m.M12, m.M21, m.M22),
                        Scalar1 = m.M31,
                        Scalar2 = m.M32
                    });
                    break;

                case PopTransformCommand:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.PopTransform
                    });
                    break;

                case ImageCommand image:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.Image,
                        Bounds = image.Bounds,
                        Payload = image.Image
                    });
                    break;

                case SharedTextureCommand texture:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.SharedTexture,
                        Bounds = texture.Bounds,
                        Payload = texture.Texture
                    });
                    break;

                case TextBoxCommand label:
                    byte textFlags = 0;
                    if (label.Wrap)
                    {
                        textFlags |= RenderCommand.FlagPrimary;
                    }

                    if (label.CacheBitmap)
                    {
                        textFlags |= RenderCommand.FlagSecondary;
                    }

                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.TextBox,
                        Bounds = label.Bounds,
                        PrimaryColor = label.Color,
                        Flags = textFlags,
                        Payload = label.Text,
                        TextStyle = label.Style,
                        TextRuns = label.Runs
                    });
                    break;

                case TextEditorCommand editor:
                    commands.Add(new RenderCommand
                    {
                        Kind = RenderCommandKind.TextEditor,
                        Bounds = editor.Bounds,
                        Payload = editor.Snapshot
                    });
                    break;

                default:
                    throw new NotSupportedException("Unsupported drawing command.");
            }
        }
    }
}
