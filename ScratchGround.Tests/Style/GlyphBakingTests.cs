using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class GlyphBakingTests
{
    private static readonly StyleTheme Theme = StyleTheme.Storybook;

    private static StyleFont Font() => new(StyleGallery.ReadFont("Fredoka-SemiBold.ttf"));

    [Fact]
    public void FontReadsMetricsAndOutlines()
    {
        using StyleFont font = Font();
        Assert.Equal(1000, font.UnitsPerEm);
        Assert.True(font.Ascent > 0 && font.Descent < 0);
        Assert.NotEqual(0, font.GlyphIndex('A'));
        Assert.Equal(0, font.GlyphIndex(0x4E2D)); // no CJK in Fredoka
        Assert.Equal(2, font.Outline(font.GlyphIndex('O')).Count); // outer ring and counter
        Assert.Null(font.Box(font.GlyphIndex(' ')));
        Assert.True(font.Advance(font.GlyphIndex(' ')) > 0);
        Assert.Throws<ArgumentException>(() => new StyleFont([1, 2, 3, 4]));
        byte[] cut = StyleGallery.ReadFont("Fredoka-SemiBold.ttf")[..4000]; // tables now point past the end
        Assert.Throws<ArgumentException>(() => new StyleFont(cut));
    }

    [Fact]
    public void BakesEveryAsciiCharacterAndNotesMissingOnes()
    {
        using StyleFont font = Font();
        BakedGlyphSet set = GlyphBaker.Bake(font, "label", GlyphBaker.Ascii + "\u4E2D", 18, GlyphStyle.Label(Theme), 2);
        Assert.Equal(95, set.Glyphs.Count);
        Assert.Equal([0x4E2D], set.Missing);
        Assert.Null(set.Glyphs[' '].Image);
        Assert.All(set.Glyphs.Values.Where(g => g.Codepoint != ' '), g => Assert.NotNull(g.Image));
        Assert.True(set.CapHeight > 0 && set.CapHeight < set.Ascent);
    }

    [Fact]
    public void AdvancesAndKerningMatchTheFont()
    {
        using StyleFont font = Font();
        const float size = 20, scale = 2;
        BakedGlyphSet set = GlyphBaker.Bake(font, "t", "AVTo HELLO", size, GlyphStyle.Ink(Theme), scale);
        float units = size / font.UnitsPerEm;
        float a = font.Advance(font.GlyphIndex('A')) * units, v = font.Advance(font.GlyphIndex('V')) * units;
        float kern = font.Kerning(font.GlyphIndex('A'), font.GlyphIndex('V')) * units;
        Assert.True(kern < 0, "Fredoka kerns A and V together.");
        Assert.Equal(a + v + kern, StyleText.Measure(set, "AV"), 3);
        float hello = "HELLO".Sum(c => font.Advance(font.GlyphIndex(c)) * units);
        float helloKerning = "HELLO".Zip("HELLO"[1..]).Sum(p => font.Kerning(font.GlyphIndex(p.First), font.GlyphIndex(p.Second)) * units);
        Assert.Equal(hello + helloKerning, StyleText.Measure(set, "HELLO"), 3);
        Assert.Equal(StyleText.Measure(set, "?"), StyleText.Measure(set, "\u4E2D")); // drawn as "?" if baked, else skipped
    }

    [Fact]
    public void SameInputsGiveIdenticalGlyphs()
    {
        using StyleFont font = Font();
        BakedGlyphSet first = GlyphBaker.Bake(font, "n", "0123456789", 24, GlyphStyle.Colored(Theme, StyleRole.Fire), 2);
        BakedGlyphSet second = GlyphBaker.Bake(font, "n", "0123456789", 24, GlyphStyle.Colored(Theme, StyleRole.Fire), 2);
        foreach (int c in first.Glyphs.Keys)
        {
            Assert.True(first.Glyphs[c].Image!.Pixels.SequenceEqual(second.Glyphs[c].Image!.Pixels));
        }
    }

    [Fact]
    public void OutlineGrowsTheGlyphOutwards()
    {
        using StyleFont font = Font();
        BakedGlyphSet plain = GlyphBaker.Bake(font, "p", "I", 30, GlyphStyle.Ink(Theme), 1);
        BakedGlyphSet outlined = GlyphBaker.Bake(font, "o", "I", 30, GlyphStyle.Label(Theme) with { ShadowColor = default }, 1);
        Assert.True(Ink(outlined.Glyphs['I'].Image!) > Ink(plain.Glyphs['I'].Image!) * 1.3f);
        Assert.Equal(plain.Glyphs['I'].Advance, outlined.Glyphs['I'].Advance);
    }

    [Fact]
    public void TextCommandsFollowThePen()
    {
        using StyleFont font = Font();
        BakedGlyphSet set = GlyphBaker.Bake(font, "t", "Hi !", 20, GlyphStyle.Ink(Theme), 1);
        IReadOnlyList<DrawCommand> commands = StyleText.Commands(set, "Hi !", 10, 40);
        Assert.Equal(3, commands.Count); // the space draws nothing
        var first = Assert.IsType<ImageCommand>(commands[0]);
        Assert.Equal(10 + set.Glyphs['H'].OffsetX, first.Bounds.X, 3);
        Assert.Equal(40 + set.Glyphs['H'].OffsetY, first.Bounds.Y, 3);
        var centred = StyleText.Commands(set, "Hi", new DrawRect(0, 0, 100, 40));
        float left = ((ImageCommand)centred[0]).Bounds.X - set.Glyphs['H'].OffsetX;
        Assert.Equal((100 - StyleText.Measure(set, "Hi")) / 2, left, 3);
    }

    [Fact]
    public void AtlasCarriesGlyphSets()
    {
        StyleAtlas atlas = StyleAtlas.Bake(StyleGallery.Document, StyleGallery.ReadFont);
        Assert.Equal(StyleGallery.Document.Text!.Count * StyleGallery.Document.Scales.Count, atlas.GlyphSets.Count);
        byte[] bytes = atlas.ToBytes();
        StyleAtlas read = StyleAtlas.Read(bytes);
        Assert.Equal(bytes, read.ToBytes());
        Assert.True(read.TryGetGlyphSet("label", 2, out BakedGlyphSet fromFile));
        Assert.True(atlas.TryGetGlyphSet("label", 2, out BakedGlyphSet baked));
        Assert.Equal(baked.Kerning, fromFile.Kerning);
        Assert.Equal(baked.CapHeight, fromFile.CapHeight);
        foreach (BakedGlyph glyph in baked.Glyphs.Values)
        {
            BakedGlyph other = fromFile.Glyphs[glyph.Codepoint];
            Assert.Equal((glyph.OffsetX, glyph.OffsetY, glyph.Advance), (other.OffsetX, other.OffsetY, other.Advance));
            Assert.Equal(glyph.Image?.Pixels.ToArray(), other.Image?.Pixels.ToArray());
        }

        Assert.False(read.TryGetGlyphSet("nope", 1, out _));
    }

    [Fact]
    public void OlderAtlasVersionsStillRead()
    {
        // Version 3 = version 2 plus a 32 byte source hash after the header's first 8 bytes; version 1 = version 2
        // without the glyph set count (0 here) before the pixels.
        byte[] v3 = StyleAtlas.Bake(StyleDocument.Starter).ToBytes();
        StyleAtlas current = StyleAtlas.Read(v3);
        byte[] v2 = [.. v3[..8], .. v3[40..]];
        v2[4] = 2;
        int at = 20 + current.Entries.Count * 50 + 4; // after the glyph set count, in version 2
        byte[] v1 = [.. v2[..(at - 4)], .. v2[at..]];
        v1[4] = 1;
        foreach (byte[] old in (byte[][])[v2, v1])
        {
            StyleAtlas read = StyleAtlas.Read(old);
            Assert.Equal(current.Entries, read.Entries);
            Assert.Empty(read.GlyphSets);
            Assert.Empty(read.SourceHash);
        }
    }

    [Fact]
    public void StyleFileWithFontsRoundTrips()
    {
        string json = StyleJson.Write(StyleGallery.Document);
        Assert.Contains("\"license\": \"OFL-1.1\"", json);
        StyleDocument read = StyleJson.Read(json);
        Assert.Equal(StyleGallery.Document.Fonts, read.Fonts);
        Assert.Equal(StyleGallery.Document.Text, read.Text);
        Assert.Equal(json, StyleJson.Write(read));
        Assert.DoesNotContain("\"fonts\"", StyleJson.Write(StyleDocument.Starter)); // left out when there are none
        Assert.Throws<InvalidOperationException>(() => StyleAtlas.Bake(StyleGallery.Document));
        Assert.Throws<InvalidOperationException>(() => StyleAtlas.Bake(StyleGallery.Document with
        {
            Text = [new StyleGlyphSetEntry("x", "Unlisted", 12)],
        }, StyleGallery.ReadFont));
    }

    [Fact]
    public void RendererDrawsTextAspectsInsideThePadding()
    {
        using StyleFont font = Font();
        BakedGlyphSet set = GlyphBaker.Bake(font, "t", "Go", 20, GlyphStyle.Ink(Theme), 1);
        var element = new ArrangedElement("b", "b", new DrawRect(0, 0, 100, 40), new ElementOptions
        {
            Layout = new ElementLayout(Padding: 10),
            PaintAspects = [new StyleTextAspect(set, "Go", StyleTextAlign.Start)],
        });
        IReadOnlyList<DrawCommand> commands = new StyleAspectRenderer().CreateTextCommands(element);
        Assert.Equal(2, commands.Count);
        Assert.Equal(10 + set.Glyphs['G'].OffsetX, ((ImageCommand)commands[0]).Bounds.X, 3);
    }

    private static long Ink(PixelImage image)
    {
        long sum = 0;
        ReadOnlySpan<byte> px = image.Pixels;
        for (int i = 3; i < px.Length; i += 4)
        {
            sum += px[i];
        }

        return sum;
    }
}
