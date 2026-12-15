using System.Collections.Concurrent;

namespace ScratchGround.Visualiser.Analysis;

internal sealed record AnalysisCompletion(long Generation, CodeIndex? Index, string? Error);

internal sealed record AnalysisProgressUpdate(long Generation, AnalysisProgress Progress);

internal sealed class AnalysisSession : IDisposable
{
    private readonly object gate = new();
    private readonly IAnalysisBackend backend;
    private readonly ConcurrentQueue<AnalysisCompletion> completions = new();
    private CancellationTokenSource? activeLoad;
    private AnalysisProgressUpdate? latestProgress;
    private long generation;
    private bool disposed;

    internal AnalysisSession(IAnalysisBackend backend)
    {
        this.backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    internal bool HasPendingCompletion => !completions.IsEmpty;

    internal long StartLoad(LoadRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        CancellationTokenSource cancellation;
        long currentGeneration;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            activeLoad?.Cancel();
            cancellation = new CancellationTokenSource();
            activeLoad = cancellation;
            currentGeneration = ++generation;
            latestProgress = null;
        }

        _ = Task.Run(() => LoadAsync(request, currentGeneration, cancellation));
        return currentGeneration;
    }

    internal bool TryDequeue(out AnalysisCompletion completion) => completions.TryDequeue(out completion!);

    internal bool TryTakeProgress(out AnalysisProgressUpdate update)
    {
        lock (gate)
        {
            update = latestProgress!;
            latestProgress = null;
            return update is not null;
        }
    }

    internal void CancelCurrent()
    {
        lock (gate)
        {
            generation++;
            activeLoad?.Cancel();
            activeLoad = null;
            latestProgress = null;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            generation++;
            activeLoad?.Cancel();
            activeLoad = null;
            latestProgress = null;
            while (completions.TryDequeue(out _))
            {
            }
        }
    }

    private async Task LoadAsync(LoadRequest request, long currentGeneration, CancellationTokenSource cancellation)
    {
        AnalysisCompletion? completion = null;
        try
        {
            var progress = new AnalysisProgressSink(value =>
            {
                lock (gate)
                {
                    if (!disposed && currentGeneration == generation && ReferenceEquals(activeLoad, cancellation) &&
                        !cancellation.IsCancellationRequested)
                    {
                        latestProgress = new(currentGeneration, value);
                    }
                }
            });
            CodeIndex index = await backend.LoadAsync(request, progress, cancellation.Token).ConfigureAwait(false);
            completion = new(currentGeneration, index, null);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            completion = new(currentGeneration, null, exception.Message);
        }
        finally
        {
            lock (gate)
            {
                if (ReferenceEquals(activeLoad, cancellation))
                {
                    activeLoad = null;
                }

                if (!disposed && currentGeneration == generation && completion is not null)
                {
                    completions.Enqueue(completion);
                }
            }

            cancellation.Dispose();
        }
    }
}