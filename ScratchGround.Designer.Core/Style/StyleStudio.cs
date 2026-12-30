using System.Globalization;
using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

/// <summary>
/// The Style Studio's model: one <c>.sgstyle.json</c> file open for editing, and the theme fields the panel shows.
/// </summary>
/// <remarks>
/// <para>
/// A style file is a theme (colours by role, outline, corners, gloss, dots, shadow, sizes), the frames to bake and the
/// lettering to bake (see docs/style.md). The recipes themselves are code in ScratchGround.Style: every frame is built
/// from the theme, so editing the theme restyles every frame at once. That is why the studio edits the theme and
/// shows the frames, rather than editing frames one by one.
/// </para>
/// <para>
/// Fields are named by strings (<see cref="FieldIds"/>) so the Designer's text fields can carry them, and
/// <see cref="TrySetField"/> parses and clamps what was typed. Every change bumps <see cref="Revision"/>, which the
/// gallery uses to know its painted frames are stale.
/// </para>
/// </remarks>
internal sealed class StyleStudio
{
    /// <summary>The roles in the order the panel lists them.</summary>
    internal static readonly StyleRole[] Roles = Enum.GetValues<StyleRole>();

    /// <summary>The tones of a role, in the order the panel lists them.</summary>
    internal static readonly string[] Tones = ["light", "base", "dark"];

    /// <summary>The theme's number fields: id, label, smallest and largest value.</summary>
    internal static readonly (string Id, string Label, float Min, float Max)[] NumberFields =
    [
        ("outlineWidth", "Outline", 0, 8),
        ("cornerRadius", "Corners", 0, 40),
        ("chamfer", "Chamfer", 0, 30),
        ("slantDegrees", "Slant", -40, 40),
        ("bevel", "Bevel", 0, 1),
        ("gloss", "Gloss", 0, 1),
        ("halftonePeriod", "Dot spacing", 2, 24),
        ("halftoneDotRadius", "Dot size", 0, 6),
        ("halftoneStrength", "Dot strength", 0, 1),
        ("shadowOffsetX", "Shadow X", -12, 12),
        ("shadowOffsetY", "Shadow Y", -12, 12),
        ("shadowSoftness", "Shadow soft", 0, 12),
        ("shadowOpacity", "Shadow", 0, 1),
        ("sizeSmall", "Small", 12, 120),
        ("sizeMedium", "Medium", 12, 120),
        ("sizeLarge", "Large", 12, 120),
    ];

    /// <summary>The file's path when it came from or was saved to disk, otherwise null.</summary>
    internal string? FilePath { get; private set; }

    /// <summary>The style being edited.</summary>
    internal StyleDocument Document { get; private set; } = StyleDocument.Starter;

    /// <summary>Changes since the file was opened or saved.</summary>
    internal bool IsDirty { get; private set; }

    /// <summary>Goes up with every change, so painted previews know they are stale.</summary>
    internal int Revision { get; private set; }

    /// <summary>The role whose colours the panel shows and the gallery puts first.</summary>
    internal StyleRole SelectedRole { get; set; } = StyleRole.AccentGreen;

    /// <summary>What the panel's title row calls the file.</summary>
    internal string DisplayName => FilePath is null ? "New style (not saved)" : Path.GetFileName(FilePath);

    /// <summary>Every field id the panel shows, for syncing the text fields.</summary>
    internal static IEnumerable<string> FieldIds()
    {
        foreach ((string id, _, _, _) in NumberFields)
        {
            yield return id;
        }

        yield return "outline";
        foreach (StyleRole role in Roles)
        {
            foreach (string tone in Tones)
            {
                yield return ColorField(role, tone);
            }
        }
    }

    /// <summary>Every field id for the open style: the theme's, and each lettering set's name and size.</summary>
    internal IEnumerable<string> AllFieldIds()
    {
        foreach (string id in FieldIds())
        {
            yield return id;
        }

        for (int i = 0; i < Lettering.Count; i++)
        {
            yield return $"text:{i}:name";
            yield return $"text:{i}:size";
        }
    }

    /// <summary>The style's lettering sets.</summary>
    internal IReadOnlyList<StyleGlyphSetEntry> Lettering => Document.Text ?? [];

    /// <summary>The style's fonts.</summary>
    internal IReadOnlyList<StyleFontEntry> Fonts => Document.Fonts ?? [];

