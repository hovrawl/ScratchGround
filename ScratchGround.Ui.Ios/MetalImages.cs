namespace ScratchGround;

/// <summary>The textures <see cref="MetalImages"/> fills, by number.</summary>
internal interface IMetalTextures
{
    int Create(int width, int height);

    void Write(int texture, int x, int y, PixelImage image);

    /// <summary>Lets a texture go. Frames already on their way to the screen still hold it.</summary>
    void Release(int texture);
}

/// <summary>
/// Keeps the frame's images on the graphics chip. Small ones share big pages, so a painted interface made of hundreds
/// of pieces draws in a few calls; large ones and ones that change get a texture each.
/// </summary>
/// <remarks>
/// A page is only ever added to: a place that an earlier frame may still be reading is never written over. When the
/// pages are full, all of them are dropped and the images in use go into new ones at the next frame.
/// </remarks>
internal sealed class MetalImages(IMetalTextures textures, int pageSize = 2048, int maxPages = 4) : IMetalImages
{
    // Larger than this and an image has a texture to itself. A long line of text still shares.
    private const int WidestShared = 1024;
    private const int TallestShared = 512;

    // How many frames an image with a texture of its own may go undrawn before the texture is released.
    private const int KeptFrames = 240;

    private readonly Dictionary<object, Entry> entries = new(ReferenceEqualityComparer.Instance);
    private readonly GlyphAtlasPacker packer = new(pageSize, pageSize, padding: 1, maxPages);
    private readonly List<int> pages = [];
    private bool full;
    private long frame;

    internal int Pages => pages.Count;

    internal void BeginFrame()
    {
        frame++;
        if (full)
        {
            full = false;
            packer.Clear();
            foreach (int page in pages)
            {
                textures.Release(page);
            }

            pages.Clear();
            foreach ((object key, Entry entry) in entries.ToArray())
            {
                if (!entry.Own)
                {
                    entries.Remove(key);
                }
            }
        }

        if (frame % KeptFrames == 0)
        {
            foreach ((object key, Entry entry) in entries.ToArray())
            {
                if (entry.Own && frame - entry.LastFrame > KeptFrames)
                {
                    entries.Remove(key);
                    textures.Release(entry.Slot.Texture);
                }
            }
        }
    }

    public MetalImageSlot Prepare(PixelImage image)
    {
        if (entries.TryGetValue(image.CacheKey, out Entry? entry))
        {
            entry.LastFrame = frame;
            if (entry.Version == image.Version && entry.Slot.Width == image.Width && entry.Slot.Height == image.Height)
            {
                return entry.Slot;
            }

            // New pixels: a new texture, because the frame before may still be reading the old one.
            if (entry.Own)
            {
                textures.Release(entry.Slot.Texture);
            }
        }

        // An image from a PixelSurface has a version above 0, and expects to change.
        bool shared = image.Version == 0 && image.Width <= WidestShared && image.Height <= TallestShared;
        MetalImageSlot slot = default;
        if (shared && !full && packer.TryAllocate(image.Width, image.Height, out GlyphAtlasSlot place))
        {
            while (pages.Count <= place.PageIndex)
            {
                pages.Add(textures.Create(pageSize, pageSize));
            }

            slot = new MetalImageSlot(pages[place.PageIndex], place.X, place.Y, image.Width, image.Height);
        }
        else
        {
            full |= shared;
            shared = false;
            slot = new MetalImageSlot(textures.Create(image.Width, image.Height), 0, 0, image.Width, image.Height);
        }

        textures.Write(slot.Texture, slot.X, slot.Y, image);
        entries[image.CacheKey] = new Entry(slot, !shared, image.Version) { LastFrame = frame };
        return slot;
    }

    private sealed class Entry(MetalImageSlot slot, bool own, ulong version)
    {
        public MetalImageSlot Slot { get; } = slot;
        public bool Own { get; } = own;
        public ulong Version { get; } = version;
        public long LastFrame { get; set; }
    }
}
