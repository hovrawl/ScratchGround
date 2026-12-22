using System.Security.Cryptography;
using System.Text;

namespace ScratchGround.Designer.Sync;

/// <summary>How a file in a working copy differs from the version it was opened from.</summary>
internal enum WorkingCopyChangeKind
{
    Added,
    Modified,
    Deleted
}

/// <summary>One changed file: its path relative to the source's root (forward slashes), what happened, and its
/// text now (null when deleted).</summary>
internal sealed record WorkingCopyChange(string Path, WorkingCopyChangeKind Kind, string? Text);

/// <summary>
/// A project folder copied from somewhere else (a GitHub branch, the agent's machine) into a local folder the engine
/// works in, and the versions it was copied from, so the shell can list what changed since and send only that back.
/// </summary>
/// <remarks>
/// Each file's base version is kept as its Git blob ID (SHA-1 of <c>blob &lt;length&gt;\0</c> and the bytes), the
/// same ID GitHub reports, so a file is unchanged exactly when its ID matches.
/// </remarks>
internal sealed class WorkingCopy
{
    /// <summary>Folders never copied or compared, as the project workspace skips them.</summary>
    internal static readonly string[] SkippedFolders = ["bin", "obj", ".git", ".vs", "node_modules"];

    /// <summary>Extensions the Designer reads; other files are left where they are.</summary>
    internal static readonly string[] CopiedExtensions = [".cs", ".csproj", ".json", ".props", ".targets"];

    private readonly Dictionary<string, string> baseIds;

    /// <param name="localRoot">The local folder the source's root maps to.</param>
    /// <param name="scope">The folder inside the source that was copied (the project's folder), relative to the
    /// source root with forward slashes; empty for the whole source.</param>
    /// <param name="baseIds">Each copied file's base blob ID by its source-relative path.</param>
    internal WorkingCopy(string localRoot, string scope, IReadOnlyDictionary<string, string> baseIds)
    {
        LocalRoot = localRoot;
        Scope = scope.Trim('/');
        this.baseIds = new Dictionary<string, string>(baseIds, StringComparer.Ordinal);
    }

    internal string LocalRoot { get; }

    internal string Scope { get; }

    internal IReadOnlyDictionary<string, string> BaseIds => baseIds;

    /// <summary>Whether a source path is one the working copy holds: inside the scope, not in a skipped folder, and
    /// with an extension the Designer reads.</summary>
    internal static bool IsCopied(string path, string scope)
    {
        string trimmed = scope.Trim('/');
        if (trimmed.Length > 0 && !path.StartsWith(trimmed + "/", StringComparison.Ordinal))
        {
            return false;
        }

        string[] parts = path.Split('/');
        if (parts.Take(parts.Length - 1).Any(part => SkippedFolders.Contains(part, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        return CopiedExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The local path for a source path, refusing anything that would land outside the local root.</summary>
    internal string LocalPath(string path)
    {
        string full = System.IO.Path.GetFullPath(System.IO.Path.Combine(LocalRoot, path));
        string root = System.IO.Path.GetFullPath(LocalRoot).TrimEnd('/', '\\') + System.IO.Path.DirectorySeparatorChar;
        if (!full.StartsWith(root, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"'{path}' is outside the project.");
        }

        return full;
    }

    /// <summary>What changed in the local folder since the base versions.</summary>
    internal IReadOnlyList<WorkingCopyChange> Changes()
    {
        var changes = new List<WorkingCopyChange>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string scopeFolder = Scope.Length == 0 ? LocalRoot : LocalPath(Scope);
        if (Directory.Exists(scopeFolder))
        {
            foreach (string file in Directory.EnumerateFiles(scopeFolder, "*", SearchOption.AllDirectories))
            {
                string path = System.IO.Path.GetRelativePath(LocalRoot, file).Replace('\\', '/');
                if (!IsCopied(path, Scope))
                {
                    continue;
                }

                seen.Add(path);
                byte[] bytes = File.ReadAllBytes(file);
                string id = BlobId(bytes);
                if (!baseIds.TryGetValue(path, out string? baseId))
                {
                    changes.Add(new WorkingCopyChange(path, WorkingCopyChangeKind.Added, Encoding.UTF8.GetString(bytes)));
                }
                else if (!string.Equals(baseId, id, StringComparison.Ordinal))
                {
                    changes.Add(new WorkingCopyChange(path, WorkingCopyChangeKind.Modified, Encoding.UTF8.GetString(bytes)));
                }
            }
        }

        foreach (string path in baseIds.Keys.Where(path => !seen.Contains(path)))
        {
            changes.Add(new WorkingCopyChange(path, WorkingCopyChangeKind.Deleted, null));
        }

        return changes.OrderBy(change => change.Path, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Records that the source now holds these changes (after a commit or an upload), so they stop
    /// showing as changed.</summary>
    internal void Accept(IEnumerable<WorkingCopyChange> changes)
    {
        foreach (WorkingCopyChange change in changes)
        {
            if (change.Kind == WorkingCopyChangeKind.Deleted)
            {
                baseIds.Remove(change.Path);
            }
            else
            {
                baseIds[change.Path] = BlobId(Encoding.UTF8.GetBytes(change.Text ?? string.Empty));
            }
        }
    }

    /// <summary>The Git blob ID of some bytes.</summary>
    internal static string BlobId(ReadOnlySpan<byte> bytes)
    {
        byte[] header = Encoding.ASCII.GetBytes($"blob {bytes.Length}\0");
        byte[] all = new byte[header.Length + bytes.Length];
        header.CopyTo(all, 0);
        bytes.CopyTo(all.AsSpan(header.Length));
        return Convert.ToHexStringLower(SHA1.HashData(all));
    }
}