    /// <summary>The folder the style file is in, or null for a style that hasn't been saved.</summary>
    internal string? Folder => FilePath is null ? null : Path.GetDirectoryName(FilePath);

    /// <summary>Whether <see cref="Save"/> also bakes the atlas beside the style file (<see cref="AtlasPath"/>).</summary>
    internal bool BakeOnSave { get; set; } = true;

    /// <summary>Where the atlas for the open file goes: the style file's name with <c>.sgatlas</c> in place of
    /// <c>.sgstyle.json</c>, beside it; null for a style that hasn't been saved.</summary>
    internal string? AtlasPath => FilePath is null ? null : AtlasPathFor(FilePath);

    /// <summary>The reference picture shown beside the gallery, or null.</summary>
    internal string? ReferencePath { get; set; }

    /// <summary>The atlas path for a style file: <c>game.sgstyle.json</c> bakes to <c>game.sgatlas</c>.</summary>
    internal static string AtlasPathFor(string stylePath)
    {
        string name = Path.GetFileName(stylePath);
        string stem = name.EndsWith(".sgstyle.json", StringComparison.OrdinalIgnoreCase)
            ? name[..^".sgstyle.json".Length]
            : Path.GetFileNameWithoutExtension(name);
        return Path.Combine(Path.GetDirectoryName(stylePath) ?? string.Empty, stem + ".sgatlas");
    }

    /// <summary>Bakes the saved style file into its atlas, exactly as the bake command does (the same source hash, so
    /// an app's staleness check agrees).</summary>
    /// <returns>The atlas path, and how many frames and lettering sets it holds.</returns>
    /// <exception cref="InvalidOperationException">The style hasn't been saved.</exception>
    /// <exception cref="IOException">A file couldn't be read or written, such as a missing font.</exception>
    internal (string Path, int Frames, int Lettering) Bake()
    {
        string path = FilePath ?? throw new InvalidOperationException("Save the style before baking it.");
        string folder = Path.GetDirectoryName(path) ?? string.Empty;
        string json = File.ReadAllText(path);
        StyleAtlas atlas = StyleBake.Bake(json, file => File.ReadAllBytes(Path.Combine(folder, file)));
        string target = AtlasPathFor(path);
        using (FileStream output = File.Create(target))
        {
            atlas.Write(output);
        }

        return (target, atlas.Entries.Count, atlas.GlyphSets.Count);
    }

    /// <summary>The frames the bake makes, as the style file lists them.</summary>
    internal IReadOnlyList<StyleFrameEntry> BakeList => Document.Frames;

    /// <summary>Adds a frame to the bake list: the picked role's buttons, normal and pressed, at medium size.</summary>
    internal void AddFrame() => Replace(Document with
    {
        Frames = [.. Document.Frames, new StyleFrameEntry(StyleRecipeKind.Button, SelectedRole, [StyleState.Normal, StyleState.Pressed],
            [StyleSizeClass.Medium])],
    });

    /// <summary>Removes a frame from the bake list.</summary>
    internal void RemoveFrame(int index)
    {
        if (index >= 0 && index < Document.Frames.Count)
        {
            Replace(Document with { Frames = [.. Document.Frames.Where((_, i) => i != index)] });
        }
    }

    /// <summary>The states a frame can be baked in, as the bake list's button steps through them.</summary>
    internal static readonly StyleState[][] StateChoices =
    [
        [StyleState.Normal],
        [StyleState.Normal, StyleState.Pressed],
        [StyleState.Normal, StyleState.Pressed, StyleState.Disabled],
        [StyleState.Normal, StyleState.Selected],
        [StyleState.Normal, StyleState.Pressed, StyleState.Selected, StyleState.Disabled],
    ];

    /// <summary>The sizes a frame can be baked at, as the bake list's button steps through them.</summary>
    internal static readonly StyleSizeClass[][] SizeChoices =
    [
        [StyleSizeClass.Medium],
        [StyleSizeClass.Small],
        [StyleSizeClass.Large],
        [StyleSizeClass.Small, StyleSizeClass.Medium],
        [StyleSizeClass.Small, StyleSizeClass.Medium, StyleSizeClass.Large],
    ];

