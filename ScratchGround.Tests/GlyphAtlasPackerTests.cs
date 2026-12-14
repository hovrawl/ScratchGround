using Xunit;

namespace ScratchGround.Tests;

public sealed class GlyphAtlasPackerTests
{
    [Fact]
    public void TryAllocate_PacksUniformCatalogAcrossFewPagesWithoutOverlap()
    {
        var packer = new GlyphAtlasPacker(pageWidth: 1024, pageHeight: 1024, padding: 1, maxPages: 16);
        var slotsByPage = new Dictionary<int, List<GlyphAtlasSlot>>();

        for (int i = 0; i < 1923; i++)
        {
            Assert.True(packer.TryAllocate(40, 37, out GlyphAtlasSlot slot));
            Assert.True(slot.X >= 1);
            Assert.True(slot.Y >= 1);
            Assert.True(slot.X + slot.Width + 1 <= 1024);
            Assert.True(slot.Y + slot.Height + 1 <= 1024);

            if (!slotsByPage.TryGetValue(slot.PageIndex, out List<GlyphAtlasSlot>? pageSlots))
            {
                pageSlots = [];
                slotsByPage[slot.PageIndex] = pageSlots;
            }

            pageSlots.Add(slot);
        }

        Assert.Equal(1923, packer.AllocatedSlots);
        Assert.InRange(packer.PageCount, 1, 4);

        // Verify no two slots on the same page overlap (including the 1px padding separation).
        foreach (List<GlyphAtlasSlot> pageSlots in slotsByPage.Values)
        {
            for (int i = 0; i < pageSlots.Count; i++)
            {
                GlyphAtlasSlot a = pageSlots[i];
                for (int j = i + 1; j < pageSlots.Count; j++)
                {
                    GlyphAtlasSlot b = pageSlots[j];
                    bool separated =
                        a.X + a.Width + 1 <= b.X ||
                        b.X + b.Width + 1 <= a.X ||
                        a.Y + a.Height + 1 <= b.Y ||
                        b.Y + b.Height + 1 <= a.Y;
                    Assert.True(separated, $"Slots {a} and {b} overlapped.");
                }
            }
        }
    }

    [Fact]
    public void TryAllocate_RespectsMaxPagesAndClearResetsState()
    {
        var packer = new GlyphAtlasPacker(pageWidth: 64, pageHeight: 64, padding: 1, maxPages: 1);

        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot first));
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot second));
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot third));
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot fourth));
        Assert.Equal(0, first.PageIndex);
        Assert.Equal(0, second.PageIndex);
        Assert.Equal(0, third.PageIndex);
        Assert.Equal(0, fourth.PageIndex);

        // Page is full and maxPages == 1.
        Assert.False(packer.TryAllocate(30, 30, out _));
        Assert.Equal(1, packer.PageCount);
        Assert.Equal(4, packer.AllocatedSlots);

        packer.Clear();
        Assert.Equal(0, packer.PageCount);
        Assert.Equal(0, packer.AllocatedSlots);
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot afterClear));
        Assert.Equal(0, afterClear.PageIndex);
    }

    [Fact]
    public void TryAllocateOnPage_FillsOnlyRequestedPage()
    {
        var packer = new GlyphAtlasPacker(pageWidth: 64, pageHeight: 64, padding: 1, maxPages: 2);
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot first));
        Assert.Equal(0, first.PageIndex);

        Assert.True(packer.TryAllocateOnPage(0, 30, 30, out GlyphAtlasSlot second));
        Assert.True(packer.TryAllocateOnPage(0, 30, 30, out GlyphAtlasSlot third));
        Assert.True(packer.TryAllocateOnPage(0, 30, 30, out GlyphAtlasSlot fourth));
        Assert.Equal(0, second.PageIndex);
        Assert.Equal(0, third.PageIndex);
        Assert.Equal(0, fourth.PageIndex);

        // Page 0 is now full, so TryAllocateOnPage(0, ...) returns false without creating page 1.
        Assert.False(packer.TryAllocateOnPage(0, 30, 30, out _));
        Assert.Equal(1, packer.PageCount);

        // General TryAllocate opens page 1.
        Assert.True(packer.TryAllocate(30, 30, out GlyphAtlasSlot onPageOne));
        Assert.Equal(1, onPageOne.PageIndex);
        Assert.Equal(2, packer.PageCount);
    }

    [Fact]
    public void TryAllocate_RejectsNonPositiveOrOversizedDimensions()
    {
        var packer = new GlyphAtlasPacker(pageWidth: 64, pageHeight: 64, padding: 2, maxPages: 2);

        Assert.False(packer.TryAllocate(0, 10, out _));
        Assert.False(packer.TryAllocate(10, -1, out _));
        Assert.False(packer.TryAllocate(61, 10, out _)); // 61 + 4 > 64
        Assert.False(packer.TryAllocate(10, 61, out _));
        Assert.True(packer.TryAllocate(60, 60, out GlyphAtlasSlot exactFit));
        Assert.Equal(new GlyphAtlasSlot(0, 2, 2, 60, 60), exactFit);
    }

    [Fact]
    public void RenderCommandBuffer_AndAspectRenderer_PreserveCacheBitmapFlag()
    {
        var style = new TextStyle("Segoe UI Emoji", 20);
        var color = new DrawColor(1, 1, 1);
        var element = new ArrangedElement(
            Id: "cell",
            Path: "cell",
            Bounds: new DrawRect(0, 0, 39, 36),
            Options: new ElementOptions
            {
                Text = new ElementText("🔥", style, color, Wrap: false, CacheBitmap: true)
            });

        var aspectRenderer = new ElementAspectRenderer();
        IReadOnlyList<DrawCommand> commands = aspectRenderer.CreateTextCommands(element);
        TextBoxCommand textBox = Assert.Single(commands.OfType<TextBoxCommand>());
        Assert.True(textBox.CacheBitmap);
        Assert.False(textBox.Wrap);

        var buffer = new RenderCommandBuffer();
        buffer.Encode([
            textBox,
            new TextBoxCommand("plain", style, new DrawRect(0, 0, 50, 20), Wrap: true, color, CacheBitmap: false)
        ]);

        Assert.Equal(2, buffer.Count);
        Assert.True(buffer.Commands[0].CacheBitmap);
        Assert.False(buffer.Commands[0].Wrap);
        Assert.False(buffer.Commands[1].CacheBitmap);
        Assert.True(buffer.Commands[1].Wrap);
    }
}
