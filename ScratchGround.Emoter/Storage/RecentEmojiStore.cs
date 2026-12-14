using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScratchGround.Emoter.Storage;

internal sealed class RecentEmojiDocument
{
    public List<string>? Recents { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(RecentEmojiDocument))]
[JsonSerializable(typeof(EmoterSettingsDocument))]
internal sealed partial class EmoterJsonContext : JsonSerializerContext;

internal sealed class RecentEmojiStore
{
    public const int DefaultMaxCount = 32;

    private readonly string filePath;
    private readonly int maxCount;
    private readonly List<string> items = [];

    public RecentEmojiStore(string? filePath = null, int maxCount = DefaultMaxCount)
    {
        if (maxCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxCount), "Max count must be positive.");
        }

        this.filePath = string.IsNullOrWhiteSpace(filePath) ? GetDefaultFilePath() : filePath;
        this.maxCount = maxCount;
    }

    public string FilePath => filePath;

    public int MaxCount => maxCount;

    public IReadOnlyList<string> Items => items;

    public static string GetDefaultFilePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "ScratchGround", "Emoter", "recents.json");
    }

    public void Load()
    {
        items.Clear();

        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            RecentEmojiDocument? document = JsonSerializer.Deserialize(json, EmoterJsonContext.Default.RecentEmojiDocument);
            if (document?.Recents is null)
            {
                return;
            }

            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (string? glyph in document.Recents)
            {
                if (string.IsNullOrWhiteSpace(glyph))
                {
                    continue;
                }

                if (seen.Add(glyph))
                {
                    items.Add(glyph);
                    if (items.Count >= maxCount)
                    {
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            items.Clear();
        }
    }

    public void Record(string glyph)
    {
        if (string.IsNullOrWhiteSpace(glyph))
        {
            return;
        }

        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (string.Equals(items[i], glyph, StringComparison.Ordinal))
            {
                items.RemoveAt(i);
            }
        }

        items.Insert(0, glyph);
        if (items.Count > maxCount)
        {
            items.RemoveRange(maxCount, items.Count - maxCount);
        }

        Save();
    }

    public void Save()
    {
        try
        {
            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            RecentEmojiDocument document = new()
            {
                Recents = [.. items]
            };

            string json = JsonSerializer.Serialize(document, EmoterJsonContext.Default.RecentEmojiDocument);
            File.WriteAllText(filePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore persistence errors so emoji insertion is never blocked by disk issues.
        }
    }
}
