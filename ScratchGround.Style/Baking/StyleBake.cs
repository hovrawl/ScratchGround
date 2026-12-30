using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ScratchGround.Style;

/// <summary>
/// Turns a style file into an atlas: baking with a record of what it was baked from, finding stale atlases, baking
/// at startup when the shipped atlas is missing or stale, and writing a typed C# class for the frames and lettering.
/// </summary>
/// <remarks>
/// The usual flow: the style file and its fonts live in the app's project; <c>ScratchGround.Style.Bake</c> (or a build
/// step) bakes them into an <c>.sgatlas</c> and a generated class; the app ships the atlas and loads it. Because the
/// atlas remembers the hash of its sources, a build can check it is current (<c>--check</c>), and an app can fall
/// back to baking in memory with <see cref="LoadOrBake"/> during development.
/// </remarks>
public static class StyleBake
{
    /// <summary>
    /// The painter's version, part of every source hash. Raise it whenever a change to the painter, recipes or glyph
    /// baking changes the pictures, so atlases baked before it count as stale.
    /// </summary>
    public const int PainterVersion = 1;

    /// <summary>The SHA-256 of a style file's text, its fonts' bytes (in the file's order) and <see cref="PainterVersion"/>.</summary>
    /// <param name="styleJson">The style file's text.</param>
    /// <param name="readFont">Reads a font file named in the style file.</param>
    /// <returns>32 bytes.</returns>
    public static byte[] ComputeHash(string styleJson, Func<string, byte[]> readFont)
    {
        ArgumentNullException.ThrowIfNull(styleJson);
        ArgumentNullException.ThrowIfNull(readFont);
        StyleDocument document = StyleJson.Read(styleJson);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(BitConverter.GetBytes(PainterVersion));
        hash.AppendData(Encoding.UTF8.GetBytes(styleJson.ReplaceLineEndings("\n")));
        foreach (StyleFontEntry font in document.Fonts ?? [])
        {
            byte[] bytes = readFont(font.File);
            hash.AppendData(BitConverter.GetBytes(bytes.Length));
            hash.AppendData(bytes);
        }

        return hash.GetHashAndReset();
    }

    /// <summary>Bakes a style file into an atlas marked with its source hash.</summary>
    /// <param name="styleJson">The style file's text.</param>
    /// <param name="readFont">Reads a font file named in the style file (by its path relative to the style file).</param>
    /// <returns>The atlas.</returns>
    public static StyleAtlas Bake(string styleJson, Func<string, byte[]> readFont)
    {
        ArgumentNullException.ThrowIfNull(readFont);
        StyleDocument document = StyleJson.Read(styleJson);
        return StyleAtlas.Bake(document, readFont).WithSourceHash(ComputeHash(styleJson, readFont));
    }

    /// <summary>Whether an atlas was baked from exactly this style file, these fonts and this painter.</summary>
    /// <param name="atlas">The atlas.</param>
    /// <param name="styleJson">The style file's text.</param>
    /// <param name="readFont">Reads a font file named in the style file.</param>
    /// <returns>True when its source hash matches.</returns>
    public static bool IsCurrent(StyleAtlas atlas, string styleJson, Func<string, byte[]> readFont)
    {
        ArgumentNullException.ThrowIfNull(atlas);
        return atlas.SourceHash.Count == 32 && atlas.SourceHash.SequenceEqual(ComputeHash(styleJson, readFont));
    }

    /// <summary>
    /// Loads a shipped atlas when it is current, or bakes one in memory from the style file when it is missing,
    /// damaged or stale (for development, and apps with no build step for it).
    /// </summary>
    /// <param name="styleJson">The style file's text.</param>
    /// <param name="atlasBytes">The shipped atlas's bytes; null when there is none.</param>
    /// <param name="readFont">Reads a font file named in the style file.</param>
    /// <returns>The atlas, and whether it was baked now rather than loaded.</returns>
    public static (StyleAtlas Atlas, bool Baked) LoadOrBake(string styleJson, byte[]? atlasBytes,
        Func<string, byte[]> readFont)
    {
        if (atlasBytes is not null)
        {
            try
            {
                StyleAtlas shipped = StyleAtlas.Read(atlasBytes);
                if (IsCurrent(shipped, styleJson, readFont))
                {
                    return (shipped, false);
                }
            }
            catch (InvalidDataException)
            {
                // A damaged atlas is baked again below, like a stale one.
            }
        }

        return (Bake(styleJson, readFont), true);
    }