    /// <summary>Steps one part of a bake list entry: "recipe", "role", "states" or "sizes".</summary>
    internal void CycleFrame(int index, string what)
    {
        if (index < 0 || index >= Document.Frames.Count)
        {
            return;
        }

        StyleFrameEntry e = Document.Frames[index];
        StyleRecipeKind[] recipes = Enum.GetValues<StyleRecipeKind>();
        StyleFrameEntry next = what switch
        {
            "recipe" => e with { Recipe = recipes[(Array.IndexOf(recipes, e.Recipe) + 1) % recipes.Length] },
            "role" => e with { Role = Roles[(Array.IndexOf(Roles, e.Role) + 1) % Roles.Length] },
            "states" => e with { States = StateChoices[(Array.FindIndex(StateChoices, c => c.SequenceEqual(e.States)) + 1) % StateChoices.Length] },
            "sizes" => e with { Sizes = SizeChoices[(Array.FindIndex(SizeChoices, c => c.SequenceEqual(e.Sizes)) + 1) % SizeChoices.Length] },
            _ => e,
        };
        Replace(Document with { Frames = [.. Document.Frames.Select((x, i) => i == index ? next : x)] });
    }

    /// <summary>The field id of one tone of a role's colours.</summary>
    internal static string ColorField(StyleRole role, string tone) => $"color:{role}:{tone}";

    /// <summary>Starts a new style from the storybook starter.</summary>
    internal void New()
    {
        Document = StyleDocument.Starter;
        FilePath = null;
        IsDirty = false;
        Revision++;
    }

