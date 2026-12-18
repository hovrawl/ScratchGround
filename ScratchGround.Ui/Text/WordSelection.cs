using System.Globalization;
using System.Text;

namespace ScratchGround;

/// <summary>
/// Finds the line (the paragraph between line breaks) around a position, for triple-click selection. Pure.
/// A line break is a line feed, a carriage return, or a carriage return followed by a line feed. A wrapped
/// paragraph is one line here, however many rows it takes on screen.
/// </summary>
public static class LineSelection
{
    /// <summary>
    /// The start and length of the line containing <paramref name="position"/>, without its line break. A
    /// position at the end of the text belongs to the last line; an empty line gives a length of 0.
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="position">A UTF-16 index; clamped to the text.</param>
    /// <returns>The line's start index and length in UTF-16 chars.</returns>
    public static (int Start, int Length) LineAt(string text, int position)
    {
        position = Math.Clamp(position, 0, text.Length);

        int start = position;

        while (start > 0 && !IsBreak(text[start - 1]))
        {
            start--;
        }

        int end = position;

        while (end < text.Length && !IsBreak(text[end]))
        {
            end++;
        }

        return (start, end - start);
    }

    private static bool IsBreak(char c)
    {
        return c is '\n' or '\r';
    }
}

/// <summary>
/// Finds the word around a position in a line of text, for double-click selection. Pure, with no native
/// calls. It is a practical approximation, not full Unicode word segmentation: a word is a run of the same
/// kind of character. Letters and digits (and underscores) of most scripts form words; Han characters,
/// Hiragana, and Katakana each form their own runs, because Japanese has no spaces between words; runs of
/// white space and runs of punctuation are selected as runs; and a symbol or emoji is selected on its own,
/// with the marks, joiners, skin tones, and flag halves that belong to it. An apostrophe between two letters
/// stays inside the word.
/// </summary>
public static class WordSelection
{
    private enum CharClass
    {
        Word,
        Han,
        Hiragana,
        Katakana,
        Space,
        Punctuation,
        Symbol
    }

    /// <summary>One user-perceived character: a base character with the marks and joiners that attach to it.</summary>
    private readonly record struct Unit(int Start, int Length, CharClass Class, int BaseValue);

    /// <summary>
    /// The start and length of the word containing the character at <paramref name="position"/> (clamped to
    /// the text). Empty text gives (0, 0).
    /// </summary>
    /// <param name="text">The text to search.</param>
    /// <param name="position">The UTF-16 index of a character; clamped to the text.</param>
    /// <returns>The word's start index and length in UTF-16 chars.</returns>
    public static (int Start, int Length) WordAt(string text, int position)
    {
        if (text.Length == 0)
        {
            return (0, 0);
        }

        position = Math.Clamp(position, 0, text.Length - 1);
        List<Unit> units = Split(text);
        int index = units.FindIndex(unit => position >= unit.Start && position < unit.Start + unit.Length);
        CharClass kind = units[index].Class;

        int first = index;
        int last = index;

        // A symbol or emoji is selected alone; every other kind is selected as a run.
        if (kind != CharClass.Symbol)
        {
            while (first > 0)
            {
                if (units[first - 1].Class == kind)
                {
                    first--;
                }
                else if (kind == CharClass.Word && first >= 2 && IsApostrophe(units[first - 1]) && units[first - 2].Class == CharClass.Word)
                {
                    first -= 2;
                }
                else
                {
                    break;
                }
            }

            while (last < units.Count - 1)
            {
                if (units[last + 1].Class == kind)
                {
                    last++;
                }
                else if (kind == CharClass.Word && last + 2 < units.Count && IsApostrophe(units[last + 1]) && units[last + 2].Class == CharClass.Word)
                {
                    last += 2;
                }
                else
                {
                    break;
                }
            }
        }

        int start = units[first].Start;
        return (start, units[last].Start + units[last].Length - start);
    }

    private static List<Unit> Split(string text)
    {
        var units = new List<Unit>();
        Rune previous = default;
        int previousRunes = 0;
        int index = 0;

        foreach (Rune rune in text.EnumerateRunes())
        {
            int length = rune.Utf16SequenceLength;

            bool joinsPrevious = units.Count > 0
                && (IsContinuation(rune, previous)
                    || (IsRegionalIndicator(rune.Value) && IsRegionalIndicator(units[^1].BaseValue) && previousRunes == 1));

            if (joinsPrevious)
            {
                Unit last = units[^1];
                units[^1] = last with { Length = last.Length + length };
                previousRunes++;
            }
            else
            {
                units.Add(new Unit(index, length, Classify(rune), rune.Value));
                previousRunes = 1;
            }

            index += length;
            previous = rune;
        }

        return units;
    }

    private static CharClass Classify(Rune rune)
    {
        int value = rune.Value;

        if (Rune.IsWhiteSpace(rune))
        {
            return CharClass.Space;
        }

        if (value == '_')
        {
            return CharClass.Word;
        }

        if (IsHan(value))
        {
            return CharClass.Han;
        }

        if (value is >= 0x3040 and <= 0x309F)
        {
            return CharClass.Hiragana;
        }

        // Includes the prolonged sound mark and half-width Katakana.
        if (value is (>= 0x30A0 and <= 0x30FF) or (>= 0x31F0 and <= 0x31FF) or (>= 0xFF66 and <= 0xFF9F))
        {
            return CharClass.Katakana;
        }

        if (Rune.IsLetterOrDigit(rune) || Rune.IsNumber(rune))
        {
            return CharClass.Word;
        }

        return Rune.IsPunctuation(rune) ? CharClass.Punctuation : CharClass.Symbol;
    }

    private static bool IsHan(int value)
    {
        return value is (>= 0x4E00 and <= 0x9FFF)
            or (>= 0x3400 and <= 0x4DBF)
            or (>= 0x20000 and <= 0x2EBEF)
            or (>= 0x30000 and <= 0x3134F)
            or (>= 0xF900 and <= 0xFAFF)
            or 0x3005 or 0x3006 or 0x3007;
    }

    /// <summary>Marks, joiners, skin tones, and tag characters attach to the character before them.</summary>
    private static bool IsContinuation(Rune rune, Rune previous)
    {
        UnicodeCategory category = Rune.GetUnicodeCategory(rune);

        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
        {
            return true;
        }

        int value = rune.Value;

        return value is 0x200D or 0x200C
            or (>= 0x1F3FB and <= 0x1F3FF)
            or (>= 0xE0020 and <= 0xE007F)
            || previous.Value == 0x200D;
    }

    private static bool IsRegionalIndicator(int value)
    {
        return value is >= 0x1F1E6 and <= 0x1F1FF;
    }

    private static bool IsApostrophe(Unit unit)
    {
        return unit.BaseValue is '\'' or 0x2019;
    }
}