    /// <summary>
    /// Writes a C# class with a property per frame and glyph set, so screens name frames instead of building keys.
    /// </summary>
    /// <param name="document">The style file.</param>
    /// <param name="namespace">The class's namespace.</param>
    /// <param name="className">The class's name.</param>
    /// <param name="sourceName">The style file's name, for the header comment.</param>
    /// <returns>The source text.</returns>
    /// <exception cref="ArgumentException">The namespace or class name is not a C# identifier.</exception>
    public static string GenerateCode(StyleDocument document, string @namespace, string className, string sourceName)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (!IsQualifiedName(@namespace))
        {
            throw new ArgumentException($"'{@namespace}' is not a namespace name.", nameof(@namespace));
        }

        if (!IsIdentifier(className))
        {
            throw new ArgumentException($"'{className}' is not a class name.", nameof(className));
        }

        var code = new StringBuilder();
        code.AppendLine("// <auto-generated>");
        code.AppendLine($"// Written by ScratchGround.Style.Bake from {sourceName}. Bake again instead of editing it.");
        code.AppendLine("// </auto-generated>");
        code.AppendLine("#nullable enable");
        code.AppendLine();
        code.AppendLine("using ScratchGround.Style;");
        code.AppendLine();
        code.AppendLine($"namespace {@namespace};");
        code.AppendLine();
        code.AppendLine($"/// <summary>The frames and lettering baked from {Escape(sourceName)}, at one pixel density.</summary>");
        code.AppendLine($"public sealed partial class {className}");
        code.AppendLine("{");
        code.AppendLine("    /// <summary>Finds frames and lettering in an atlas for a pixel density.</summary>");
        code.AppendLine("    /// <param name=\"atlas\">The baked atlas.</param>");
        code.AppendLine("    /// <param name=\"scale\">The pixel density drawn at (1 for 100%).</param>");
        code.AppendLine($"    public {className}(StyleAtlas atlas, float scale)");
        code.AppendLine("    {");
        code.AppendLine("        Atlas = atlas;");
        code.AppendLine("        Scale = scale;");
        code.AppendLine("    }");
        code.AppendLine();
        code.AppendLine("    /// <summary>The atlas.</summary>");
        code.AppendLine("    public StyleAtlas Atlas { get; }");
        code.AppendLine();
        code.AppendLine("    /// <summary>The pixel density.</summary>");
        code.AppendLine("    public float Scale { get; }");
        code.AppendLine();
        code.AppendLine("    /// <summary>Reads an atlas file's bytes.</summary>");
        code.AppendLine("    /// <param name=\"atlas\">The <c>.sgatlas</c> bytes.</param>");
        code.AppendLine("    /// <param name=\"scale\">The pixel density drawn at.</param>");
        code.AppendLine("    /// <returns>The frames and lettering.</returns>");
        code.AppendLine($"    public static {className} Load(byte[] atlas, float scale) => new(StyleAtlas.Read(atlas), scale);");
        code.AppendLine();

        var used = new HashSet<string>(StringComparer.Ordinal) { "Atlas", "Scale", "Load", "Frame", "Text", "Keys", className };
        var frames = new List<(string Name, StyleFrameKey Key)>();
        foreach (StyleFrameKey key in document.FrameKeys())
        {
            frames.Add((Unique(Pascal($"{key.Recipe}{key.Role}{key.State}{key.Size}"), used), key));
        }

