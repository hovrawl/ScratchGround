using System.Text;
using ScratchGround.Designer.Sync;

namespace ScratchGround.Designer.Agent;

/// <summary>
/// The project folder the agent serves: lists, reads and writes the files the Designer uses, never anything outside
/// the folder, in <c>bin</c>, <c>obj</c>, <c>.git</c> or <c>.vs</c>, or behind a link.
/// </summary>
internal sealed class ProjectFolder
{
    internal ProjectFolder(string projectPath)
    {
        string full = Path.GetFullPath(projectPath);
        if (File.Exists(full) && full.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
        {
            Root = Path.GetDirectoryName(full)!;
            ProjectFile = Path.GetFileName(full);
        }
        else if (Directory.Exists(full))
        {
            Root = full;
            ProjectFile = Directory.EnumerateFiles(full, "*.csproj").Select(Path.GetFileName).FirstOrDefault()
                          ?? throw new InvalidOperationException($"No .csproj in {full}.");
        }
        else
        {
            throw new InvalidOperationException($"{projectPath} isn't a .csproj or a folder.");
        }

        Name = Path.GetFileNameWithoutExtension(ProjectFile);
    }

    internal string Root { get; }

    internal string ProjectFile { get; }

    internal string Name { get; }

    internal IReadOnlyList<AgentFile> List()
    {
        var files = new List<AgentFile>();
        foreach (string file in Enumerate(Root))
        {
            string path = Relative(file);
            if (WorkingCopy.IsCopied(path, "") && new FileInfo(file).Length <= 1_000_000)
            {
                files.Add(new AgentFile(path, WorkingCopy.BlobId(File.ReadAllBytes(file))));
            }
        }

        return files;
    }

    /// <summary>The current ID of a file, or null when it doesn't exist.</summary>
    internal string? IdOf(string path)
    {
        string full = Resolve(path);
        return File.Exists(full) ? WorkingCopy.BlobId(File.ReadAllBytes(full)) : null;
    }

    internal string Read(string path) => File.ReadAllText(Resolve(path));

    /// <summary>Writes a file if the one on disk is still <paramref name="baseId"/> (null: doesn't exist yet).
    /// Returns the new ID, or throws <see cref="ConflictException"/>.</summary>
    internal string Write(string path, string text, string? baseId)
    {
        string full = Resolve(path);
        string? current = IdOf(path);
        if (!string.Equals(current, baseId, StringComparison.Ordinal))
        {
            throw new ConflictException(path);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(full, bytes);
        return WorkingCopy.BlobId(bytes);
    }

    internal void Delete(string path, string? baseId)
    {
        string full = Resolve(path);
        if (!string.Equals(IdOf(path), baseId, StringComparison.Ordinal))
        {
            throw new ConflictException(path);
        }

        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }

    /// <summary>The full path for a project-relative path, refusing paths outside the folder, skipped folders,
    /// extensions the Designer doesn't use, and links.</summary>
    internal string Resolve(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || Path.IsPathRooted(path) || path.Contains('\\') ||
            path.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new UnauthorizedAccessException($"'{path}' isn't a project path.");
        }

        if (!WorkingCopy.IsCopied(path, ""))
        {
            throw new UnauthorizedAccessException($"'{path}' isn't a file the Designer edits.");
        }

        string full = Path.GetFullPath(Path.Combine(Root, path));
        if (!full.StartsWith(Root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException($"'{path}' is outside the project.");
        }

        // No step of the way may be a link, so nothing reaches outside the folder through one.
        for (string? step = full; step is not null && step.Length > Root.Length; step = Path.GetDirectoryName(step))
        {
            FileSystemInfo info = File.Exists(step) ? new FileInfo(step) : new DirectoryInfo(step);
            if (info.Exists && info.LinkTarget is not null)
            {
                throw new UnauthorizedAccessException($"'{path}' goes through a link.");
            }
        }

        return full;
    }

    internal string Relative(string fullPath) => Path.GetRelativePath(Root, fullPath).Replace('\\', '/');

    private static IEnumerable<string> Enumerate(string directory)
    {
        foreach (string file in Directory.EnumerateFiles(directory))
        {
            if (new FileInfo(file).LinkTarget is null)
            {
                yield return file;
            }
        }

        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            var info = new DirectoryInfo(child);
            if (info.LinkTarget is null &&
                !WorkingCopy.SkippedFolders.Contains(info.Name, StringComparer.OrdinalIgnoreCase))
            {
                foreach (string file in Enumerate(child))
                {
                    yield return file;
                }
            }
        }
    }
}

internal sealed class ConflictException(string path)
    : Exception($"'{path}' changed on the project machine since the Designer last read it.")
{
    internal string Path { get; } = path;
}
