using System.Collections.Concurrent;

namespace ScratchGround.Designer.Project;

/// <summary>
/// Watches a project directory for external edits to C#, project, scene, or built DLL files
/// and coalesces rapid events using a configurable debounce window.
/// </summary>
internal sealed class ProjectFileWatcher : IDisposable
{
    private static readonly HashSet<string> WatchedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs",
        ".csproj",
        ".json"
    };

    private readonly FileSystemWatcher watcher;
    private readonly Timer debounceTimer;
    private readonly int debounceMilliseconds;
    private readonly Lock syncLock = new();
    private readonly string? targetAssemblyFileName;
    private bool disposed;
    private int pendingFlag;
    private int changeCount;
    private string? pendingPath;
    private string? lastChangedPath;

    public ProjectFileWatcher(
        string projectDirectory,
        string? targetAssemblyName = null,
        int debounceMilliseconds = 250)
    {
        if (string.IsNullOrWhiteSpace(projectDirectory) || !Directory.Exists(projectDirectory))
        {
            throw new DirectoryNotFoundException($"Project directory does not exist: '{projectDirectory}'.");
        }

        ProjectDirectory = Path.GetFullPath(projectDirectory);
        this.debounceMilliseconds = Math.Clamp(debounceMilliseconds, 20, 5000);
        targetAssemblyFileName = string.IsNullOrWhiteSpace(targetAssemblyName)
            ? null
            : $"{targetAssemblyName.Trim()}.dll";

        debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
        watcher = new FileSystemWatcher(ProjectDirectory)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            EnableRaisingEvents = true
        };

        watcher.Changed += OnFsEvent;
        watcher.Created += OnFsEvent;
        watcher.Deleted += OnFsEvent;
        watcher.Renamed += OnFsRenamed;
    }

    public string ProjectDirectory { get; }

    public bool HasPendingReload => Volatile.Read(ref pendingFlag) != 0;

    public int ChangeCount => Volatile.Read(ref changeCount);

    public string? LastChangedPath
    {
        get
        {
            lock (syncLock)
            {
                return lastChangedPath;
            }
        }
    }

    /// <summary>Raised on the timer thread after a burst of file changes settles.</summary>
    public event Action<string>? DebouncedChange;

    public bool ConsumePendingReload(out string? changedPath)
    {
        if (Interlocked.Exchange(ref pendingFlag, 0) == 0)
        {
            changedPath = null;
            return false;
        }

        lock (syncLock)
        {
            changedPath = lastChangedPath;
        }

        return true;
    }

    public void Dispose()
    {
        lock (syncLock)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            watcher.EnableRaisingEvents = false;
            watcher.Changed -= OnFsEvent;
            watcher.Created -= OnFsEvent;
            watcher.Deleted -= OnFsEvent;
            watcher.Renamed -= OnFsRenamed;
            watcher.Dispose();
            debounceTimer.Dispose();
        }
    }

    internal bool ShouldTrackPath(string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return false;
        }

        string ext = Path.GetExtension(fullPath);
        string fileName = Path.GetFileName(fullPath);

        if (targetAssemblyFileName is not null &&
            string.Equals(fileName, targetAssemblyFileName, StringComparison.OrdinalIgnoreCase))
        {
            // Allow bin output DLL changes (ignore obj intermediate copies).
            return !ContainsDirectorySegment(fullPath, "obj");
        }

        if (!WatchedExtensions.Contains(ext))
        {
            return false;
        }

        if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase) &&
            !fileName.EndsWith(".sgscene.json", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !ContainsDirectorySegment(fullPath, "bin") &&
               !ContainsDirectorySegment(fullPath, "obj") &&
               !ContainsDirectorySegment(fullPath, ".git") &&
               !ContainsDirectorySegment(fullPath, ".vs");
    }

    private void OnFsEvent(object sender, FileSystemEventArgs e)
    {
        if (ShouldTrackPath(e.FullPath))
        {
            ScheduleDebounce(e.FullPath);
        }
    }

    private void OnFsRenamed(object sender, RenamedEventArgs e)
    {
        if (ShouldTrackPath(e.FullPath))
        {
            ScheduleDebounce(e.FullPath);
        }
        else if (ShouldTrackPath(e.OldFullPath))
        {
            ScheduleDebounce(e.OldFullPath);
        }
    }

    private void ScheduleDebounce(string fullPath)
    {
        lock (syncLock)
        {
            if (disposed)
            {
                return;
            }

            pendingPath = fullPath;
            debounceTimer.Change(debounceMilliseconds, Timeout.Infinite);
        }
    }

    private void OnDebounceElapsed(object? state)
    {
        string? changed;
        lock (syncLock)
        {
            if (disposed)
            {
                return;
            }

            changed = pendingPath;
            lastChangedPath = changed;
        }

        Interlocked.Increment(ref changeCount);
        Volatile.Write(ref pendingFlag, 1);

        if (changed is not null)
        {
            try
            {
                DebouncedChange?.Invoke(changed);
            }
            catch
            {
                // Never allow subscriber exceptions to crash the timer thread.
            }
        }
    }

    private static bool ContainsDirectorySegment(string path, string segment)
    {
        string normalized = path.Replace('/', '\\');
        string needle = $"\\{segment}\\";
        return normalized.Contains(needle, StringComparison.OrdinalIgnoreCase);
    }
}
