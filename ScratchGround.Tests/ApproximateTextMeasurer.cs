using ScratchGround;

namespace ScratchGround.Tests;

/// <summary>
/// Measures text roughly like a proportional font (0.55 of the font size per character, 1.35 per line) and wraps it
/// by width, so a scene can be laid out at any size in tests on any OS. Good for checking what fits, not for exact
/// pixels.
/// </summary>
internal sealed class ApproximateTextMeasurer : ITextLayoutMeasurer
{
    public TextSize Measure(string text, TextStyle style) =>
        new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

    public TextSize Measure(string text, TextStyle style, TextShape shape)
    {
        if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
        {
            return Measure(text, style);
        }

        // Wrap word by word, as a renderer would, so a long paragraph gets taller as it gets narrower.
        float space = style.Size * 0.55f;
        float lineWidth = 0;
        float widest = 0;
        int lines = 1;
        foreach (string paragraph in text.Split('\n'))
        {
            if (lineWidth > 0)
            {
                lines++;
                lineWidth = 0;
            }

            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                float width = word.Length * style.Size * 0.55f;
                float next = lineWidth == 0 ? width : lineWidth + space + width;
                if (next > shape.MaxWidth && lineWidth > 0)
                {
                    lines++;
                    next = width;
                }

                lineWidth = next;
                widest = Math.Max(widest, Math.Min(lineWidth, shape.MaxWidth));
            }
        }

        return new TextSize(widest, lines * style.Size * 1.35f);
    }
}
