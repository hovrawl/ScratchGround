namespace ScratchGround.Designer.Model;

public sealed record DocumentHistoryEntry(SceneDocument Document, string? SelectedPath);

public sealed class DocumentHistory
{
    private readonly List<DocumentHistoryEntry> undoStack = [];
    private readonly List<DocumentHistoryEntry> redoStack = [];
    private readonly int maxDepth;

    public DocumentHistory(SceneDocument initial, string? initialSelectedPath = null, int maxDepth = 100)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        this.maxDepth = maxDepth;
        CurrentEntry = new DocumentHistoryEntry(initial, initialSelectedPath);
    }

    public DocumentHistory(SceneDocument initial, int maxDepth)
        : this(initial, null, maxDepth)
    {
    }

    public DocumentHistoryEntry CurrentEntry { get; private set; }

    public SceneDocument Current => CurrentEntry.Document;

    public bool CanUndo => undoStack.Count > 0;

    public bool CanRedo => redoStack.Count > 0;

    public int UndoCount => undoStack.Count;

    public int RedoCount => redoStack.Count;

    public void Record(SceneDocument next, string? selectedPath = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (ReferenceEquals(next, CurrentEntry.Document) || Equals(next, CurrentEntry.Document))
        {
            return;
        }

        undoStack.Add(CurrentEntry);
        if (undoStack.Count > maxDepth)
        {
            undoStack.RemoveAt(0);
        }

        redoStack.Clear();
        CurrentEntry = new DocumentHistoryEntry(next, selectedPath);
    }

    public bool TryUndo(out SceneDocument document)
    {
        bool ok = TryUndo(out DocumentHistoryEntry entry);
        document = entry.Document;
        return ok;
    }

    public bool TryUndo(out DocumentHistoryEntry entry)
    {
        if (undoStack.Count == 0)
        {
            entry = CurrentEntry;
            return false;
        }

        redoStack.Add(CurrentEntry);
        CurrentEntry = undoStack[^1];
        undoStack.RemoveAt(undoStack.Count - 1);
        entry = CurrentEntry;
        return true;
    }

    public bool TryRedo(out SceneDocument document)
    {
        bool ok = TryRedo(out DocumentHistoryEntry entry);
        document = entry.Document;
        return ok;
    }

    public bool TryRedo(out DocumentHistoryEntry entry)
    {
        if (redoStack.Count == 0)
        {
            entry = CurrentEntry;
            return false;
        }

        undoStack.Add(CurrentEntry);
        CurrentEntry = redoStack[^1];
        redoStack.RemoveAt(redoStack.Count - 1);
        entry = CurrentEntry;
        return true;
    }

    public void Reset(SceneDocument document, string? selectedPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        undoStack.Clear();
        redoStack.Clear();
        CurrentEntry = new DocumentHistoryEntry(document, selectedPath);
    }
}
