namespace ScratchGround;

/// <summary>
/// The browser's copies of the frame's images. An image's pixels cross into JavaScript once per version, converted
/// from premultiplied BGRA (what <see cref="PixelImage"/> holds) to the straight RGBA that <c>ImageData</c> takes;
/// after that it is drawn by id. Images not drawn for a while are released.
/// </summary>
internal sealed class BrowserImageCache(BrowserUiHost host) : IBrowserImageCache
{
    private const int MaxImages = 256;

    private readonly Dictionary<object, Entry> entries = new(ReferenceEqualityComparer.Instance);
    private int nextId;
    private long frame;

    public void BeginFrame() => frame++;

    public int Prepare(PixelImage image)
    {
        if (entries.TryGetValue(image.CacheKey, out Entry? entry))
        {
            entry.LastFrame = frame;
            if (entry.Version == image.Version && entry.Width == image.Width && entry.Height == image.Height)
            {
                return entry.Id;
            }

            Upload(entry.Id, image);
            entry.Version = image.Version;
            entry.Width = image.Width;
            entry.Height = image.Height;
            return entry.Id;
        }

        var created = new Entry(++nextId, image.Version, image.Width, image.Height) { LastFrame = frame };
        Upload(created.Id, image);
        entries[image.CacheKey] = created;
        return created.Id;
    }

    public void EndFrame()
    {
        if (entries.Count <= MaxImages)
        {
            return;
        }

        foreach (KeyValuePair<object, Entry> pair in entries.Where(pair => pair.Value.LastFrame < frame).ToList())
        {
            entries.Remove(pair.Key);
            host.ReleaseImage(pair.Value.Id);
        }
    }

    private void Upload(int imageId, PixelImage image)
    {
        byte[] rgba = new byte[image.Width * image.Height * 4];
        ToStraightRgba(image.Pixels, rgba);
        host.UploadImage(imageId, image.Width, image.Height, rgba);
    }

    /// <summary>Converts premultiplied BGRA to straight (unpremultiplied) RGBA.</summary>
    internal static void ToStraightRgba(ReadOnlySpan<byte> premultipliedBgra, Span<byte> rgba)
    {
        for (int i = 0; i + 3 < premultipliedBgra.Length; i += 4)
        {
            byte alpha = premultipliedBgra[i + 3];
            if (alpha == 0)
            {
                rgba[i] = rgba[i + 1] = rgba[i + 2] = rgba[i + 3] = 0;
                continue;
            }

            if (alpha == 255)
            {
                rgba[i] = premultipliedBgra[i + 2];
                rgba[i + 1] = premultipliedBgra[i + 1];
                rgba[i + 2] = premultipliedBgra[i];
            }
            else
            {
                rgba[i] = (byte)Math.Min(255, (premultipliedBgra[i + 2] * 255 + alpha / 2) / alpha);
                rgba[i + 1] = (byte)Math.Min(255, (premultipliedBgra[i + 1] * 255 + alpha / 2) / alpha);
                rgba[i + 2] = (byte)Math.Min(255, (premultipliedBgra[i] * 255 + alpha / 2) / alpha);
            }

            rgba[i + 3] = alpha;
        }
    }

    private sealed class Entry(int id, ulong version, int width, int height)
    {
        public int Id { get; } = id;
        public ulong Version { get; set; } = version;
        public int Width { get; set; } = width;
        public int Height { get; set; } = height;
        public long LastFrame { get; set; }
    }
}
