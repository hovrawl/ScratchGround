using ScratchGround;
using ScratchGround.Kit;
using ScratchGround.Style;

namespace ScratchGround.Designer.Shell;

/// <summary>Marks a button that is drawn as a painted, glossy pill (<c>ScratchGround.Style</c>) instead of its flat fill.</summary>
/// <param name="Frame">The painted pill, from <see cref="DesignerPaint.Button"/>.</param>
internal sealed record DesignerPaintAspect(SlicedFrame Frame) : IElementPaintAspect;

/// <summary>The Kit's renderer, which also draws painted buttons.</summary>
internal sealed class DesignerAspectRenderer : KitAspectRenderer
{
    public override IReadOnlyList<DrawCommand> CreateBackgroundCommands(ArrangedElement element)
    {
        foreach (IElementPaintAspect aspect in element.Options.PaintAspects)
        {
            if (aspect is DesignerPaintAspect painted)
            {
                return painted.Frame.Commands(element.Bounds);
            }
        }

        return base.CreateBackgroundCommands(element);
    }
}

/// <summary>
/// The Designer's own painted style: a quieter storybook look in the Designer's blues, one theme for light and one for
/// dark. It paints each button height once per screen density and keeps the frames.
/// </summary>
internal sealed class DesignerPaint
{
    private readonly Dictionary<Key, DesignerPaintAspect> frames = [];

    private readonly record struct Key(bool Primary, bool Dark, float Height, float PixelScale);

    /// <summary>The style for the light theme.</summary>
    internal static StyleTheme Light { get; } = Style(
        accent: Tones(0x2D6CD2, 0x1B54B3, 0x133F87), neutral: Tones(0xFFFFFF, 0xE4EAF5, 0xCBD5E6),
        outline: Hex(0x274C86), shadow: 0.28f);

    /// <summary>The style for the dark theme.</summary>
    internal static StyleTheme Dark { get; } = Style(
        accent: Tones(0x3A66B6, 0x2A54A0, 0x1B3C76), neutral: Tones(0x2F3B55, 0x212B41, 0x161E2F),
        outline: Hex(0x6F86B4), shadow: 0.5f);

    /// <summary>The painted pill for a button.</summary>
    /// <param name="height">The button's height.</param>
    /// <param name="primary">In the accent blue; otherwise in the theme's button colours.</param>
    /// <param name="dark">Whether the Designer is dark.</param>
    /// <param name="pixelScale">The screen's pixels per logical unit.</param>
    /// <returns>The aspect that draws it at any width.</returns>
    internal DesignerPaintAspect Button(float height, bool primary, bool dark, float pixelScale)
    {
        var key = new Key(primary, dark, height, pixelScale);
        if (frames.TryGetValue(key, out DesignerPaintAspect? painted))
        {
            return painted;
        }

        // A browser page that is zoomed step by step asks for a new density each time; keep only a few sets.
        if (frames.Count >= 32)
        {
            frames.Clear();
        }

        // Painted at the screen's own density, so its edges are as sharp as the flat buttons' beside it.
        float scale = Math.Clamp(pixelScale, 1, 4);
        return frames[key] = new DesignerPaintAspect(new SlicedFrame(StylePainter.Paint(
            new StyleFrameKey(StyleRecipeKind.Button, primary ? StyleRole.Water : StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Medium),
            (dark ? Dark : Light) with { Sizes = new StyleSizes(height, height, height) }, scale)).ForPixelScale(MathF.Max(pixelScale, 0.5f)));
    }

    private static StyleTheme Style(StyleRoleColors accent, StyleRoleColors neutral, DrawColor outline, float shadow) => new(
        new StylePalette(neutral, accent, accent, accent, accent, accent, accent),
        Outline: outline,
        OutlineWidth: 1.25f,
        CornerRadius: 6,
        Chamfer: 5,
        SlantDegrees: 14,
        Bevel: 0.4f,
        Gloss: 0.08f,
        Halftone: new StyleHalftone(Period: 5, DotRadius: 1, Strength: 0.22f),
        Shadow: new StyleShadow(OffsetX: 0, OffsetY: 1.5f, Softness: 1.8f, Opacity: shadow),
        Sizes: new StyleSizes(28, 36, 40));

    private static StyleRoleColors Tones(int light, int @base, int dark) => new(Hex(light), Hex(@base), Hex(dark));

    private static DrawColor Hex(int rgb) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
}