    /// <summary>Opens a style file. Leaves the current style as it was when the file can't be read.</summary>
    /// <param name="path">The file.</param>
    /// <param name="error">Why it couldn't be read.</param>
    /// <returns>Whether it opened.</returns>
    internal bool TryOpen(string path, out string? error)
    {
        try
        {
            Document = StyleJson.Read(File.ReadAllText(path));
            FilePath = Path.GetFullPath(path);
            IsDirty = false;
            Revision++;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException
                                       or FormatException or ArgumentException or NotSupportedException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Writes the style to <paramref name="path"/>, or to the file it came from.</summary>
    /// <param name="path">Where to write, or null for <see cref="FilePath"/>.</param>
    /// <returns>The path written.</returns>
    /// <exception cref="InvalidOperationException">There is no path to write to.</exception>
    internal string Save(string? path = null)
    {
        string target = path ?? FilePath ?? throw new InvalidOperationException("The style has no file yet.");
        string? folder = Path.GetDirectoryName(Path.GetFullPath(target));
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        File.WriteAllText(target, StyleJson.Write(Document) + Environment.NewLine);
        FilePath = Path.GetFullPath(target);
        IsDirty = false;
        return FilePath;
    }

    /// <summary>Replaces the document, as an edit.</summary>
    internal void Replace(StyleDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Document = document;
        IsDirty = true;
        Revision++;
    }

    /// <summary>The text a field shows.</summary>
    /// <param name="id">The field.</param>
    /// <returns>Its value, or an empty string for an unknown field.</returns>
    internal string FieldText(string id)
    {
        StyleTheme t = Document.Theme;
        if (id == "outline")
        {
            return FormatHex(t.Outline);
        }

        if (TryParseTextField(id, out int textIndex, out string? part))
        {
            StyleGlyphSetEntry entry = Lettering[textIndex];
            return part == "name" ? entry.Name : entry.Size.ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (TryParseColorField(id, out StyleRole role, out string? tone))
        {
            StyleRoleColors colors = t.Palette[role];
            return FormatHex(tone switch { "light" => colors.Light, "dark" => colors.Dark, _ => colors.Base });
        }

        return TryGetNumber(t, id, out float value) ? value.ToString("0.###", CultureInfo.InvariantCulture) : string.Empty;
    }

    /// <summary>Sets a field from what was typed. Numbers are clamped to the field's range; colours are #RRGGBB.</summary>
    /// <param name="id">The field.</param>
    /// <param name="text">What was typed.</param>
    /// <returns>Whether the text was understood (an unchanged value still counts).</returns>
    internal bool TrySetField(string id, string text)
    {
        if (TryParseTextField(id, out int textIndex, out string? part))
        {
            return TrySetLettering(textIndex, part!, text);
        }

        StyleTheme t = Document.Theme;
        StyleTheme? next = null;
        if (id == "outline")
        {
            if (TryParseHex(text, out DrawColor outline))
            {
                next = t with { Outline = outline };
            }
        }
        else if (TryParseColorField(id, out StyleRole role, out string? tone))
        {
            if (TryParseHex(text, out DrawColor color))
            {
                next = t with { Palette = WithColor(t.Palette, role, tone!, color) };
            }
        }
        else
        {
            int index = Array.FindIndex(NumberFields, f => f.Id == id);
            if (index >= 0 &&
                float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) && float.IsFinite(value))
            {
                (_, _, float min, float max) = NumberFields[index];
                next = WithNumber(t, id, Math.Clamp(value, min, max));
            }
        }

        if (next is null)
        {
            return false;
        }

        if (next != t)
        {
            Replace(Document with { Theme = next });
        }

        return true;
    }

    /// <summary>Where a number field's value is in its range, for its slider.</summary>
    /// <param name="id">The field.</param>
    /// <returns>0 at the smallest value, 1 at the largest; and where zero is, for a field that goes both ways.</returns>
    internal (float Fraction, float Zero) SliderPosition(string id)
    {
        int index = Array.FindIndex(NumberFields, f => f.Id == id);
        if (index < 0 || !TryGetNumber(Document.Theme, id, out float value))
        {
            return (0, 0);
        }

        (_, _, float min, float max) = NumberFields[index];
        return (Math.Clamp((value - min) / (max - min), 0, 1), Math.Clamp(-min / (max - min), 0, 1));
    }

    /// <summary>Sets a number field from its slider, to the nearest of the field's natural steps.</summary>
    /// <param name="id">The field.</param>
    /// <param name="fraction">0 for the smallest value, 1 for the largest; anything past an end is the end.</param>
    internal void SlideTo(string id, float fraction)
    {
        int index = Array.FindIndex(NumberFields, f => f.Id == id);
        if (index < 0 || !float.IsFinite(fraction))
        {
            return;
        }

        (_, _, float min, float max) = NumberFields[index];
        // Fine steps where the whole range is small: a twentieth up to 2, a quarter up to 16, then whole numbers.
        double step = max - min <= 2 ? 0.05 : max - min <= 16 ? 0.25 : 1;
        double value = Math.Round((min + Math.Clamp(fraction, 0, 1) * (double)(max - min)) / step) * step;
        TrySetField(id, Math.Round(value, 3).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Adds a lettering set in the style's first font: a 16 px label.</summary>
    /// <returns>Whether it was added (a style needs a font first).</returns>
    internal bool AddLettering()
    {
        if (Fonts.Count == 0)
        {
            return false;
        }

        string name = "text";
        for (int n = Lettering.Count + 1; Lettering.Any(e => e.Name == name); n++)
        {
            name = "text" + n;
        }

        Replace(Document with { Text = [.. Lettering, new StyleGlyphSetEntry(name, Fonts[0].Name, 16)] });
        return true;
    }

    /// <summary>Removes a lettering set.</summary>
    internal void RemoveLettering(int index)
    {
        if (index < 0 || index >= Lettering.Count)
        {
            return;
        }

        Replace(Document with { Text = [.. Lettering.Where((_, i) => i != index)] });
    }

    /// <summary>Moves a lettering set to the next look (label, coloured, ink), role or font.</summary>
    /// <param name="index">The set.</param>
    /// <param name="what">"look", "role" or "font".</param>
    internal void CycleLettering(int index, string what)
    {
        if (index < 0 || index >= Lettering.Count)
        {
            return;
        }

        StyleGlyphSetEntry e = Lettering[index];
        StyleGlyphSetEntry next = what switch
        {
            "look" => e with { Look = (StyleTextLook)(((int)e.Look + 1) % Enum.GetValues<StyleTextLook>().Length), Style = null },
            "role" => e with { Role = Roles[(Array.IndexOf(Roles, e.Role) + 1) % Roles.Length], Style = null },
            "font" when Fonts.Count > 0 => e with
            {
                Font = Fonts[(Fonts.ToList().FindIndex(f => f.Name == e.Font) + 1) % Fonts.Count].Name,
            },
            _ => e,
        };
        if (next != e)
        {
            Replace(Document with { Text = [.. Lettering.Select((x, i) => i == index ? next : x)] });
        }
    }

    /// <summary>Makes a font file the style's: it is named after the file and its path is kept relative to the style,
    /// so the style and its fonts move together.</summary>
    /// <param name="fontPath">The font file.</param>
    /// <param name="error">Why it couldn't be used.</param>
    /// <returns>Whether the style now uses it.</returns>
    internal bool TryUseFont(string fontPath, out string? error)
    {
        if (Folder is not { } folder)
        {
            error = "Save the style first, so the font's path can be kept beside it.";
            return false;
        }

        try
        {
            using var font = new StyleFont(File.ReadAllBytes(fontPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = ex.Message;
            return false;
        }

        string relative = Path.GetRelativePath(folder, fontPath).Replace('\\', '/');
        string name = FontName(fontPath);
        string license = GuessLicense(Path.GetDirectoryName(fontPath));
        StyleFontEntry entry = new(name, relative, license);
        IReadOnlyList<StyleFontEntry> fonts = Fonts.Any(f => f.Name == name)
            ? [.. Fonts.Select(f => f.Name == name ? entry : f)]
            : [.. Fonts, entry];
        Replace(Document with { Fonts = fonts, Text = Document.Text ?? [] });
        error = null;
        return true;
    }

    /// <summary>A font's name in the style, from its file name: "Fredoka-SemiBold.ttf" is "Fredoka".</summary>
    internal static string FontName(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        int dash = name.IndexOf('-');
        name = dash > 0 ? name[..dash] : name;
        int bracket = name.IndexOf('[');
        return bracket > 0 ? name[..bracket] : name;
    }

    /// <summary>The licence a font folder states: OFL when an OFL or licence text beside it says so, else "unknown"
    /// (check before shipping the font).</summary>
    internal static string GuessLicense(string? folder)
    {
        if (folder is null)
        {
            return "unknown";
        }

        try
        {
            foreach (string file in Directory.EnumerateFiles(folder))
            {
                string name = Path.GetFileName(file).ToUpperInvariant();
                if (!(name.StartsWith("OFL", StringComparison.Ordinal) || name.StartsWith("LICENSE", StringComparison.Ordinal) ||
                      name.StartsWith("LICENCE", StringComparison.Ordinal)) || new FileInfo(file).Length > 200_000)
                {
                    continue;
                }

                if (File.ReadAllText(file).Contains("SIL Open Font License", StringComparison.OrdinalIgnoreCase))
                {
                    return "OFL-1.1";
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An unreadable folder states nothing.
        }

        return "unknown";
    }

    private bool TrySetLettering(int index, string part, string text)
    {
        StyleGlyphSetEntry e = Lettering[index];
        StyleGlyphSetEntry next;
        if (part == "name")
        {
            string name = text.Trim();
            if (name.Length == 0 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ||
                Lettering.Where((_, i) => i != index).Any(x => x.Name == name))
            {
                return false;
            }

            next = e with { Name = name };
        }
        else if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float size) && float.IsFinite(size))
        {
            next = e with { Size = Math.Clamp(size, 6, 160) };
        }
        else
        {
            return false;
        }

        if (next != e)
        {
            Replace(Document with { Text = [.. Lettering.Select((x, i) => i == index ? next : x)] });
        }

        return true;
    }

    private bool TryParseTextField(string id, out int index, out string? part)
    {
        index = -1;
        part = null;
        string[] parts = id.Split(':');
        if (parts.Length != 3 || parts[0] != "text" || !int.TryParse(parts[1], out index) || index < 0 ||
            index >= Lettering.Count || parts[2] is not ("name" or "size"))
        {
            return false;
        }

        part = parts[2];
        return true;
    }

    /// <summary>Files with one of <paramref name="extensions"/> under a folder, nearest first, leaving out build output
    /// and hidden folders.</summary>
    internal static IReadOnlyList<string> FindFiles(string? folder, string[] extensions, int limit = 40)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return [];
        }

        var found = new List<string>();
        var pending = new Queue<(string Path, int Depth)>();
        pending.Enqueue((folder, 0));
        while (pending.Count > 0 && found.Count < limit)
        {
            (string current, int depth) = pending.Dequeue();
            try
            {
                found.AddRange(Directory.GetFiles(current)
                    .Where(f => extensions.Any(x => f.EndsWith(x, StringComparison.OrdinalIgnoreCase)))
                    .Order(StringComparer.OrdinalIgnoreCase));
                if (depth >= 6)
                {
                    continue;
                }

                foreach (string child in Directory.GetDirectories(current).Order(StringComparer.OrdinalIgnoreCase))
                {
                    string name = Path.GetFileName(child);
                    if (name.StartsWith('.') || name is "bin" or "obj" or "node_modules" or "artifacts")
                    {
                        continue;
                    }

                    pending.Enqueue((child, depth + 1));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A folder that can't be listed is skipped.
            }
        }

        return found.Take(limit).ToArray();
    }

    /// <summary>The style files in a project folder, nearest first, leaving out build output and hidden folders.</summary>
    /// <param name="folder">The project folder.</param>
    /// <returns>Full paths, at most 40.</returns>
    internal static IReadOnlyList<string> FindStyleFiles(string? folder) => FindFiles(folder, [".sgstyle.json"]);

    internal static string FormatHex(DrawColor c)
    {
        static int Byte(float v) => (int)MathF.Round(Math.Clamp(v, 0, 1) * 255);
        return $"#{Byte(c.R):X2}{Byte(c.G):X2}{Byte(c.B):X2}";
    }

    internal static bool TryParseHex(string? text, out DrawColor color)
    {
        color = default;
        string hex = (text ?? string.Empty).Trim().TrimStart('#');
        if (hex.Length == 3)
        {
            hex = string.Concat(hex.Select(c => new string(c, 2)));
        }

        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb))
        {
            return false;
        }

        color = new DrawColor(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        return true;
    }

    private static bool TryParseColorField(string id, out StyleRole role, out string? tone)
    {
        role = default;
        tone = null;
        string[] parts = id.Split(':');
        if (parts.Length != 3 || parts[0] != "color" || !Enum.TryParse(parts[1], out role) || !Tones.Contains(parts[2]))
        {
            return false;
        }

        tone = parts[2];
        return true;
    }

    private static StylePalette WithColor(StylePalette p, StyleRole role, string tone, DrawColor color)
    {
        StyleRoleColors c = p[role];
        c = tone switch
        {
            "light" => c with { Light = color },
            "dark" => c with { Dark = color },
            _ => c with { Base = color },
        };
        return role switch
        {
            StyleRole.NeutralDark => p with { NeutralDark = c },
            StyleRole.AccentGreen => p with { AccentGreen = c },
            StyleRole.Fire => p with { Fire = c },
            StyleRole.Water => p with { Water = c },
            StyleRole.Wind => p with { Wind = c },
            StyleRole.Light => p with { Light = c },
            _ => p with { Shadow = c },
        };
    }

    private static bool TryGetNumber(StyleTheme t, string id, out float value)
    {
        float? v = id switch
        {
            "outlineWidth" => t.OutlineWidth,
            "cornerRadius" => t.CornerRadius,
            "chamfer" => t.Chamfer,
            "slantDegrees" => t.SlantDegrees,
            "bevel" => t.Bevel,
            "gloss" => t.Gloss,
            "halftonePeriod" => t.Halftone.Period,
            "halftoneDotRadius" => t.Halftone.DotRadius,
            "halftoneStrength" => t.Halftone.Strength,
            "shadowOffsetX" => t.Shadow.OffsetX,
            "shadowOffsetY" => t.Shadow.OffsetY,
            "shadowSoftness" => t.Shadow.Softness,
            "shadowOpacity" => t.Shadow.Opacity,
            "sizeSmall" => t.Sizes.Small,
            "sizeMedium" => t.Sizes.Medium,
            "sizeLarge" => t.Sizes.Large,
            _ => null,
        };
        value = v ?? 0;
        return v is not null;
    }

    private static StyleTheme WithNumber(StyleTheme t, string id, float v) => id switch
    {
        "outlineWidth" => t with { OutlineWidth = v },
        "cornerRadius" => t with { CornerRadius = v },
        "chamfer" => t with { Chamfer = v },
        "slantDegrees" => t with { SlantDegrees = v },
        "bevel" => t with { Bevel = v },
        "gloss" => t with { Gloss = v },
        "halftonePeriod" => t with { Halftone = t.Halftone with { Period = v } },
        "halftoneDotRadius" => t with { Halftone = t.Halftone with { DotRadius = v } },
        "halftoneStrength" => t with { Halftone = t.Halftone with { Strength = v } },
        "shadowOffsetX" => t with { Shadow = t.Shadow with { OffsetX = v } },
        "shadowOffsetY" => t with { Shadow = t.Shadow with { OffsetY = v } },
        "shadowSoftness" => t with { Shadow = t.Shadow with { Softness = v } },
        "shadowOpacity" => t with { Shadow = t.Shadow with { Opacity = v } },
        "sizeSmall" => t with { Sizes = t.Sizes with { Small = v } },
        "sizeMedium" => t with { Sizes = t.Sizes with { Medium = v } },
        "sizeLarge" => t with { Sizes = t.Sizes with { Large = v } },
        _ => t,
    };
}
