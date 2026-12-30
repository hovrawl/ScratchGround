using System.Buffers.Binary;

namespace ScratchGround.Style;

/// <summary>
/// Reads pair kerning from a font's GPOS table (and the old <c>kern</c> table when there is no GPOS), in managed code
/// with every read checked against the file's length.
/// </summary>
/// <remarks>
/// stb_truetype's own GPOS reader returned no kerning for Fredoka and read outside the font's memory in a test, so
/// this replaces it. It follows the <c>kern</c> feature of the Latin script (or the default script), and within it the
/// pair adjustment lookups (type 2, formats 1 and 2, also when wrapped in an extension lookup), adding the first
/// matching subtable's horizontal advance from each lookup, as a shaper would for a pair of glyphs. Anything it can't
/// read gives 0: kerning is a refinement, never a reason to fail.
/// </remarks>
internal sealed class FontKerning
{
    private readonly byte[] font;
    private readonly List<int> pairLookups = [];
    private readonly int gpos;
    private readonly int legacyKern;

    public FontKerning(byte[] font)
    {
        this.font = font;
        gpos = FindTable("GPOS");
        legacyKern = gpos < 0 ? FindTable("kern") : -1;
        if (gpos >= 0)
        {
            try
            {
                CollectKernLookups();
            }
            catch (ArgumentOutOfRangeException)
            {
                pairLookups.Clear();
            }
        }
    }

    public int Adjustment(int left, int right)
    {
        try
        {
            if (gpos >= 0)
            {
                int total = 0;
                foreach (int lookup in pairLookups)
                {
                    total += LookupAdjustment(lookup, left, right);
                }

                return total;
            }

            return legacyKern >= 0 ? LegacyAdjustment(left, right) : 0;
        }
        catch (ArgumentOutOfRangeException)
        {
            return 0;
        }
    }

    private void CollectKernLookups()
    {
        int scriptList = gpos + U16(gpos + 4), featureList = gpos + U16(gpos + 6), lookupList = gpos + U16(gpos + 8);
        int langSys = -1;
        int scriptCount = U16(scriptList);
        foreach (string wanted in (string[])["latn", "DFLT"])
        {
            for (int i = 0; i < scriptCount && langSys < 0; i++)
            {
                int record = scriptList + 2 + i * 6;
                if (Tag(record) == wanted)
                {
                    int script = scriptList + U16(record + 4);
                    int defaultLang = U16(script);
                    if (defaultLang != 0)
                    {
                        langSys = script + defaultLang;
                    }
                }
            }
        }

        var lookups = new SortedSet<int>();
        int featureCount = U16(featureList);
        void AddFeature(int index)
        {
            if (index >= featureCount)
            {
                return;
            }

            int record = featureList + 2 + index * 6;
            if (Tag(record) != "kern")
            {
                return;
            }

            int feature = featureList + U16(record + 4);
            int count = U16(feature + 2);
            for (int j = 0; j < count; j++)
            {
                lookups.Add(U16(feature + 4 + j * 2));
            }
        }

        if (langSys >= 0)
        {
            int count = U16(langSys + 4);
            for (int i = 0; i < count; i++)
            {
                AddFeature(U16(langSys + 6 + i * 2));
            }
        }
        else
        {
            for (int i = 0; i < featureCount; i++)
            {
                AddFeature(i);
            }
        }

        int lookupCount = U16(lookupList);
        foreach (int index in lookups)
        {
            if (index < lookupCount)
            {
                pairLookups.Add(lookupList + U16(lookupList + 2 + index * 2));
            }
        }
    }

    private int LookupAdjustment(int lookup, int left, int right)
    {
        int type = U16(lookup);
        int count = U16(lookup + 4);
        for (int i = 0; i < count; i++)
        {
            int subtable = lookup + U16(lookup + 6 + i * 2);
            int subtableType = type;
            if (type == 9) // extension: the real subtable is further on
            {
                subtableType = U16(subtable + 2);
                subtable += (int)U32(subtable + 4);
            }

            if (subtableType != 2)
            {
                continue;
            }

            if (PairAdjustment(subtable, left, right) is { } adjustment)
            {
                return adjustment;
            }
        }

        return 0;
    }

