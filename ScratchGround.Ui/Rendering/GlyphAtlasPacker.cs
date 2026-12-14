namespace ScratchGround;

internal readonly record struct GlyphAtlasSlot(
    int PageIndex,
    int X,
    int Y,
    int Width,
    int Height);

/// <summary>
/// Pure multi-page 2D shelf packer for fixed-size texture atlas pages.
/// Keeps a configurable pixel padding border around each slot to prevent texture filtering bleed.
/// </summary>
internal sealed class GlyphAtlasPacker
{
    private const int MaxShelfWastePixels = 8;

    private sealed class Shelf(int y, int height, int nextX)
    {
        public int Y { get; } = y;
        public int Height { get; } = height;
        public int NextX { get; set; } = nextX;
    }

    private sealed class Page(int initialY)
    {
        public List<Shelf> Shelves { get; } = [];
        public int NextY { get; set; } = initialY;
    }

    private readonly List<Page> pages = [];

    public GlyphAtlasPacker(int pageWidth = 1024, int pageHeight = 1024, int padding = 1, int maxPages = 16)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageHeight);
        ArgumentOutOfRangeException.ThrowIfNegative(padding);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPages);

        PageWidth = pageWidth;
        PageHeight = pageHeight;
        Padding = padding;
        MaxPages = maxPages;
    }

    public int PageWidth { get; }

    public int PageHeight { get; }

    public int Padding { get; }

    public int MaxPages { get; }

    public int PageCount => pages.Count;

    public int AllocatedSlots { get; private set; }

    public void Clear()
    {
        pages.Clear();
        AllocatedSlots = 0;
    }

    public bool TryAllocateOnPage(int pageIndex, int width, int height, out GlyphAtlasSlot slot)
    {
        if (pageIndex < 0 || pageIndex >= pages.Count ||
            width <= 0 || height <= 0 ||
            width + Padding * 2 > PageWidth ||
            height + Padding * 2 > PageHeight)
        {
            slot = default;
            return false;
        }

        Page page = pages[pageIndex];
        for (int shelfIndex = page.Shelves.Count - 1; shelfIndex >= 0; shelfIndex--)
        {
            Shelf shelf = page.Shelves[shelfIndex];
            if (height <= shelf.Height &&
                shelf.Height - height <= MaxShelfWastePixels &&
                shelf.NextX + width + Padding <= PageWidth)
            {
                slot = new GlyphAtlasSlot(pageIndex, shelf.NextX, shelf.Y, width, height);
                shelf.NextX += width + Padding;
                AllocatedSlots++;
                return true;
            }
        }

        if (page.NextY + height + Padding <= PageHeight)
        {
            int y = page.NextY;
            var shelf = new Shelf(y, height, Padding + width + Padding);
            page.Shelves.Add(shelf);
            page.NextY = y + height + Padding;
            slot = new GlyphAtlasSlot(pageIndex, Padding, y, width, height);
            AllocatedSlots++;
            return true;
        }

        slot = default;
        return false;
    }

    public bool TryAllocate(int width, int height, out GlyphAtlasSlot slot)
    {
        if (width <= 0 || height <= 0 ||
            width + Padding * 2 > PageWidth ||
            height + Padding * 2 > PageHeight)
        {
            slot = default;
            return false;
        }

        // Search existing pages from newest to oldest for a compatible shelf.
        for (int pageIndex = pages.Count - 1; pageIndex >= 0; pageIndex--)
        {
            Page page = pages[pageIndex];
            for (int shelfIndex = page.Shelves.Count - 1; shelfIndex >= 0; shelfIndex--)
            {
                Shelf shelf = page.Shelves[shelfIndex];
                if (height <= shelf.Height &&
                    shelf.Height - height <= MaxShelfWastePixels &&
                    shelf.NextX + width + Padding <= PageWidth)
                {
                    slot = new GlyphAtlasSlot(pageIndex, shelf.NextX, shelf.Y, width, height);
                    shelf.NextX += width + Padding;
                    AllocatedSlots++;
                    return true;
                }
            }
        }

        // Try opening a new shelf on an existing page (newest first).
        for (int pageIndex = pages.Count - 1; pageIndex >= 0; pageIndex--)
        {
            Page page = pages[pageIndex];
            if (page.NextY + height + Padding <= PageHeight)
            {
                int y = page.NextY;
                var shelf = new Shelf(y, height, Padding + width + Padding);
                page.Shelves.Add(shelf);
                page.NextY = y + height + Padding;
                slot = new GlyphAtlasSlot(pageIndex, Padding, y, width, height);
                AllocatedSlots++;
                return true;
            }
        }

        // Allocate a fresh page if within the VRAM page budget.
        if (pages.Count >= MaxPages)
        {
            slot = default;
            return false;
        }

        var newPage = new Page(Padding);
        int newPageIndex = pages.Count;
        pages.Add(newPage);

        var firstShelf = new Shelf(Padding, height, Padding + width + Padding);
        newPage.Shelves.Add(firstShelf);
        newPage.NextY = Padding + height + Padding;
        slot = new GlyphAtlasSlot(newPageIndex, Padding, Padding, width, height);
        AllocatedSlots++;
        return true;
    }
}