        var sets = new List<(string Name, string SetName)>();
        foreach (StyleGlyphSetEntry entry in document.Text ?? [])
        {
            if (!sets.Any(s => s.SetName == entry.Name))
            {
                sets.Add((Unique(Pascal(entry.Name) + "Text", used), entry.Name));
            }
        }

        foreach ((string name, StyleFrameKey key) in frames)
        {
            code.AppendLine($"    /// <summary>{key}.</summary>");
            code.AppendLine($"    public SlicedFrame {name} => Frame(Keys.{name});");
            code.AppendLine();
        }

        foreach ((string name, string setName) in sets)
        {
            code.AppendLine($"    /// <summary>The \"{Escape(setName)}\" lettering.</summary>");
            code.AppendLine($"    public BakedGlyphSet {name} => Text({Literal(setName)});");
            code.AppendLine();
        }

        code.AppendLine("    /// <summary>A frame by key.</summary>");
        code.AppendLine("    /// <param name=\"key\">The frame.</param>");
        code.AppendLine("    /// <returns>The frame, cut and ready to draw.</returns>");
        code.AppendLine("    /// <exception cref=\"System.Collections.Generic.KeyNotFoundException\">The atlas has no such frame.</exception>");
        code.AppendLine("    public SlicedFrame Frame(StyleFrameKey key) => Atlas.TryGetFrame(key, Scale, out SlicedFrame frame)");
        code.AppendLine("        ? frame");
        code.AppendLine("        : throw new System.Collections.Generic.KeyNotFoundException($\"The atlas has no frame {key}.\");");
        code.AppendLine();
        code.AppendLine("    /// <summary>A glyph set by name.</summary>");
        code.AppendLine("    /// <param name=\"name\">The set's name.</param>");
        code.AppendLine("    /// <returns>The set.</returns>");
        code.AppendLine("    /// <exception cref=\"System.Collections.Generic.KeyNotFoundException\">The atlas has no such set.</exception>");
        code.AppendLine("    public BakedGlyphSet Text(string name) => Atlas.TryGetGlyphSet(name, Scale, out BakedGlyphSet set)");
        code.AppendLine("        ? set");
        code.AppendLine("        : throw new System.Collections.Generic.KeyNotFoundException($\"The atlas has no lettering named {name}.\");");
        code.AppendLine();
        code.AppendLine("    /// <summary>The key of every frame in the style file.</summary>");
        code.AppendLine("    public static class Keys");
        code.AppendLine("    {");
        foreach ((string name, StyleFrameKey key) in frames)
        {
            code.AppendLine($"        /// <summary>{key}.</summary>");
            code.AppendLine($"        public static readonly StyleFrameKey {name} = new(StyleRecipeKind.{key.Recipe}, StyleRole.{key.Role}, StyleState.{key.State}, StyleSizeClass.{key.Size});");
        }

        code.AppendLine("    }");
        code.AppendLine("}");
        return code.ToString();
    }

    private static string Unique(string name, HashSet<string> used)
    {
        string candidate = name;
        for (int i = 2; !used.Add(candidate); i++)
        {
            candidate = name + i.ToString(CultureInfo.InvariantCulture);
        }

        return candidate;
    }

    private static string Pascal(string text)
    {
        var builder = new StringBuilder();
        bool upper = true;
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }
            else
            {
                upper = true;
            }
        }

        if (builder.Length == 0 || char.IsDigit(builder[0]))
        {
            builder.Insert(0, '_');
        }

        return builder.ToString();
    }

    private static string Literal(string text) =>
        "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";

    private static string Escape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).ReplaceLineEndings(" ");

    private static bool IsIdentifier(string text) =>
        !string.IsNullOrEmpty(text) && (char.IsLetter(text[0]) || text[0] == '_') && text.All(c => char.IsLetterOrDigit(c) || c == '_');

    private static bool IsQualifiedName(string text) =>
        !string.IsNullOrEmpty(text) && text.Split('.').All(IsIdentifier);
}
