using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace ScratchGround.Testing;

/// <summary>
/// The app's UI thread. A layout belongs to the thread that made it, and a test hops threads at every <c>await</c>, so
/// each headless app has a thread of its own: it is made there, and runs there only while the test waits for a step.
/// </summary>
/// <remarks>It is also the app's <see cref="SynchronizationContext"/>: what follows an <c>await</c> in the app is queued,
/// and runs at the next step.</remarks>
internal sealed class HeadlessContext : SynchronizationContext, IDisposable
{
    private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> work = new();
    private readonly BlockingCollection<Action> steps = [];
    private readonly Thread thread;

    internal HeadlessContext()
    {
        thread = new Thread(() =>
        {
            SetSynchronizationContext(this);
            foreach (Action step in steps.GetConsumingEnumerable())
            {
                step();
            }
        })
        {
            IsBackground = true,
            Name = "ScratchGround headless app"
        };
        thread.Start();
    }

    internal bool HasWork => !work.IsEmpty;

    public override void Post(SendOrPostCallback d, object? state) => work.Enqueue((d, state));

    public override void Send(SendOrPostCallback d, object? state) => Run(() => d(state));

    public override SynchronizationContext CreateCopy() => this;

    /// <summary>Runs something on the app's thread and waits for it. What it throws is thrown here.</summary>
    internal void Run(Action action)
    {
        if (Thread.CurrentThread == thread)
        {
            action();
            return;
        }

        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        steps.Add(() =>
        {
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
            finally
            {
                done.Set();
            }
        });
        done.Wait();
        failure?.Throw();
    }

    /// <summary>Runs what is queued, including what that work queues, up to a limit so it always returns.</summary>
    internal void Drain()
    {
        for (int count = 0; count < 10_000 && work.TryDequeue(out var item); count++)
        {
            item.Callback(item.State);
        }
    }

    /// <summary>Ends the thread once its last step is done.</summary>
    public void Dispose()
    {
        steps.CompleteAdding();
        if (Thread.CurrentThread != thread)
        {
            thread.Join();
        }

        steps.Dispose();
    }
}
