using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace ScratchGround;

/// <summary>
/// Thread-safe coalescing gate ensuring at most one compositor tick message is queued for the UI thread.
/// </summary>
internal sealed class CompositorTickGate
{
    private int pending;

    public bool TryMarkPending() => Interlocked.Exchange(ref pending, 1) == 0;

    public bool TryConsume() => Interlocked.Exchange(ref pending, 0) == 1;

    public void Reset() => Interlocked.Exchange(ref pending, 0);
}

/// <summary>
/// Paces content animations against the Windows DWM compositor clock (<c>DCompositionWaitForCompositorClock</c>)
/// on a dedicated background waiter thread, delivering coalesced UI-thread messages without blocking the
/// message loop. Sleeps with zero CPU when idle and reports unavailability so the host can fall back to a timer.
/// </summary>
internal sealed unsafe class WindowsCompositorClock : IDisposable
{
    private const uint WaitObject0 = 0x00000000;
    private const uint WaitTimeout = 0x00000102;
    private const uint WaitFailed = 0xFFFFFFFF;
    private const uint CompositorWaitTimeoutMs = 100;

    private static readonly nint WaitForCompositorClockProc = ResolveWaitForCompositorClock();

    private readonly HWND window;
    private readonly uint tickMessage;
    private readonly uint fallbackMessage;
    private readonly CompositorTickGate gate = new();
    private readonly ManualResetEventSlim activeSignal = new(false);
    private SafeFileHandle? interruptEvent;
    private Thread? workerThread;
    private volatile bool active;
    private volatile bool failed;
    private volatile bool disposed;

    public WindowsCompositorClock(HWND window, uint tickMessage, uint fallbackMessage)
    {
        this.window = window;
        this.tickMessage = tickMessage;
        this.fallbackMessage = fallbackMessage;

        if (WaitForCompositorClockProc != 0)
        {
            SafeFileHandle handle = PInvoke.CreateEvent(null, true, false, null);
            if (!handle.IsInvalid)
            {
                interruptEvent = handle;
            }
            else
            {
                handle.Dispose();
            }
        }
    }

    public bool IsAvailable =>
        !disposed && !failed && WaitForCompositorClockProc != 0 && interruptEvent is { IsInvalid: false, IsClosed: false };

    public bool Start()
    {
        if (!IsAvailable)
        {
            return false;
        }

        if (active)
        {
            return true;
        }

        gate.Reset();
        PInvoke.ResetEvent(interruptEvent!);
        active = true;
        activeSignal.Set();

        if (workerThread is null)
        {
            workerThread = new Thread(WaitLoop)
            {
                IsBackground = true,
                Name = "ScratchGround.CompositorClock"
            };
            workerThread.Start();
        }

        return true;
    }

    public void Stop()
    {
        if (!active)
        {
            return;
        }

        active = false;
        activeSignal.Reset();
        gate.Reset();
        if (interruptEvent is { IsInvalid: false, IsClosed: false })
        {
            PInvoke.SetEvent(interruptEvent);
        }
    }

    public bool TryConsumeTick() => gate.TryConsume();

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        active = false;
        gate.Reset();

        if (interruptEvent is { IsInvalid: false, IsClosed: false })
        {
            PInvoke.SetEvent(interruptEvent);
        }

        activeSignal.Set();

        if (workerThread is { IsAlive: true } thread)
        {
            thread.Join(millisecondsTimeout: 500);
        }

        workerThread = null;
        interruptEvent?.Dispose();
        interruptEvent = null;

        activeSignal.Dispose();
    }

    private void WaitLoop()
    {
        var waitProc = (delegate* unmanaged[Stdcall]<uint, nint*, uint, uint>)WaitForCompositorClockProc;

        while (!disposed)
        {
            if (!active)
            {
                activeSignal.Wait();
                continue;
            }

            nint handleValue = interruptEvent!.DangerousGetHandle();
            uint waitResult = waitProc(1, &handleValue, CompositorWaitTimeoutMs);

            if (disposed)
            {
                return;
            }

            if (waitResult == WaitObject0)
            {
                // Interrupted by Stop() or Dispose().
                continue;
            }

            if (waitResult == WaitObject0 + 1)
            {
                if (active && gate.TryMarkPending())
                {
                    if (!PInvoke.PostMessage(window, tickMessage, default, default))
                    {
                        gate.Reset();
                    }
                }

                continue;
            }

            if (waitResult == WaitTimeout)
            {
                // Monitor off / session locked; loop and re-check active/disposed.
                continue;
            }

            // WAIT_FAILED or unexpected status: fall back to Win32 timer on the UI thread.
            failed = true;
            active = false;
            activeSignal.Reset();
            PInvoke.PostMessage(window, fallbackMessage, default, default);
            return;
        }
    }

    private static nint ResolveWaitForCompositorClock()
    {
        if (!NativeLibrary.TryLoad("dcomp.dll", out nint module))
        {
            return 0;
        }

        return NativeLibrary.TryGetExport(module, "DCompositionWaitForCompositorClock", out nint proc)
            ? proc
            : 0;
    }
}
