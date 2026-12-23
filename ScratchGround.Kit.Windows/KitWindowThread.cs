using Windows.Win32;

namespace ScratchGround.Kit;

/// <summary>
/// Runs a window on a UI thread of its own (STA, background), so a tray app or another window can open it without
/// blocking. The Dock and the Bar each had this handle for their settings and agent windows.
/// </summary>
/// <typeparam name="TWindow">The window to run.</typeparam>
public sealed class KitWindowThread<TWindow> where TWindow : WindowsUiWindow
{
    private readonly Lock sync = new();
    private TWindow? window;
    private Thread? thread;
    private bool closeRequested;
    private uint nativeThreadId;

    /// <summary>True from <see cref="Start"/> until the window has closed.</summary>
    public bool IsRunning
    {
        get
        {
            lock (sync)
            {
                return thread is { IsAlive: true };
            }
        }
    }

    /// <summary>The native id of the window's thread, or 0 before it has started, for focus checks such as
    /// <c>GetWindowThreadProcessId</c>.</summary>
    public uint NativeThreadId => Volatile.Read(ref nativeThreadId);

    /// <summary>Starts the thread, creates the window on it and runs it until it closes. Does nothing while a window
    /// is already running.</summary>
    /// <param name="create">Creates the window, on the new thread.</param>
    /// <param name="onClosed">Called on the window's thread after it closed and was disposed, or failed to start.</param>
    /// <param name="onError">Called on the window's thread with anything the window threw.</param>
    /// <param name="name">The thread's name, for debuggers.</param>
    public void Start(Func<TWindow> create, Action? onClosed = null, Action<Exception>? onError = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(create);
        lock (sync)
        {
            if (thread is { IsAlive: true })
            {
                return;
            }

            closeRequested = false;
            var started = new Thread(() => RunWindow(create, onClosed, onError))
            {
                IsBackground = true,
                Name = name ?? typeof(TWindow).Name,
            };
            started.SetApartmentState(ApartmentState.STA);
            thread = started;
            started.Start();
        }
    }

    /// <summary>Runs <paramref name="action"/> with the window while it is open; does nothing otherwise. The action
    /// runs on the calling thread, so it should only use the window's thread-safe members, such as
    /// <see cref="KitCardWindow.RequestFocus"/>.</summary>
    /// <returns>True when a window was open.</returns>
    public bool With(Action<TWindow> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        TWindow? current;
        lock (sync)
        {
            current = window;
        }

        if (current is null)
        {
            return false;
        }

        action(current);
        return true;
    }

    /// <summary>Asks the window to close, even if it hasn't finished starting.</summary>
    /// <param name="close">Closes the window from another thread, such as <see cref="KitCardWindow.RequestClose"/>.</param>
    /// <param name="wait">How long to wait for the thread to end; zero (the default) doesn't wait. A wait from the
    /// window's own thread is skipped.</param>
    public void RequestClose(Action<TWindow> close, TimeSpan wait = default)
    {
        ArgumentNullException.ThrowIfNull(close);
        TWindow? current;
        Thread? running;
        lock (sync)
        {
            closeRequested = true;
            current = window;
            running = thread;
        }

        if (current is not null)
        {
            close(current);
        }

        if (wait > TimeSpan.Zero && running is not null && running != Thread.CurrentThread && running.IsAlive)
        {
            running.Join(wait);
        }
    }

    private void RunWindow(Func<TWindow> create, Action? onClosed, Action<Exception>? onError)
    {
        Volatile.Write(ref nativeThreadId, PInvoke.GetCurrentThreadId());
        TWindow? created = null;
        try
        {
            created = create();
            bool closeNow;
            lock (sync)
            {
                window = created;
                closeNow = closeRequested;
            }

            if (!closeNow)
            {
                created.Run();
            }
        }
        catch (Exception problem)
        {
            onError?.Invoke(problem);
        }
        finally
        {
            lock (sync)
            {
                window = null;
            }

            created?.Dispose();
            Volatile.Write(ref nativeThreadId, 0);
            onClosed?.Invoke();
        }
    }
}
