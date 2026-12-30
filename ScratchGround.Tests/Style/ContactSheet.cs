using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

/// <summary>
/// Every recipe in every role and state, painted as is (not yet sliced or resized): one row per recipe and state,
/// one column per role, in the order of the enums.
/// </summary>
internal static class ContactSheet
{
    public static PixelImage EveryRecipe(StyleTheme theme, float scale)
    {
        StyleRole[] roles = Enum.GetValues<StyleRole>();
        var rows = new List<PaintedFrame[]>();
        foreach (StyleRecipeKind kind in Enum.GetValues<StyleRecipeKind>())
        {
            foreach (StyleState state in Enum.GetValues<StyleState>())
            {
                rows.Add([.. roles.Select(role => StylePainter.Paint(
                    new StyleFrameKey(kind, role, state, StyleSizeClass.Medium), theme, scale))]);
            }
        }

        const int gap = 6;
        int cellWidth = rows.Max(r => r.Max(f => f.Image.Width)) + gap;
        int width = roles.Length * cellWidth + gap;
        int height = rows.Sum(r => r.Max(f => f.Image.Height) + gap) + gap;
        var sheet = new byte[width * height * 4];
        ButtonSteps.Fill(sheet, width, 0, 0, width, height, 0xF2, 0xEE, 0xE4);
        int top = gap;
        foreach (PaintedFrame[] row in rows)
        {
            for (int column = 0; column < row.Length; column++)
            {
                PixelImage image = row[column].Image;
                ButtonSteps.DrawOver(sheet, width, gap + column * cellWidth, top, image.Pixels.ToArray(), image.Width,
                    image.Height);
            }

            top += row.Max(f => f.Image.Height) + gap;
        }

        return new PixelImage(width, height, sheet);
    }
}
