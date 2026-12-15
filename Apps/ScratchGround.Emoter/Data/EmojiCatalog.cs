using System.Reflection;
using System.Text;

namespace ScratchGround.Emoter.Data;

internal sealed class EmojiCatalog
{
    private const string EmbeddedResourceName = "ScratchGround.Emoter.Data.cldr-emojis.tsv";

    private static readonly Lazy<EmojiCatalog> DefaultCatalog = new(LoadEmbedded);

    private readonly EmojiEntry[] entries;
    private readonly Dictionary<string, EmojiEntry> byGlyph;

    public EmojiCatalog(IReadOnlyList<EmojiEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        EmojiEntry[] copy = new EmojiEntry[entries.Count];
        Dictionary<string, EmojiEntry> map = new(entries.Count, StringComparer.Ordinal);
        int count = 0;

        for (int i = 0; i < entries.Count; i++)
        {
            EmojiEntry entry = entries[i];
            if (string.IsNullOrEmpty(entry.Glyph) || string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            if (map.TryAdd(entry.Glyph, entry))
            {
                copy[count++] = entry;
            }
        }

        if (count != copy.Length)
        {
            Array.Resize(ref copy, count);
        }

        this.entries = copy;
        byGlyph = map;
    }

    public static EmojiCatalog Default => DefaultCatalog.Value;

    public IReadOnlyList<EmojiEntry> Entries => entries;

    public bool TryGetByGlyph(string glyph, out EmojiEntry entry)
    {
        if (string.IsNullOrEmpty(glyph))
        {
            entry = null!;
            return false;
        }

        return byGlyph.TryGetValue(glyph, out entry!);
    }

    public EmojiCatalog Filter(Func<EmojiEntry, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        List<EmojiEntry> kept = new(entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            if (predicate(entries[i]))
            {
                kept.Add(entries[i]);
            }
        }

        return kept.Count == entries.Length ? this : new EmojiCatalog(kept);
    }

    public static EmojiCatalog LoadEmbedded()
    {
        Assembly assembly = typeof(EmojiCatalog).Assembly;
        using Stream stream = assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException($"Embedded emoji catalog resource '{EmbeddedResourceName}' was not found.");
        using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(reader);
    }

    public static EmojiCatalog Parse(TextReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        List<EmojiEntry> list = new(2048);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line) || line[0] == '#')
            {
                continue;
            }

            int tab1 = line.IndexOf('\t');
            if (tab1 <= 0)
            {
                continue;
            }

            int tab2 = line.IndexOf('\t', tab1 + 1);
            if (tab2 <= tab1 + 1)
            {
                continue;
            }

            int tab3 = line.IndexOf('\t', tab2 + 1);
            string glyph = line[..tab1].Trim();
            string name = line[(tab1 + 1)..tab2].Trim();
            string keywordsRaw = tab3 >= 0 ? line[(tab2 + 1)..tab3] : line[(tab2 + 1)..];
            string category = tab3 >= 0 ? line[(tab3 + 1)..].Trim() : string.Empty;

            if (glyph.Length == 0 || name.Length == 0)
            {
                continue;
            }

            string[] keywords = ParseKeywords(keywordsRaw);
            list.Add(new EmojiEntry(glyph, name, keywords, category));
        }

        return new EmojiCatalog(list);
    }

    private static string[] ParseKeywords(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        string[] parts = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? [] : parts;
    }
}
