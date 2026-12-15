using Windows.Win32;

namespace ScratchGround.Emoter.Windows;

internal sealed class SingleInstanceGuard : IDisposable
{
    internal const string DefaultMutexName = @"Local\ScratchGround.Emoter.SingleInstance";
    internal const string DefaultSummonEventName = @"Local\ScratchGround.Emoter.Summon";
    private const uint AllowAnyForegroundProcess = unchecked((uint)-1);

    private readonly Mutex mutex;
    private readonly EventWaitHandle summonEvent;
    private readonly Lock sync = new();
    private RegisteredWaitHandle? registeredWait;
    private bool disposed;

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle summonEvent)
    {
        this.mutex = mutex;
        this.summonEvent = summonEvent;
    }

    public static SingleInstanceGuard? TryAcquire(
        string mutexName = DefaultMutexName,
        string summonEventName = DefaultSummonEventName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);
        ArgumentException.ThrowIfNullOrWhiteSpace(summonEventName);

        Mutex mutex = new(initiallyOwned: true, name: mutexName, createdNew: out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            SignalExistingInstance(summonEventName);
            return null;
        }

        try
        {
            EventWaitHandle summonEvent = new(
                initialState: false,
                mode: EventResetMode.AutoReset,
                name: summonEventName);
            return new SingleInstanceGuard(mutex, summonEvent);
        }
        catch
        {
            ReleaseAndDisposeMutex(mutex);
            throw;
        }
    }

    public void StartListening(Action onSummonRequested)
    {
        ArgumentNullException.ThrowIfNull(onSummonRequested);

        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (registeredWait is not null)
            {
                return;
            }

            registeredWait = ThreadPool.RegisterWaitForSingleObject(
                summonEvent,
                (state, timedOut) =>
                {
                    if (timedOut || Volatile.Read(ref disposed))
                    {
                        return;
                    }

                    ((Action)state!)();
                },
                onSummonRequested,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    public void StopListening()
    {
        RegisteredWaitHandle? handleToUnregister;
        lock (sync)
        {
            handleToUnregister = registeredWait;
            registeredWait = null;
        }

        handleToUnregister?.Unregister(null);
    }

    public void Dispose()
    {
        RegisteredWaitHandle? handleToUnregister;
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            handleToUnregister = registeredWait;
            registeredWait = null;
        }

        handleToUnregister?.Unregister(null);
        summonEvent.Dispose();
        ReleaseAndDisposeMutex(mutex);
    }

    private static void SignalExistingInstance(string summonEventName)
    {
        PInvoke.AllowSetForegroundWindow(AllowAnyForegroundProcess);

        if (EventWaitHandle.TryOpenExisting(summonEventName, out EventWaitHandle? existingEvent))
        {
            using (existingEvent)
            {
                existingEvent.Set();
            }
        }
    }

    private static void ReleaseAndDisposeMutex(Mutex mutex)
    {
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }
        finally
        {
            mutex.Dispose();
        }
    }
}