    private int? PairAdjustment(int subtable, int left, int right)
    {
        int format = U16(subtable);
        int coverage = CoverageIndex(subtable + U16(subtable + 2), left);
        if (coverage < 0)
        {
            return null;
        }

        int format1 = U16(subtable + 4), format2 = U16(subtable + 6);
        int size1 = ValueSize(format1), size2 = ValueSize(format2);
        if (format == 1)
        {
            int pairSetCount = U16(subtable + 8);
            if (coverage >= pairSetCount)
            {
                return null;
            }

            int pairSet = subtable + U16(subtable + 10 + coverage * 2);
            int pairCount = U16(pairSet);
            int stride = 2 + size1 + size2;
            int low = 0, high = pairCount - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                int record = pairSet + 2 + mid * stride;
                int second = U16(record);
                if (second == right)
                {
                    return XAdvance(record + 2, format1);
                }

                if (second < right)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            return null;
        }

        if (format == 2)
        {
            int class1 = ClassOf(subtable + U16(subtable + 8), left);
            int class2 = ClassOf(subtable + U16(subtable + 10), right);
            int class1Count = U16(subtable + 12), class2Count = U16(subtable + 14);
            if (class1 >= class1Count || class2 >= class2Count)
            {
                return null;
            }

            int record = subtable + 16 + (class1 * class2Count + class2) * (size1 + size2);
            return XAdvance(record, format1);
        }

        return null;
    }

    /// <summary>The horizontal advance in a value record: the third field, present when bit 4 is set.</summary>
    private int XAdvance(int record, int format)
    {
        if ((format & 0x4) == 0)
        {
            return 0;
        }

        int before = ((format & 0x1) != 0 ? 2 : 0) + ((format & 0x2) != 0 ? 2 : 0);
        return (short)U16(record + before);
    }

    private static int ValueSize(int format) => 2 * System.Numerics.BitOperations.PopCount((uint)(format & 0xFF));

    private int CoverageIndex(int coverage, int glyph)
    {
        int format = U16(coverage), count = U16(coverage + 2);
        if (format == 1)
        {
            int low = 0, high = count - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                int g = U16(coverage + 4 + mid * 2);
                if (g == glyph)
                {
                    return mid;
                }

                if (g < glyph)
                {
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }
        }
        else if (format == 2)
        {
            for (int i = 0; i < count; i++)
            {
                int range = coverage + 4 + i * 6;
                int start = U16(range), end = U16(range + 2);
                if (glyph >= start && glyph <= end)
                {
                    return U16(range + 4) + glyph - start;
                }
            }
        }

        return -1;
    }

    private int ClassOf(int classDef, int glyph)
    {
        int format = U16(classDef);
        if (format == 1)
        {
            int start = U16(classDef + 2), count = U16(classDef + 4);
            return glyph >= start && glyph < start + count ? U16(classDef + 6 + (glyph - start) * 2) : 0;
        }

        if (format == 2)
        {
            int count = U16(classDef + 2);
            for (int i = 0; i < count; i++)
            {
                int range = classDef + 4 + i * 6;
                if (glyph >= U16(range) && glyph <= U16(range + 2))
                {
                    return U16(range + 4);
                }
            }
        }

        return 0;
    }

    private int LegacyAdjustment(int left, int right)
    {
        // kern table version 0, first subtable, format 0: sorted pairs.
        if (U16(legacyKern) != 0 || U16(legacyKern + 2) < 1 || U16(legacyKern + 4 + 4) >> 8 != 0)
        {
            return 0;
        }

        int subtable = legacyKern + 4;
        int pairs = U16(subtable + 6);
        uint key = (uint)(left << 16 | right);
        int low = 0, high = pairs - 1;
        while (low <= high)
        {
            int mid = (low + high) / 2;
            int record = subtable + 14 + mid * 6;
            uint k = U32(record);
            if (k == key)
            {
                return (short)U16(record + 4);
            }

            if (k < key)
            {
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return 0;
    }

    private int FindTable(string tag)
    {
        try
        {
            int count = U16(4);
            for (int i = 0; i < count; i++)
            {
                int record = 12 + i * 16;
                if (Tag(record) == tag)
                {
                    return (int)U32(record + 8);
                }
            }
        }
        catch (ArgumentOutOfRangeException)
        {
        }

        return -1;
    }

    private string Tag(int at) => System.Text.Encoding.ASCII.GetString(Span(at, 4));

    private int U16(int at) => BinaryPrimitives.ReadUInt16BigEndian(Span(at, 2));

    private uint U32(int at) => BinaryPrimitives.ReadUInt32BigEndian(Span(at, 4));

    private ReadOnlySpan<byte> Span(int at, int length)
    {
        if (at < 0 || at > font.Length - length)
        {
            throw new ArgumentOutOfRangeException(nameof(at), "The font is shorter than its tables say.");
        }

        return font.AsSpan(at, length);
    }
}
