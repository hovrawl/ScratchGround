using System.Globalization;

namespace ScratchGround.Kit;

/// <summary>Small colour helpers the themes use: hex text, alpha, mixing and contrast.</summary>
public static class KitColors
{
    /// <summary>A colour from <c>#rrggbb</c> or <c>#rrggbbaa</c>; null for anything else.</summary>
    /// <param name="text">The hex text, with its leading <c>#</c>.</param>
    public static DrawColor? Parse(string? text)
    {
        if (text is null || text.Length is not (7 or 9) || text[0] != '#'
            || !uint.TryParse(text.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint value))
        {
            return null;
        }

        if (text.Length == 7)
        {
            value = (value << 8) | 0xFF;
        }

        return new DrawColor(((value >> 24) & 0xFF) / 255f, ((value >> 16) & 0xFF) / 255f, ((value >> 8) & 0xFF) / 255f,
            (value & 0xFF) / 255f);
    }

    /// <summary>An opaque colour from <c>0xRRGGBB</c>.</summary>
    public static DrawColor FromRgb(uint rgb) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

    /// <summary>The colour as <c>#rrggbb</c>, or <c>#rrggbbaa</c> when it is not opaque.</summary>
    public static string ToHex(DrawColor color)
    {
        static int Byte(float channel) => (int)MathF.Round(Math.Clamp(channel, 0f, 1f) * 255f);

        string rgb = string.Create(CultureInfo.InvariantCulture, $"#{Byte(color.R):x2}{Byte(color.G):x2}{Byte(color.B):x2}");
        return Byte(color.A) == 255 ? rgb : string.Create(CultureInfo.InvariantCulture, $"{rgb}{Byte(color.A):x2}");
    }

    /// <summary>The same colour with another alpha.</summary>
    public static DrawColor WithAlpha(this DrawColor color, float alpha) => color with { A = alpha };

    /// <summary>The colour <paramref name="amount"/> of the way from <paramref name="from"/> to <paramref name="to"/>,
    /// alpha included.</summary>
    public static DrawColor Mix(DrawColor from, DrawColor to, float amount) => new(
        from.R + (to.R - from.R) * amount,
        from.G + (to.G - from.G) * amount,
        from.B + (to.B - from.B) * amount,
        from.A + (to.A - from.A) * amount);

    /// <summary>What a colour with alpha looks like drawn over an opaque <paramref name="background"/>.</summary>
    public static DrawColor Over(DrawColor color, DrawColor background) => new(
        color.R * color.A + background.R * (1 - color.A),
        color.G * color.A + background.G * (1 - color.A),
        color.B * color.A + background.B * (1 - color.A));

    /// <summary>The WCAG relative luminance of an opaque colour, from 0 (black) to 1 (white).</summary>
    public static float Luminance(DrawColor color)
    {
        static float Linear(float channel) =>
            channel <= 0.03928f ? channel / 12.92f : MathF.Pow((channel + 0.055f) / 1.055f, 2.4f);

        return 0.2126f * Linear(color.R) + 0.7152f * Linear(color.G) + 0.0722f * Linear(color.B);
    }

    /// <summary>
    /// The WCAG contrast ratio of <paramref name="foreground"/> drawn over an opaque <paramref name="background"/>,
    /// from 1 to 21. Body text wants 4.5 or more; large text, icons and the edges of controls want 3 or more.
    /// </summary>
    public static float Contrast(DrawColor foreground, DrawColor background)
    {
        float front = Luminance(Over(foreground, background));
        float back = Luminance(background with { A = 1 });
        return (MathF.Max(front, back) + 0.05f) / (MathF.Min(front, back) + 0.05f);
    }
}
