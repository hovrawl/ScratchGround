using Windows.Win32;

namespace ScratchGround.Kit;

/// <summary>
/// Keeps one copy of an app running per user session. A second launch signals the first (which can summon its
/// window) and quits.
/// </summary>
/// <example>
/// <code>
/// using KitSingleInstance? instance = KitSingleInstance.TryAcquire("HomeSpace.Bar");
/// if (instance is null) return 0;            // the running copy was told to summon itself
/// instance.StartListening(() => window.RequestFocus());
/// </code>
/// </example>
public sealed class KitSingleInstance : IDisposable
{
    private const uint AllowAnyProcess = unchecked((uint)-1);

    private readonly Mutex mutex;
    private readonly EventWaitHandle summon;
    private readonly Lock sync = new();
    private RegisteredWaitHandle? wait;
    private bool disposed;

    private KitSingleInstance(Mutex mutex, EventWaitHandle summon)
    {
        this.mutex = mutex;
        this.summon = summon;
    }

    /// <summary>The name of the mutex for an app id.</summary>
    public static string MutexName(string appId) => $@"Local\{appId}.SingleInstance";

    /// <summary>The name of the summon event for an app id.</summary>
    public static string SummonName(string appId) => $@"Local\{appId}.Summon";

    /// <summary>Becomes the running copy, or, when another copy runs, lets it take the foreground, signals it and
    /// returns null.</summary>
    /// <param name="appId">A name unique to the app, such as <c>HomeSpace.Bar</c>; letters, digits, dots, dashes and
    /// underscores.</param>
    public static KitSingleInstance? TryAcquire(string appId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        foreach (char c in appId)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            {
                throw new ArgumentException("Use letters, digits, dots, dashes and underscores in an app id.", nameof(appId));
            }
        }

        var created = new Mutex(initiallyOwned: true, name: MutexName(appId), createdNew: out bool isNew);
        if (!isNew)
        {
            created.Dispose();
            SignalRunningCopy(appId);
            return null;
        }

        try
        {
            return new KitSingleInstance(created, new EventWaitHandle(false, EventResetMode.AutoReset, SummonName(appId)));
        }
        catch
        {
            Release(created);
            throw;
        }
    }

    /// <summary>Calls <paramref name="onSummon"/> on a thread-pool thread each time another launch signals this
    /// copy. Calling it again does nothing.</summary>
    public void StartListening(Action onSummon)
    {
        ArgumentNullException.ThrowIfNull(onSummon);
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            wait ??= ThreadPool.RegisterWaitForSingleObject(summon, (state, timedOut) =>
            {
                if (!timedOut && !Volatile.Read(ref disposed))
                {
                    ((Action)state!)();
                }
            }, onSummon, Timeout.Infinite, executeOnlyOnce: false);
        }
    }

    /// <summary>Stops calling back on a summon while staying the running copy, as when the app starts shutting down;
    /// <see cref="StartListening"/> starts again.</summary>
    public void StopListening()
    {
        RegisteredWaitHandle? registered;
        lock (sync)
        {
            registered = wait;
            wait = null;
        }

        registered?.Unregister(null);
    }

    /// <summary>Stops listening and gives up being the running copy.</summary>
    public void Dispose()
    {
        RegisteredWaitHandle? registered;
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            registered = wait;
            wait = null;
        }

        registered?.Unregister(null);
        summon.Dispose();
        Release(mutex);
    }

    private static void SignalRunningCopy(string appId)
    {
        // Lets the running copy bring its window forward; Windows only lets the foreground process grant that.
        PInvoke.AllowSetForegroundWindow(AllowAnyProcess);
        if (EventWaitHandle.TryOpenExisting(SummonName(appId), out EventWaitHandle? existing))
        {
            using (existing)
            {
                existing.Set();
            }
        }
    }

    private static void Release(Mutex owned)
    {
        try
        {
            owned.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Not owned by this thread any more; disposing still closes it.
        }
        finally
        {
            owned.Dispose();
        }
    }
}
