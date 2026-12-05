using System.Text.Json;

namespace ScratchGround.Designer.Persistence;

internal sealed record RecentProjectEntry(
    string ProjectPath,
    string Name,
    DateTimeOffset LastOpenedUtc);

internal sealed class RecentProjectsStore
{
    private const int MaxEntries = 10;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string storagePath;

    internal RecentProjectsStore(string? storagePath = null)
    {
        this.storagePath = string.IsNullOrWhiteSpace(storagePath)
            ? GetDefaultStoragePath()
            : storagePath;
    }

    internal string StoragePath => storagePath;

    internal IReadOnlyList<RecentProjectEntry> Load()
    {
        try
        {
            if (!File.Exists(storagePath))
            {
                return Array.Empty<RecentProjectEntry>();
            }

            string json = File.ReadAllText(storagePath);
            List<RecentProjectEntry>? parsed = JsonSerializer.Deserialize<List<RecentProjectEntry>>(json, SerializerOptions);
            if (parsed is null || parsed.Count == 0)
            {
                return Array.Empty<RecentProjectEntry>();
            }

            return parsed
                .Where(e => !string.IsNullOrWhiteSpace(e.ProjectPath))
                .OrderByDescending(e => e.LastOpenedUtc)
                .Take(MaxEntries)
                .ToArray();
        }
        catch
        {
            return Array.Empty<RecentProjectEntry>();
        }
    }

    internal IReadOnlyList<RecentProjectEntry> RecordProject(string projectPath, DateTimeOffset? timestampUtc = null)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return Load();
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(projectPath);
        }
        catch
        {
            fullPath = projectPath;
        }

        string name = Path.GetFileNameWithoutExtension(fullPath);
        if (string.IsNullOrWhiteSpace(name))
        {
            name = fullPath;
        }

        List<RecentProjectEntry> entries = Load()
            .Where(e => !string.Equals(e.ProjectPath, fullPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        entries.Insert(0, new RecentProjectEntry(fullPath, name, timestampUtc ?? DateTimeOffset.UtcNow));
        if (entries.Count > MaxEntries)
        {
            entries.RemoveRange(MaxEntries, entries.Count - MaxEntries);
        }

        Save(entries);
        return entries;
    }

    internal IReadOnlyList<RecentProjectEntry> RemoveProject(string projectPath)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            return Load();
        }

        List<RecentProjectEntry> entries = Load()
            .Where(e => !string.Equals(e.ProjectPath, projectPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        Save(entries);
        return entries;
    }

    private void Save(IReadOnlyList<RecentProjectEntry> entries)
    {
        try
        {
            string? dir = Path.GetDirectoryName(storagePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(entries, SerializerOptions);
            File.WriteAllText(storagePath, json);
        }
        catch
        {
            // Persisting recent projects is best-effort and must never crash the designer.
        }
    }

    private static string GetDefaultStoragePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "ScratchGround.Designer", "recent-projects.json");
    }
}
