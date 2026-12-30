using ScratchGround.Designer.CodeGen;
using ScratchGround.Designer.Model;
using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

/// <summary>A style file's pieces, for picking one and for drawing it.</summary>
/// <param name="Name">The style's name: <c>game</c> for <c>game.sgstyle.json</c>.</param>
/// <param name="Path">Its file, or null before it is first saved.</param>
/// <param name="Pieces">Its pieces, in its order.</param>
/// <param name="Painted">Those pieces, painted with the style's theme.</param>
internal sealed record PieceSource(string Name, string? Path, IReadOnlyList<StylePiece> Pieces, StylePieces Painted)
{
    /// <summary>The piece a scene names, by its name or by the C# name it is written as.</summary>
    internal StylePiece? Find(string name) =>
        Pieces.FirstOrDefault(piece => piece.Name == name) ??
        PaintedPiecesCode.Members(Pieces).FirstOrDefault(member => member.Member == name).Piece;
}

/// <summary>Every piece an open project can use: those in its style files, with the style being edited as it is now.</summary>
internal sealed class ProjectPieces
{
    private readonly Dictionary<string, (DateTime Written, PieceSource? Source)> read = new(StringComparer.Ordinal);

    /// <summary>The styles that have pieces, the one being edited first.</summary>
    internal IReadOnlyList<PieceSource> Sources { get; private set; } = [];

    /// <summary>Reads the style files that have changed.</summary>
    /// <param name="files">The project's style files.</param>
    /// <param name="editing">The style being edited, which counts as its file says once it is saved.</param>
    /// <param name="edited">Its pieces, painted.</param>
    /// <param name="newPath">Where it will be saved when it has no file yet.</param>
    internal void Refresh(IReadOnlyList<string> files, StyleStudio editing, StylePieces edited, string? newPath)
    {
        var sources = new List<PieceSource>();
        if (editing.Pieces.Count > 0)
        {
            string name = (editing.FilePath ?? newPath) is { } path ? NameOf(path) : "App";
            sources.Add(Sources.FirstOrDefault(s => ReferenceEquals(s.Painted, edited) && s.Name == name && s.Path == editing.FilePath)
                ?? new PieceSource(name, editing.FilePath, editing.Pieces, edited));
        }

        foreach (string file in files)
        {
            if (file != editing.FilePath && Read(file) is { } source)
            {
                sources.Add(source);
            }
        }

        Sources = sources;
    }

    /// <summary>The style and piece a scene names; null when the project has none like it.</summary>
    internal (PieceSource Source, StylePiece Piece)? Find(PaintedSpec painted)
    {
        foreach (PieceSource source in Sources)
        {
            if ((painted.Style.Length == 0 || source.Name == painted.Style || PaintedPiecesCode.ClassName(source.Name) == PaintedPiecesCode.ClassName(painted.Style)) &&
                source.Find(painted.Piece) is { } piece)
            {
                return (source, piece);
            }
        }

        return null;
    }

    private PieceSource? Read(string file)
    {
        DateTime written = File.GetLastWriteTimeUtc(file);
        if (read.TryGetValue(file, out (DateTime Written, PieceSource? Source) known) && known.Written == written)
        {
            return known.Source;
        }

        PieceSource? source = null;
        try
        {
            StyleDocument document = StyleJson.Read(File.ReadAllText(file));
            if (document.Pieces is { Count: > 0 } pieces)
            {
                source = new PieceSource(NameOf(file), file, pieces, new StylePieces(document));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or
            FormatException or ArgumentException)
        {
            // Half written, or not a style; the Style panel says what is wrong when it is opened there.
        }

        read[file] = (written, source);
        return source;
    }

    /// <summary>A style file's name without its folder and endings.</summary>
    internal static string NameOf(string path)
    {
        string name = System.IO.Path.GetFileName(path);
        return name.EndsWith(".sgstyle.json", StringComparison.OrdinalIgnoreCase) ? name[..^".sgstyle.json".Length] : name;
    }
}
