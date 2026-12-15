using System.Text.Json;

namespace ScratchGround.Emoter.Storage;

internal enum EmoterThemePreference
{
    System,
    Light,
    Dark
}

internal sealed class EmoterSettingsDocument
{
    public bool KeepOpen { get; set; }

    public string? Theme { get; set; }
}

internal sealed class EmoterSettingsStore
{
    private readonly string filePath;

    public EmoterSettingsStore(string? filePath = null)
    {
        this.filePath = string.IsNullOrWhiteSpace(filePath) ? GetDefaultFilePath() : filePath;
    }

    public string FilePath => filePath;

    public bool KeepOpen { get; private set; }

    public EmoterThemePreference Theme { get; private set; } = EmoterThemePreference.System;

    public static string GetDefaultFilePath()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "ScratchGround", "Emoter", "settings.json");
    }

    public void Load()
    {
        KeepOpen = false;
        Theme = EmoterThemePreference.System;

        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            EmoterSettingsDocument? document = JsonSerializer.Deserialize(json, EmoterJsonContext.Default.EmoterSettingsDocument);
            if (document is null)
            {
                return;
            }

            KeepOpen = document.KeepOpen;
            if (!string.IsNullOrWhiteSpace(document.Theme) &&
                Enum.TryParse(document.Theme, ignoreCase: true, out EmoterThemePreference parsedTheme))
            {
                Theme = parsedTheme;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            KeepOpen = false;
            Theme = EmoterThemePreference.System;
        }
    }

    public void SetKeepOpen(bool keepOpen)
    {
        if (KeepOpen == keepOpen)
        {
            return;
        }

        KeepOpen = keepOpen;
        Save();
    }

    public void SetTheme(EmoterThemePreference theme)
    {
        if (Theme == theme)
        {
            return;
        }

        Theme = theme;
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

            EmoterSettingsDocument document = new()
            {
                KeepOpen = KeepOpen,
                Theme = Theme.ToString()
            };

            string json = JsonSerializer.Serialize(document, EmoterJsonContext.Default.EmoterSettingsDocument);
            File.WriteAllText(filePath, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore persistence errors so settings interaction never crashes the picker.
        }
    }
}
