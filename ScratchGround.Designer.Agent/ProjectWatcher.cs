using ScratchGround.Designer.Sync;

namespace ScratchGround.Designer.Agent;

/// <summary>Watches the project folder and reports changed Designer files in batches, a moment after the last
/// change, so a save that touches several files sends one message.</summary>
internal sealed class ProjectWatcher : IDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);
    private readonly ProjectFolder folder;
    private readonly FileSystemWatcher watcher;
    private readonly HashSet<string> pending = new(StringComparer.Ordinal);
    private readonly Timer timer;

    internal ProjectWatcher(ProjectFolder folder)
    {
        this.folder = folder;
        timer = new Timer(_ => Flush());
        watcher = new FileSystemWatcher(folder.Root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.DirectoryName
        };
        watcher.Changed += (_, e) => Note(e.FullPath);
        watcher.Created += (_, e) => Note(e.FullPath);
        watcher.Deleted += (_, e) => Note(e.FullPath);
        watcher.Renamed += (_, e) =>
        {
            Note(e.OldFullPath);
            Note(e.FullPath);
        };
        watcher.EnableRaisingEvents = true;
    }

    internal event Action<IReadOnlyList<string>>? Changed;

    public void Dispose()
    {
        watcher.Dispose();
        timer.Dispose();
    }

    private void Note(string fullPath)
    {
        string path = folder.Relative(fullPath);
        if (!WorkingCopy.IsCopied(path, ""))
        {
            return;
        }

        lock (pending)
        {
            pending.Add(path);
        }

        timer.Change(Settle, Timeout.InfiniteTimeSpan);
    }

    private void Flush()
    {
        string[] paths;
        lock (pending)
        {
            paths = pending.ToArray();
            pending.Clear();
        }

        if (paths.Length > 0)
        {
            Changed?.Invoke(paths);
        }
    }
}
