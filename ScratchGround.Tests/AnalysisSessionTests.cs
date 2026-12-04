using System.Collections.Concurrent;
using ScratchGround.Visualiser.Analysis;

namespace ScratchGround.Tests;

public sealed class AnalysisSessionTests
{
    [Fact]
    public async Task ProgressIsCoalescedAndCanceledGenerationsCannotOverwriteCurrentProgress()
    {
        var backend = new ControlledBackend("old", "new");
        using var session = new AnalysisSession(backend);
        long oldGeneration = session.StartLoad(new("old"));
        await backend.Started("old").WaitAsync(TimeSpan.FromSeconds(5));
        backend.Report("old", "First");
        backend.Report("old", "Latest");

        Assert.True(session.TryTakeProgress(out AnalysisProgressUpdate old));
        Assert.Equal(oldGeneration, old.Generation);
        Assert.Equal("Latest", old.Progress.Stage);
        Assert.False(session.TryTakeProgress(out _));

        backend.Report("old", "Queued before reload");
        long currentGeneration = session.StartLoad(new("new"));
        await backend.Started("new").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(session.TryTakeProgress(out _));
        backend.Report("new", "Current");
        backend.Report("old", "Stale");
        Assert.True(session.TryTakeProgress(out AnalysisProgressUpdate current));
        Assert.Equal(currentGeneration, current.Generation);
        Assert.Equal("Current", current.Progress.Stage);

        backend.Report("new", "Queued before cancel");
        session.CancelCurrent();
        backend.Report("new", "After cancel");
        Assert.False(session.TryTakeProgress(out _));
        await backend.Finished("old").WaitAsync(TimeSpan.FromSeconds(5));
        await backend.Finished("new").WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(session.TryDequeue(out _));
    }

    [Fact]
    public async Task StartingANewLoadCancelsAndDiscardsThePreviousGeneration()
    {
        var backend = new ControlledBackend("old", "new");
        using var session = new AnalysisSession(backend);

        long oldGeneration = session.StartLoad(new("old"));
        CancellationToken oldToken = await backend.Started("old").WaitAsync(TimeSpan.FromSeconds(5));
        long currentGeneration = session.StartLoad(new("new"));
        await backend.Started("new").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(oldToken.IsCancellationRequested);
        backend.Complete("new", EmptyIndex("new"));
        await WaitUntilAsync(() => session.HasPendingCompletion);
        await backend.Finished("old").WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(session.TryDequeue(out AnalysisCompletion completion));
        Assert.Equal(currentGeneration, completion.Generation);
        Assert.Equal("new", completion.Index?.InputPath);
        Assert.NotEqual(oldGeneration, completion.Generation);
        Assert.False(session.TryDequeue(out _));
    }

    [Fact]
    public async Task DisposingSessionCancelsLoadAndSuppressesCompletion()
    {
        var backend = new ControlledBackend("pending");
        var session = new AnalysisSession(backend);
        session.StartLoad(new("pending"));
        CancellationToken token = await backend.Started("pending").WaitAsync(TimeSpan.FromSeconds(5));

        session.Dispose();
        await backend.Finished("pending").WaitAsync(TimeSpan.FromSeconds(5));
        backend.Report("pending", "After disposal");

        Assert.True(token.IsCancellationRequested);
        Assert.False(session.TryTakeProgress(out _));
        Assert.False(session.TryDequeue(out _));
    }

    private static CodeIndex EmptyIndex(string path) => new(path, [], [], [], []);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!condition())
        {
            await Task.Delay(5, timeout.Token);
        }
    }

    private sealed class ControlledBackend : IAnalysisBackend
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource<CancellationToken>> started = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource<CodeIndex>> results = new();
        private readonly ConcurrentDictionary<string, TaskCompletionSource> finished = new();
        private readonly ConcurrentDictionary<string, IProgress<AnalysisProgress>> progress = new();

        internal ControlledBackend(params string[] names)
        {
            foreach (string name in names)
            {
                started[name] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                results[name] = new(TaskCreationOptions.RunContinuationsAsynchronously);
                finished[name] = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        public Task<CodeIndex> LoadAsync(LoadRequest request, IProgress<AnalysisProgress>? reporter,
            CancellationToken cancellationToken)
        {
            if (reporter is not null)
            {
                progress[request.Path] = reporter;
            }

            return LoadAsync(request, cancellationToken);
        }

        public async Task<CodeIndex> LoadAsync(LoadRequest request, CancellationToken cancellationToken)
        {
            started[request.Path].TrySetResult(cancellationToken);
            try
            {
                return await results[request.Path].Task.WaitAsync(cancellationToken);
            }
            finally
            {
                finished[request.Path].TrySetResult();
            }
        }

        public Task<CallNeighborhood> GetCallsAsync(CodeIndex index, SymbolId root, CallDirection direction,
            int limit, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(index.GetNeighborhood(root, direction, limit));
        }

        internal Task<CancellationToken> Started(string name) => started[name].Task;

        internal Task Finished(string name) => finished[name].Task;

        internal void Report(string name, string stage) => progress[name].Report(new(stage));

        internal void Complete(string name, CodeIndex index) => results[name].TrySetResult(index);
    }
}