using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.DirectComposition;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.Shell.Common;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ScratchGround;

/// <summary>
/// A borderless Win32 window with Direct2D/DirectWrite drawing on a DirectComposition surface and its own message
/// loop. The app supplies the UI description and all interaction policy.
/// </summary>
/// <remarks>
/// <para>
/// Most apps derive from <see cref="WindowsUiWindow"/>, which creates the host, wires its hooks and exposes it as
/// <see cref="WindowsUiWindow.Host"/>; use the host directly only for custom wiring through
/// <see cref="Run"/> and <see cref="WindowsUiHostCallbacks"/>.
/// </para>
/// <para>
/// Everything runs on the thread that constructed the host: create it, call <see cref="Run"/> and dispose it on that
/// thread, normally an <c>[STAThread]</c> <c>Main</c>. Members throw <see cref="InvalidOperationException"/> on any
/// other thread, except <see cref="PostInvalidate"/>, <see cref="PostClose"/>, <see cref="Bounds"/>,
/// <see cref="Dpi"/> and the static monitor queries. <see cref="Run"/> owns the native window and its resources only
/// for the duration of the call; the host does not attach to another window or message loop.
/// </para>
/// <para>
/// The window is borderless, with no frame, title bar or resize edges. It does not move or resize unless the app
/// calls <see cref="SetBounds"/>, and it does not follow DPI changes by itself.
/// </para>
/// <para>
/// An exception thrown from the description callback or any hook closes the window, ends <see cref="Run"/>, and is
/// rethrown from it with its original stack trace.
/// </para>
/// </remarks>
public sealed unsafe partial class WindowsUiHost : IDisposable
{
    private const uint AnimationTimerId = 1;
    private const uint InvalidateMessageOffset = 1;
    private const uint CompositorTickMessageOffset = 2;
    private const uint CompositorFallbackMessageOffset = 3;
    private int nextGlobalHotKeyId = 2;
    private int activeGlobalHotKeyId;
    private const uint AnimationIntervalMilliseconds = 16;
    private const uint CaretBlinkTimerId = uint.MaxValue;
    private const uint IdleTrimTimerId = uint.MaxValue - 1;
    private const uint CaretBlinkIntervalMilliseconds = 530;
    private const uint FirstSurfaceAnimationTimerId = 2;
    private const int CancelledDialogHResult = unchecked((int)0x800704C7);

    private static readonly ConcurrentDictionary<nint, WindowsUiHost> ActiveWindows = new();

    private readonly WindowsUiHostOptions options;
    private readonly int ownerThreadId;
    private readonly string className = $"ScratchGround.Ui.Host.{Guid.NewGuid():N}";
    private readonly string presentationClassName = $"ScratchGround.Ui.Presentation.{Guid.NewGuid():N}";
    private ScreenPixelRect bounds;
    private HMODULE module;
    private HWND window;
    private HWND presentationWindow;
    private IDCompositionTarget* target;
    private IDCompositionVisual* visual;
    private IDCompositionSurface* surface;
    private IDCompositionEffectGroup* surfaceEffect;
    private IDCompositionScaleTransform* surfaceScale;
    private readonly List<nint> surfaceAnimations = [];
    private WindowsGraphicsDevice? devices;
    private WindowsTextService? text;
    private WindowsCommandRenderer? renderer;
    private WindowsCompositorClock? compositorClock;
    private readonly FrameCore frameCore = new();
    private readonly UiBuilder describeBuilder = new();
    private IdleCacheTrimPolicy idleCacheTrimPolicy = new();
    private uint dpi;
    private bool classRegistered;
    private bool presentationClassRegistered;
    private bool running;
    private bool suppressQuit;
    private int invalidationPosted;
    private bool animationTimerActive;
    private bool compositorClockActive;
    private bool caretBlinkTimerActive;
    private bool idleTrimTimerActive;
    private uint surfaceAnimationTimerId;
    private uint nextSurfaceAnimationTimerId = FirstSurfaceAnimationTimerId;
    private bool trackingMouseLeave;
    private bool pointerInsideClient;
    private int lastPointerX;
    private int lastPointerY;
    private UiCursor? cursorOverride;
    private UiCursor activeCursor = UiCursor.Default;
    private readonly Dictionary<UiCursor, HCURSOR> cursorHandles = [];
    private bool hotKeyRegistered;
    private bool windowShown;
    private bool presentationWindowShown;
    private bool presentationWindowClickThrough;
    private bool surfaceAcceptsInput = true;
    private bool minimized;
    private WindowsUiWindowChrome activeChrome;
    private bool windowActive;
    private UiAppearance appearance;
    private bool renderedWindowActive;
    private WindowsUiSurfacePresentation? surfacePresentation;
    private WindowsUiSurfaceAnimation? activeSurfaceAnimation;
    private bool disposed;
    private bool explicitPointerCapture;
    private Exception? callbackFailure;
    private WindowsUiHostCallbacks? callbacks;
    private readonly Stopwatch clock = new();
    private readonly WindowsUiAnimationTiming animationTiming = new();
    private readonly FrameStats? frameStats = FrameStats.FromEnvironment();

    /// <summary>Creates a host from window options. The native window is created when <see cref="Run"/>
    /// starts.</summary>
    /// <param name="options">The window's title, bounds and behaviour.</param>
    /// <remarks>The calling thread becomes the host's UI thread.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public WindowsUiHost(WindowsUiHostOptions options)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        ownerThreadId = Environment.CurrentManagedThreadId;
        bounds = options.Bounds;
        activeChrome = options.Chrome;
    }

    internal WindowsUiWindowChrome InitialChrome => options.Chrome;

    /// <summary>The primary monitor geometry in physical virtual-desktop pixels.</summary>
    public static WindowsMonitorInfo PrimaryMonitor => WindowsMonitorQueries.Primary();

    /// <summary>The monitor containing a point, or the nearest monitor when no monitor contains it.</summary>
    /// <param name="x">Virtual-desktop x in physical pixels; may be negative.</param>
    /// <param name="y">Virtual-desktop y in physical pixels; may be negative.</param>
    /// <returns>That monitor's bounds, work area and DPI.</returns>
    public static WindowsMonitorInfo MonitorAt(int x, int y) => WindowsMonitorQueries.AtPoint(x, y);

    /// <summary>The monitor containing the current mouse cursor, or the nearest monitor. A good place to open a new
    /// window.</summary>
    /// <exception cref="Win32Exception">Windows could not report the cursor position.</exception>
    public static WindowsMonitorInfo CursorMonitor => WindowsMonitorQueries.AtCursor();

    /// <summary>All connected display monitors ordered primary-first, then left-to-right.</summary>
    public static IReadOnlyList<WindowsMonitorDescriptor> AllMonitors => WindowsMonitorQueries.AllMonitors();

    /// <summary>The window's current position and size in virtual-desktop physical pixels.</summary>
    public ScreenPixelRect Bounds => bounds;

    /// <summary>The window's current DPI (96 is 100% scaling); 0 before <see cref="Run"/> creates the
    /// window.</summary>
    public uint Dpi => dpi;

    /// <summary>Moves and resizes the running window and redraws it at the new size.</summary>
    /// <param name="newBounds">The new position and size in virtual-desktop physical pixels.</param>
    /// <param name="newDpi">The DPI to lay out and draw at, normally the destination monitor's
    /// (<see cref="MonitorAt"/>).</param>
    /// <remarks>This is the only way the window moves or resizes; the host has no frame for the user to drag. Call it
    /// from a drag or resize interaction the app implements, converting logical sizes with
    /// <see cref="WindowsUiGeometry.ToPixels"/>. The description is laid out again in the new size.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="newBounds"/> has a width or height of 0 or less
    /// or edges that don't fit in an <see cref="int"/>, or <paramref name="newDpi"/> is 0.</exception>
    /// <exception cref="InvalidOperationException">The window is not running, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Windows refused to move or resize the window.</exception>
    public void SetBounds(ScreenPixelRect newBounds, uint newDpi)
    {
        EnsureOwnerThread();
        ThrowIfDisposed();
        WindowsUiGeometry.ValidateRect(newBounds, nameof(newBounds));
        if (newDpi == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(newDpi), "DPI must be greater than zero.");
        }

        if (window.IsNull || devices is null || visual is null || surfaceScale is null || surface is null)
        {
            throw new InvalidOperationException("Bounds can only be changed while the host is running.");
        }

        if (bounds == newBounds && dpi == newDpi)
        {
            RenderPendingFrame();
            return;
        }

        IDCompositionSurface* replacementSurface = null;
        IDCompositionSurface* previousSurface = null;
        WindowsUiChromeGeometry oldGeometry = ChromeGeometry(bounds, dpi, activeChrome);
        WindowsUiChromeGeometry newGeometry = ChromeGeometry(newBounds, newDpi, activeChrome);
        ScreenPixelRect newPresentationBounds = newGeometry.PresentationBounds;
        if (oldGeometry.SurfaceSize != newGeometry.SurfaceSize)
        {
            replacementSurface = devices.CreateSurface(newGeometry.SurfaceSize.Width, newGeometry.SurfaceSize.Height);
        }

        try
        {
            if (bounds != newBounds && !PInvoke.SetWindowPos(
                    window,
                    default,
                    newBounds.X,
                    newBounds.Y,
                    newBounds.Width,
                    newBounds.Height,
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Moving or resizing the UI window failed.");
            }

            if (!presentationWindow.IsNull && oldGeometry.PresentationBounds != newPresentationBounds && !PInvoke.SetWindowPos(
                    presentationWindow,
                    default,
                    newPresentationBounds.X,
                    newPresentationBounds.Y,
                    newPresentationBounds.Width,
                    newPresentationBounds.Height,
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(),
                    "Moving or resizing the presentation window failed.");
            }

            if (replacementSurface is not null)
            {
                visual->SetContent((IUnknown*)replacementSurface);
                previousSurface = surface;
                surface = replacementSurface;
                replacementSurface = null;
                frameCore.ForgetRendered();
            }

            if (dpi != newDpi)
            {
                frameCore.ForgetRendered();
            }

            bounds = newBounds;
            dpi = newDpi;
            surfacePresentation = null;
            surfaceScale->SetCenterX(newGeometry.SurfaceSize.Width / 2f);
            surfaceScale->SetCenterY(newGeometry.SurfaceSize.Height / 2f);
            int inset = newGeometry.PresentationPaddingPixels;
            visual->SetOffsetX(inset);
            visual->SetOffsetY(inset);
            RenderPendingFrame();
        }
        finally
        {
            WindowsComOwner.Release(replacementSurface);
            WindowsComOwner.Release(previousSurface);
        }
    }

    /// <summary>
    /// Creates and shows the window, then runs its message loop until the window closes.
    /// </summary>
    /// <param name="describe">Builds the UI description. Called for the first frame and every redraw (after an
    /// activation, an input or hotkey hook that returns true, each animation frame, <see cref="Invalidate"/> and
    /// <see cref="SetBounds"/>). It receives the host's DirectWrite text measurer.</param>
    /// <param name="activate">Called when the user clicks an element that has
    /// <see cref="ElementOptions.Interaction"/> (primary press and release on the same element); the host redraws
    /// afterwards. Null to ignore clicks.</param>
    /// <param name="callbacks">The app's input, animation and presentation hooks, or null for none.</param>
    /// <returns>The exit code: 0 after a normal close.</returns>
    /// <remarks>Blocks the calling thread until the window closes. Dispose the host after it returns or
    /// throws.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="describe"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="callbacks"/> breaks a pairing rule (see
    /// <see cref="WindowsUiHostCallbacks"/>), or <see cref="WindowsUiHostOptions.HotKey"/> is set without
    /// <see cref="WindowsUiHostCallbacks.GlobalHotKeyPressed"/>.</exception>
    /// <exception cref="InvalidOperationException">The host is already running, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Windows refused to create the window or register
    /// <see cref="WindowsUiHostOptions.HotKey"/> (another program may own it).</exception>
    /// <exception cref="Exception">Any exception thrown from <paramref name="describe"/>,
    /// <paramref name="activate"/> or a hook, rethrown after the window closes.</exception>
    public int Run(
        Action<UiBuilder, ITextLayoutMeasurer> describe,
        Action<ArrangedElement>? activate = null,
        WindowsUiHostCallbacks? callbacks = null)
    {
        ArgumentNullException.ThrowIfNull(describe);
        ThrowIfDisposed();
        EnsureOwnerThread();
        bool hasElapsedOnlyAdvancement = callbacks?.AdvanceAnimations is not null;
        bool hasFrameAdvancement = callbacks?.AdvanceAnimationFrame is not null;
        if (hasElapsedOnlyAdvancement && hasFrameAdvancement)
        {
            throw new ArgumentException(
                "Only one animation advancement callback may be supplied.", nameof(callbacks));
        }

        bool hasAdvancement = hasElapsedOnlyAdvancement || hasFrameAdvancement;
        if ((callbacks?.HasActiveAnimations is not null) != hasAdvancement)
        {
            throw new ArgumentException(
                "Animation activity and advancement callbacks must be supplied together.", nameof(callbacks));
        }

        if (options.HotKey is not null && callbacks?.GlobalHotKeyPressed is null)
        {
            throw new ArgumentException(
                "A configured global hotkey and its callback must be supplied together.", nameof(callbacks));
        }

        if ((callbacks?.SurfaceAnimationRequested is null) != (callbacks?.SurfaceAnimationCompleted is null))
        {
            throw new ArgumentException(
                "Surface animation request and completion callbacks must be supplied together.", nameof(callbacks));
        }

        if (running)
        {
            throw new InvalidOperationException("This host is already running.");
        }

        this.describe = describe;
        this.activate = activate;
        this.callbacks = callbacks;
        callbackFailure = null;
        appearance = automatedAppearance ?? WindowsUiSystem.ReadAppearance();
        running = true;
        clock.Restart();
        int exitCode = 0;
        Exception? runFailure = null;
        try
        {
            CreateWindow();
            if (options.HotKey is { } initialHotKey)
            {
                RegisterGlobalHotKey(initialHotKey);
            }

            dpi = PInvoke.GetDpiForWindow(window);
            if (dpi == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Getting the created window's DPI failed.");
            }

            CreatePresentationWindow();

            compositorClock = new WindowsCompositorClock(
                window,
                PInvoke.WM_APP + CompositorTickMessageOffset,
                PInvoke.WM_APP + CompositorFallbackMessageOffset);
            devices = new WindowsGraphicsDevice(softwareRendering);
            text = new WindowsTextService(options.LineBreaking, options.Fonts);
            renderer = new WindowsCommandRenderer(devices, text);
            frameCore.SetUpLayout(text, options.LayoutCapacity, options.AspectRenderer);
            BuildCompositionTree();
            BuildAndDraw(describe);
            callbacks?.Started?.Invoke();
            SynchronizeAnimationTimer();
            takenOver?.TrySetResult();

            MSG message = default;
            while (true)
            {
                int result = PInvoke.GetMessage(&message, default, 0, 0).Value;
                if (result == -1)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(),
                        "Reading the Windows message queue failed.");
                }

                if (result == 0)
                {
                    exitCode = unchecked((int)message.wParam.Value);
                    break;
                }

                PInvoke.TranslateMessage(in message);
                PInvoke.DispatchMessage(in message);
            }
        }
        catch (Exception exception)
        {
            runFailure = exception;
        }
        finally
        {
            suppressQuit = true;
            try
            {
                DisposeResources();
            }
            catch (Exception exception)
            {
                runFailure ??= exception;
            }
            finally
            {
                running = false;
                this.describe = null;
                this.activate = null;
                this.callbacks = null;
                clock.Stop();
            }
        }

        runFailure ??= callbackFailure;
        if (runFailure is not null)
        {
            ExceptionDispatchInfo.Capture(runFailure).Throw();
        }

        return exitCode;

        void BuildAndDraw(Action<UiBuilder, ITextLayoutMeasurer> build)
        {
            frameStats?.BeginFrame();
            describeBuilder.BeginHostPass(CurrentViewport(), appearance);
            try
            {
                build(describeBuilder, text!);
                frameStats?.MarkDescribed();
                RenderFrame(describeBuilder);
            }
            finally
            {
                describeBuilder.EndHostPass();
            }
        }
    }

    private void BuildCompositionTree()
    {
        WindowsUiChromeGeometry geometry = ChromeGeometry(bounds, dpi, activeChrome);
        IDCompositionTarget* newTarget = null;
        devices!.Composition->CreateTargetForHwnd(
            presentationWindow.IsNull ? window : presentationWindow,
            options.Topmost,
            &newTarget);
        target = newTarget;
        IDCompositionVisual* newVisual = null;
        devices.Composition->CreateVisual(&newVisual);
        visual = newVisual;
        surface = devices.CreateSurface(geometry.SurfaceSize.Width, geometry.SurfaceSize.Height);
        IDCompositionEffectGroup* effect = null;
        devices.Composition->CreateEffectGroup(&effect);
        surfaceEffect = effect;
        IDCompositionScaleTransform* scale = null;
        devices.Composition->CreateScaleTransform(&scale);
        surfaceScale = scale;
        scale->SetCenterX(geometry.SurfaceSize.Width / 2f);
        scale->SetCenterY(geometry.SurfaceSize.Height / 2f);
        scale->SetScaleX(1);
        scale->SetScaleY(1);
        visual->SetContent((IUnknown*)surface);
        visual->SetEffect((IDCompositionEffect*)effect);
        visual->SetTransform((IDCompositionTransform*)scale);
        int inset = geometry.PresentationPaddingPixels;
        visual->SetOffsetX(inset);
        visual->SetOffsetY(inset);
        target->SetRoot(visual);
        devices.Composition->Commit();
    }

    /// <summary>
    /// Whether the user's system asks for light or dark app colours, as the next <c>Describe</c> sees it in
    /// <see cref="UiBuilder.Appearance"/>. The host reads it when it starts and again when Windows reports the setting
    /// changed, and describes again then. Read it on the UI thread, for example in <c>PresentChrome</c> to pick the
    /// window chrome. <c>default</c> (not known) until <see cref="Run"/> starts.
    /// </summary>
    public UiAppearance Appearance => appearance;

    /// <summary>Requests one redraw: the description is built and drawn again soon on the UI thread. Several requests
    /// before that redraw make one frame.</summary>
    /// <remarks>Call it when app state changes outside an input hook, for example from a timer. From another thread
    /// use <see cref="PostInvalidate"/>. Does nothing before the window exists.</remarks>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Posting the request to the window failed.</exception>
    public void Invalidate()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull || Interlocked.Exchange(ref invalidationPosted, 1) != 0)
        {
            return;
        }

        uint message = PInvoke.WM_APP + InvalidateMessageOffset;
        if (!PInvoke.PostMessage(window, message, default, default))
        {
            Volatile.Write(ref invalidationPosted, 0);
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Posting a frame request failed.");
        }
    }

    /// <summary>Requests one redraw from any thread, for example when background work finishes. Does nothing if the
    /// window is not running or the host is disposed, and never throws.</summary>
    /// <remarks>Several requests before the redraw make one frame. Hand the background result to the UI thread
    /// yourself (for example through a thread-safe field or queue that <see cref="WindowsUiWindow.Describe"/>
    /// reads).</remarks>
    public void PostInvalidate()
    {
        if (Volatile.Read(ref disposed))
        {
            return;
        }

        HWND hwnd = window;
        if (hwnd.IsNull || Interlocked.Exchange(ref invalidationPosted, 1) != 0)
        {
            return;
        }

        uint message = PInvoke.WM_APP + InvalidateMessageOffset;
        if (!PInvoke.PostMessage(hwnd, message, default, default))
        {
            Volatile.Write(ref invalidationPosted, 0);
        }
    }

    /// <summary>
    /// Sets or clears a cursor that wins over the elements' <see cref="ElementOptions.Cursor"/>, for example to keep
    /// a resize cursor during a drag that leaves the element.
    /// </summary>
    /// <param name="cursor">The cursor to show, or null to go back to the cursor of the element under the
    /// pointer.</param>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public void SetCursorOverride(UiCursor? cursor)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (cursorOverride == cursor)
        {
            return;
        }

        cursorOverride = cursor;
        UpdateResolvedCursor(applyImmediately: true);
    }

    /// <summary>
    /// Sends all mouse input to this window, even outside it, until <see cref="ReleasePointerCapture"/>, for drags
    /// and resizes the app implements.
    /// </summary>
    /// <remarks>Call <see cref="ReleasePointerCapture"/> when the drag ends; the capture outlives the button release.
    /// If Windows or another window takes capture away, <see cref="WindowsUiInputKind.PointerCaptureLost"/> arrives
    /// instead. Does nothing when the window is not running.</remarks>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public void CapturePointer()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull || !running)
        {
            return;
        }

        explicitPointerCapture = true;
        if (PInvoke.GetCapture().Value != window.Value)
        {
            PInvoke.SetCapture(window);
        }
    }

    /// <summary>Ends a capture started with <see cref="CapturePointer"/>. Does nothing when there is none.</summary>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public void ReleasePointerCapture()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (!explicitPointerCapture)
        {
            return;
        }

        explicitPointerCapture = false;
        if (!window.IsNull && !frameCore.HasPress && PInvoke.GetCapture().Value == window.Value)
        {
            PInvoke.ReleaseCapture();
        }
    }

    /// <summary>
    /// Releases transient rendering, bitmap, glyph-atlas, and path caches and trims the DirectWrite layout cache
    /// to <paramref name="retainTextLayouts"/> most-recently-used entries. Safe to call when hidden or idle.
    /// </summary>
    /// <param name="retainTextLayouts">Maximum number of most-recently-used text layouts to keep cached.</param>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public void TrimCaches(int retainTextLayouts = 128)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        text?.TrimCache(retainTextLayouts);
        renderer?.TrimCaches();
        devices?.TrimCaches();
        frameCore.TrimLayoutCaches();
        describeBuilder.TrimExcess();
    }

    /// <summary>Asks the window to close. The close happens after the current hook returns, and then
    /// <see cref="Run"/> returns 0.</summary>
    /// <remarks>From another thread use <see cref="PostClose"/>. Does nothing before the window exists.</remarks>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Posting the close request failed.</exception>
    public void Close()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (!window.IsNull && !PInvoke.PostMessage(window, PInvoke.WM_CLOSE, default, default))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Posting a close request failed.");
        }
    }

    /// <summary>Asks the window to close from any thread. Does nothing if the window is not running or the host is
    /// disposed, and never throws.</summary>
    public void PostClose()
    {
        if (Volatile.Read(ref disposed))
        {
            return;
        }

        HWND hwnd = window;
        if (hwnd.IsNull)
        {
            return;
        }

        PInvoke.PostMessage(hwnd, PInvoke.WM_CLOSE, default, default);
    }

    /// <summary>Minimises the running window to the taskbar. A presentation window
    /// (<see cref="WindowsUiHostOptions.PresentationPaddingDips"/>) is hidden until the window is restored.</summary>
    /// <remarks>With <see cref="WindowsUiHostOptions.ShowInTaskbar"/> off there is no taskbar button to restore it
    /// from; hide the surface with <see cref="WindowsUiWindow.PresentSurface"/> instead.</remarks>
    /// <exception cref="InvalidOperationException">The window is not running, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public void Minimize()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull || !running)
        {
            throw new InvalidOperationException("The host can only be minimised while it is running.");
        }

        minimized = true;
        SetPresentationWindowVisible(false);
        PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_MINIMIZE);
        SynchronizeIdleCacheTrim();
    }

    /// <summary>Brings the running window to the foreground so it receives keyboard input, for example after a
    /// global hotkey shows it.</summary>
    /// <returns>True when the window is now the foreground window. Windows can refuse; false means it did, or the
    /// window is not running.</returns>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public bool Activate()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull || !running)
        {
            return false;
        }

        if (options.Topmost)
        {
            EnsureHostZOrder();
        }

        PInvoke.SetForegroundWindow(window);
        if (PInvoke.GetForegroundWindow().Value == window.Value)
        {
            return true;
        }

        HWND foreground = PInvoke.GetForegroundWindow();
        uint foregroundThread = foreground.IsNull ? 0u : PInvoke.GetWindowThreadProcessId(foreground, null);
        uint currentThread = PInvoke.GetCurrentThreadId();
        if (foregroundThread != 0 && foregroundThread != currentThread
            && PInvoke.AttachThreadInput(currentThread, foregroundThread, true))
        {
            try
            {
                PInvoke.SetForegroundWindow(window);
            }
            finally
            {
                PInvoke.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }

        return PInvoke.GetForegroundWindow().Value == window.Value;
    }

    /// <summary>Puts a <see cref="WindowsUiHostOptions.Topmost"/> window (and its presentation window) back on top
    /// without activating it, for example after another topmost window covered it. Does nothing for other windows or
    /// when the window is not running.</summary>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Windows refused to change the window order.</exception>
    public void EnsureTopmost()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull || !running || !options.Topmost)
        {
            return;
        }

        EnsureHostZOrder();
    }

    /// <summary>Shows the Windows Open dialog over this window and waits for the user to pick an existing
    /// file.</summary>
    /// <param name="title">The dialog title. Must not be empty or whitespace.</param>
    /// <param name="filters">The file type choices; at least one, each with a non-empty name and pattern.</param>
    /// <returns>The full path of the chosen file, or null when the user cancels.</returns>
    /// <remarks>Blocks the calling hook until the dialog closes.</remarks>
    /// <exception cref="ArgumentException"><paramref name="title"/>, a filter name or a filter pattern is empty or
    /// whitespace, or <paramref name="filters"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="title"/>, <paramref name="filters"/>, or a filter name
    /// or pattern is null.</exception>
    /// <exception cref="InvalidOperationException">The window has not been created, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public string? ShowOpenFileDialog(string title, IReadOnlyList<WindowsUiFileDialogFilter> filters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(filters);
        if (filters.Count == 0)
        {
            throw new ArgumentException("At least one file type filter is required.", nameof(filters));
        }

        foreach (WindowsUiFileDialogFilter filter in filters)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filter.Name);
            ArgumentException.ThrowIfNullOrWhiteSpace(filter.Pattern);
        }

        return ShowFileDialog(title, filters, pickFolder: false);
    }

    /// <summary>Shows the Windows folder picker over this window and waits for the user to pick a folder.</summary>
    /// <param name="title">The dialog title. Must not be empty or whitespace.</param>
    /// <returns>The full path of the chosen folder, or null when the user cancels.</returns>
    /// <remarks>Blocks the calling hook until the dialog closes.</remarks>
    /// <exception cref="ArgumentException"><paramref name="title"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The window has not been created, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public string? ShowFolderDialog(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        return ShowFileDialog(title, [], pickFolder: true);
    }

    /// <summary>Releases the host. Call it after <see cref="Run"/> returns, on the host's thread; later calls do
    /// nothing.</summary>
    /// <exception cref="InvalidOperationException">The window is still running (close it through
    /// <see cref="Close"/> first), or this is not the host's thread.</exception>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        EnsureOwnerThread();
        if (running)
        {
            throw new InvalidOperationException("Close the host through its message loop before disposing it.");
        }

        suppressQuit = true;
        DisposeResources();
        disposed = true;
    }

    /// <summary>Shows the Windows Save As dialog over this window and waits for the user to choose a file name. The
    /// dialog asks before overwriting an existing file.</summary>
    /// <param name="title">The dialog title. Must not be empty or whitespace.</param>
    /// <param name="filters">The file type choices; at least one, each with a non-empty name and pattern.</param>
    /// <param name="suggestedFileName">The file name filled in when the dialog opens. Must not be empty or
    /// whitespace.</param>
    /// <param name="defaultExtension">Extension without a leading dot, for example "epub", added when the user types
    /// a name without one.</param>
    /// <returns>The full path to save to, or null when the user cancels. Nothing is written; saving is the
    /// app's.</returns>
    /// <remarks>Blocks the calling hook until the dialog closes.</remarks>
    /// <exception cref="ArgumentException">A string argument, a filter name or a filter pattern is empty or
    /// whitespace, or <paramref name="filters"/> is empty.</exception>
    /// <exception cref="ArgumentNullException">An argument, a filter name or a filter pattern is null.</exception>
    /// <exception cref="InvalidOperationException">The window has not been created, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    public string? ShowSaveFileDialog(string title, IReadOnlyList<WindowsUiFileDialogFilter> filters,
        string suggestedFileName, string defaultExtension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentException.ThrowIfNullOrWhiteSpace(suggestedFileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultExtension);
        if (filters.Count == 0)
        {
            throw new ArgumentException("At least one file filter is required.", nameof(filters));
        }

        foreach (WindowsUiFileDialogFilter filter in filters)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filter.Name);
            ArgumentException.ThrowIfNullOrWhiteSpace(filter.Pattern);
        }

        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull)
        {
            throw new InvalidOperationException("A Windows file dialog requires a created host window.");
        }

        PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED).ThrowOnFailure();
        try
        {
            using var owner = new WindowsComOwner();
            Guid clsid = typeof(FileSaveDialog).GUID;
            Guid iid = IFileSaveDialog.IID_Guid;
            IFileSaveDialog* dialog = null;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&dialog)
                .ThrowOnFailure();
            owner.Add(dialog);
            FILEOPENDIALOGOPTIONS dialogOptions;
            dialog->GetOptions(&dialogOptions);
            dialog->SetOptions(dialogOptions | FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM |
                FILEOPENDIALOGOPTIONS.FOS_PATHMUSTEXIST | FILEOPENDIALOGOPTIONS.FOS_OVERWRITEPROMPT);
            var allocatedStrings = new List<IntPtr>(3 + filters.Count * 2);
            try
            {
                dialog->SetTitle(AllocateString(title, allocatedStrings));
                dialog->SetFileName(AllocateString(suggestedFileName, allocatedStrings));
                dialog->SetDefaultExtension(AllocateString(defaultExtension, allocatedStrings));
                var nativeFilters = new COMDLG_FILTERSPEC[filters.Count];
                for (int index = 0; index < filters.Count; index++)
                {
                    nativeFilters[index] = new COMDLG_FILTERSPEC
                    {
                        pszName = AllocateString(filters[index].Name, allocatedStrings),
                        pszSpec = AllocateString(filters[index].Pattern, allocatedStrings)
                    };
                }

                fixed (COMDLG_FILTERSPEC* filterPointer = nativeFilters)
                {
                    dialog->SetFileTypes((uint)nativeFilters.Length, filterPointer);
                }

                try
                {
                    dialog->Show(window);
                }
                catch (COMException exception) when (exception.HResult == CancelledDialogHResult)
                {
                    return null;
                }

                IShellItem* selectedItem = null;
                dialog->GetResult(&selectedItem);
                owner.Add(selectedItem);
                PWSTR selectedPath = default;
                selectedItem->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &selectedPath);
                try
                {
                    string? path = selectedPath.ToString();
                    return string.IsNullOrWhiteSpace(path) ? null : path;
                }
                finally
                {
                    PInvoke.CoTaskMemFree(selectedPath);
                }
            }
            finally
            {
                foreach (IntPtr allocatedString in allocatedStrings)
                {
                    Marshal.FreeCoTaskMem(allocatedString);
                }
            }
        }
        finally
        {
            PInvoke.CoUninitialize();
        }
    }

    private string? ShowFileDialog(string title, IReadOnlyList<WindowsUiFileDialogFilter> filters, bool pickFolder)
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (window.IsNull)
        {
            throw new InvalidOperationException("A Windows file dialog requires a created host window.");
        }

        PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED).ThrowOnFailure();
        try
        {
            using var owner = new WindowsComOwner();
            Guid clsid = typeof(FileOpenDialog).GUID;
            Guid iid = IFileOpenDialog.IID_Guid;
            IFileOpenDialog* dialog = null;
            PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_INPROC_SERVER, &iid, (void**)&dialog)
                .ThrowOnFailure();
            owner.Add(dialog);
            FILEOPENDIALOGOPTIONS dialogOptions;
            dialog->GetOptions(&dialogOptions);
            dialogOptions |= FILEOPENDIALOGOPTIONS.FOS_FORCEFILESYSTEM |
                             FILEOPENDIALOGOPTIONS.FOS_PATHMUSTEXIST;
            dialogOptions |= pickFolder
                ? FILEOPENDIALOGOPTIONS.FOS_PICKFOLDERS
                : FILEOPENDIALOGOPTIONS.FOS_FILEMUSTEXIST;
            dialog->SetOptions(dialogOptions);

            var allocatedStrings = new List<IntPtr>(1 + filters.Count * 2);
            try
            {
                PCWSTR titlePointer = AllocateString(title, allocatedStrings);
                dialog->SetTitle(titlePointer);

                if (!pickFolder)
                {
                    var nativeFilters = new COMDLG_FILTERSPEC[filters.Count];
                    for (int index = 0; index < filters.Count; index++)
                    {
                        nativeFilters[index] = new COMDLG_FILTERSPEC
                        {
                            pszName = AllocateString(filters[index].Name, allocatedStrings),
                            pszSpec = AllocateString(filters[index].Pattern, allocatedStrings)
                        };
                    }

                    fixed (COMDLG_FILTERSPEC* filterPointer = nativeFilters)
                    {
                        dialog->SetFileTypes((uint)nativeFilters.Length, filterPointer);
                    }
                }

                try
                {
                    dialog->Show(window);
                }
                catch (COMException exception) when (exception.HResult == CancelledDialogHResult)
                {
                    return null;
                }

                IShellItem* selectedItem = null;
                dialog->GetResult(&selectedItem);
                owner.Add(selectedItem);
                PWSTR selectedPath = default;
                selectedItem->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &selectedPath);
                try
                {
                    string? path = selectedPath.ToString();
                    return string.IsNullOrWhiteSpace(path) ? null : path;
                }
                finally
                {
                    PInvoke.CoTaskMemFree(selectedPath);
                }
            }
            finally
            {
                foreach (IntPtr allocatedString in allocatedStrings)
                {
                    Marshal.FreeCoTaskMem(allocatedString);
                }
            }
        }
        finally
        {
            PInvoke.CoUninitialize();
        }
    }

    private static PCWSTR AllocateString(string value, ICollection<IntPtr> allocations)
    {
        IntPtr pointer = Marshal.StringToCoTaskMemUni(value);
        allocations.Add(pointer);
        return new PCWSTR((char*)pointer);
    }

    private void CreateWindow()
    {
        module = PInvoke.GetModuleHandle((PCWSTR)null);
        if (module.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Getting the current module handle failed.");
        }

        fixed (char* classNamePointer = className)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)sizeof(WNDCLASSEXW),
                lpfnWndProc = &MainWindowProcedure,
                hInstance = module,
                lpszClassName = classNamePointer,
                hIcon = LoadApplicationIcon(module, small: false),
                hIconSm = LoadApplicationIcon(module, small: true),
                hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW)
            };
            if (PInvoke.RegisterClassEx(in windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Registering the UI window class failed.");
            }

            classRegistered = true;
        }

        WINDOW_EX_STYLE extendedStyle = WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                                        | (options.ShowInTaskbar
                                            ? WINDOW_EX_STYLE.WS_EX_APPWINDOW
                                            : WINDOW_EX_STYLE.WS_EX_TOOLWINDOW);
        if (options.Topmost)
        {
            extendedStyle |= WINDOW_EX_STYLE.WS_EX_TOPMOST;
        }

        if (options.NoActivate)
        {
            extendedStyle |= WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        }

        if (options.AcceptsFileDrops)
        {
            extendedStyle |= WINDOW_EX_STYLE.WS_EX_ACCEPTFILES;
        }

        GCHandle hostHandle = GCHandle.Alloc(this);
        try
        {
            fixed (char* classNamePointer = className)
            fixed (char* titlePointer = options.Title)
            {
                window = PInvoke.CreateWindowEx(
                    extendedStyle,
                    classNamePointer,
                    titlePointer,
                    WINDOW_STYLE.WS_POPUP,
                    options.Bounds.X,
                    options.Bounds.Y,
                    options.Bounds.Width,
                    options.Bounds.Height,
                    default,
                    default,
                    module,
                    (void*)GCHandle.ToIntPtr(hostHandle));
            }
        }
        finally
        {
            hostHandle.Free();
        }

        if (window.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Creating the UI window failed.");
        }

        if (options.AcceptsFileDrops)
        {
            AllowFileDropsFromLowerIntegrity();
        }
    }

    /// <summary>
    /// An elevated window doesn't get drops from a normal Explorer unless it lets the drop messages through.
    /// Failing here only means drops from Explorer stay blocked while elevated, so it isn't an error.
    /// </summary>
    private void AllowFileDropsFromLowerIntegrity()
    {
        const uint WmCopyGlobalData = 0x0049;
        PInvoke.ChangeWindowMessageFilterEx(window, PInvoke.WM_DROPFILES, WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW, null);
        PInvoke.ChangeWindowMessageFilterEx(window, PInvoke.WM_COPYDATA, WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW, null);
        PInvoke.ChangeWindowMessageFilterEx(window, WmCopyGlobalData, WINDOW_MESSAGE_FILTER_ACTION.MSGFLT_ALLOW, null);
    }

    /// <summary>Reads the paths and drop point from a WM_DROPFILES handle, then releases it.</summary>
    private static (IReadOnlyList<string> Paths, int X, int Y) ReadDroppedFiles(HDROP drop)
    {
        try
        {
            var point = default(Point);
            PInvoke.DragQueryPoint(drop, &point);

            uint count = PInvoke.DragQueryFile(drop, uint.MaxValue, default, 0);
            var paths = new List<string>((int)Math.Min(count, 256u));
            for (uint i = 0; i < count; i++)
            {
                uint length = PInvoke.DragQueryFile(drop, i, default, 0);
                if (length == 0)
                {
                    continue;
                }

                char[] buffer = new char[length + 1];
                fixed (char* bufferPointer = buffer)
                {
                    uint copied = PInvoke.DragQueryFile(drop, i, bufferPointer, length + 1);
                    if (copied > 0)
                    {
                        paths.Add(new string(buffer, 0, (int)copied));
                    }
                }
            }

            return (paths, point.X, point.Y);
        }
        finally
        {
            PInvoke.DragFinish(drop);
        }
    }

    private static HICON LoadApplicationIcon(HMODULE module, bool small)
    {
        int width = PInvoke.GetSystemMetrics(
            small ? SYSTEM_METRICS_INDEX.SM_CXSMICON : SYSTEM_METRICS_INDEX.SM_CXICON);
        int height = PInvoke.GetSystemMetrics(
            small ? SYSTEM_METRICS_INDEX.SM_CYSMICON : SYSTEM_METRICS_INDEX.SM_CYICON);
        HANDLE handle = PInvoke.LoadImage(
            new HINSTANCE(module.Value),
            PInvoke.IDI_APPLICATION,
            GDI_IMAGE_TYPE.IMAGE_ICON,
            width,
            height,
            IMAGE_FLAGS.LR_SHARED);
        return handle.IsNull ? default : new HICON(handle.Value);
    }

    private void CreatePresentationWindow()
    {
        WindowsUiChromeGeometry geometry = ChromeGeometry(bounds, dpi, activeChrome);
        if (!presentationWindow.IsNull || !geometry.NeedsPresentationWindow)
        {
            return;
        }

        if (!presentationClassRegistered)
        {
            fixed (char* classNamePointer = presentationClassName)
            {
                var windowClass = new WNDCLASSW
                {
                    lpfnWndProc = &PresentationWindowProcedure,
                    hInstance = module,
                    lpszClassName = classNamePointer,
                    hCursor = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW)
                };
                if (PInvoke.RegisterClass(in windowClass) == 0)
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(),
                        "Registering the presentation window class failed.");
                }

                presentationClassRegistered = true;
            }
        }

        WINDOW_EX_STYLE extendedStyle = WINDOW_EX_STYLE.WS_EX_NOREDIRECTIONBITMAP
                                        | WINDOW_EX_STYLE.WS_EX_TOOLWINDOW
                                        | WINDOW_EX_STYLE.WS_EX_NOACTIVATE;
        if (options.Topmost)
        {
            extendedStyle |= WINDOW_EX_STYLE.WS_EX_TOPMOST;
        }

        ScreenPixelRect presentationBounds = geometry.PresentationBounds;
        fixed (char* classNamePointer = presentationClassName)
        fixed (char* titlePointer = options.Title)
        {
            presentationWindow = PInvoke.CreateWindowEx(
                extendedStyle,
                classNamePointer,
                titlePointer,
                WINDOW_STYLE.WS_POPUP,
                presentationBounds.X,
                presentationBounds.Y,
                presentationBounds.Width,
                presentationBounds.Height,
                default,
                default,
                module,
                null);
        }

        if (presentationWindow.IsNull)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Creating the presentation window failed.");
        }

        EnsureHostZOrder();
    }

    private void SetHostWindowsVisible(bool visible)
    {
        if (window.IsNull)
        {
            return;
        }

        if (!visible)
        {
            if (windowShown)
            {
                PInvoke.ShowWindow(window, SHOW_WINDOW_CMD.SW_HIDE);
                windowShown = false;
            }

            SetPresentationWindowVisible(false);
            SynchronizeIdleCacheTrim();

            return;
        }

        SetPresentationWindowVisible(true);

        if (!windowShown)
        {
            PInvoke.ShowWindow(
                window,
                options.NoActivate ? SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE : SHOW_WINDOW_CMD.SW_SHOW);
            windowShown = true;
        }

        EnsureHostZOrder();
        SynchronizeIdleCacheTrim();
    }

    private void EnsureHostZOrder()
    {
        if (window.IsNull)
        {
            return;
        }

        if (options.Topmost)
        {
            HWND topmost = new(new IntPtr(-1));
            if (!presentationWindow.IsNull)
            {
                if (!PInvoke.SetWindowPos(presentationWindow, topmost, 0, 0, 0, 0,
                        SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                                                        | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(),
                        "Promoting the presentation window to topmost failed.");
                }
            }

            if (!PInvoke.SetWindowPos(window, topmost, 0, 0, 0, 0,
                    SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                                                    | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(),
                    "Promoting the host window to topmost failed.");
            }

            return;
        }

        if (!presentationWindow.IsNull)
        {
            if (!PInvoke.SetWindowPos(window, default, 0, 0, 0, 0,
                    SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                                                    | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(),
                    "Placing the input window above its presentation window failed.");
            }
        }
    }

    private void SetPresentationWindowVisible(bool visible)
    {
        if (presentationWindow.IsNull || presentationWindowShown == visible)
        {
            return;
        }

        PInvoke.ShowWindow(presentationWindow,
            visible ? SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE : SHOW_WINDOW_CMD.SW_HIDE);
        presentationWindowShown = visible;
        if (visible)
        {
            MakePresentationWindowClickThrough();
        }
    }

    private void MakePresentationWindowClickThrough()
    {
        if (presentationWindow.IsNull || presentationWindowClickThrough)
        {
            return;
        }

        int extendedStyle = PInvoke.GetWindowLong(presentationWindow, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        extendedStyle |= (int)(WINDOW_EX_STYLE.WS_EX_LAYERED | WINDOW_EX_STYLE.WS_EX_TRANSPARENT);
        PInvoke.SetWindowLong(presentationWindow, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE, extendedStyle);
        if (!PInvoke.SetLayeredWindowAttributes(
                presentationWindow,
                default,
                byte.MaxValue,
                LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Making the presentation window layered and click-through failed.");
        }

        if (!PInvoke.SetWindowPos(presentationWindow, default, 0, 0, 0, 0,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
                                                | SET_WINDOW_POS_FLAGS.SWP_NOZORDER |
                                                SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
                                                | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Applying click-through presentation window styles failed.");
        }

        presentationWindowClickThrough = true;
    }

    private WindowsUiChromeGeometry ChromeGeometry(
        ScreenPixelRect contentBounds,
        uint currentDpi,
        WindowsUiWindowChrome chrome) =>
        WindowsUiGeometry.ComputeChromeGeometry(
            contentBounds,
            options.PresentationPaddingDips,
            chrome.ShadowMarginDips,
            currentDpi);

    private int PresentationPaddingPixels(uint currentDpi) => options.PresentationPaddingDips == 0
        ? 0
        : WindowsUiGeometry.PaddingToPixels(options.PresentationPaddingDips, currentDpi);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT MainWindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (message == PInvoke.WM_NCCREATE)
            {
                var create = (CREATESTRUCTW*)lParam.Value;
                if (create is not null && create->lpCreateParams is not null)
                {
                    GCHandle handle = GCHandle.FromIntPtr((nint)create->lpCreateParams);
                    if (handle.Target is WindowsUiHost host)
                    {
                        ActiveWindows[(nint)hwnd.Value] = host;
                    }
                }
            }

            try
            {
                if (!ActiveWindows.TryGetValue((nint)hwnd.Value, out WindowsUiHost? instance) || instance is null)
                {
                    return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
                }

                if (instance.frameStats is { } stats && IsInputMessage(message))
                {
                    stats.BeginInput(message);
                    try
                    {
                        return instance.WindowProcedure(hwnd, message, wParam, lParam);
                    }
                    finally
                    {
                        stats.EndInput();
                    }
                }

                return instance.WindowProcedure(hwnd, message, wParam, lParam);
            }
            finally
            {
                if (message == PInvoke.WM_NCDESTROY)
                {
                    ActiveWindows.TryRemove((nint)hwnd.Value, out _);
                }
            }
        }
        catch
        {
            return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }
    }

    // Keyboard (WM_KEYDOWN to WM_UNICHAR) and client mouse (WM_MOUSEMOVE to WM_MOUSEHWHEEL) messages.
    private static bool IsInputMessage(uint message) => message is >= 0x0100 and <= 0x0109 or >= 0x0200 and <= 0x020E;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT PresentationWindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam) =>
        message == PInvoke.WM_CLOSE ? default : PInvoke.DefWindowProc(hwnd, message, wParam, lParam);

    /// <summary>Registers a system-wide hotkey while the window is running. Only one can be registered at a time;
    /// call <see cref="UnregisterGlobalHotKey()"/> before registering another.</summary>
    /// <param name="hotKey">The chord to register.</param>
    /// <remarks>Presses arrive through <see cref="WindowsUiHostCallbacks.GlobalHotKeyPressed"/>
    /// (<see cref="WindowsUiWindow.OnGlobalHotKeyPressed"/>), which must be supplied. The registration ends when the
    /// window closes. <see cref="WindowsUiHostOptions.HotKey"/> registers one for you at startup.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="hotKey"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The window is not running, no hotkey hook was supplied, a hotkey
    /// is already registered, the host has used up its registration ids, or this is not the host's
    /// thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Windows refused the chord, usually because another program already owns
    /// it.</exception>
    public void RegisterGlobalHotKey(WindowsUiHotKey hotKey)
    {
        ArgumentNullException.ThrowIfNull(hotKey);
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (!running || window.IsNull)
        {
            throw new InvalidOperationException("Global hotkeys require a running native window.");
        }

        if (callbacks?.GlobalHotKeyPressed is null)
        {
            throw new InvalidOperationException("A global hotkey handler is required before registration.");
        }

        if (hotKeyRegistered)
        {
            throw new InvalidOperationException("Remove the current global hotkey before registering another.");
        }

        if (nextGlobalHotKeyId > 0xBFFF)
        {
            throw new InvalidOperationException("The window has exhausted its global hotkey registration IDs.");
        }

        HOT_KEY_MODIFIERS modifiers = 0;
        if (hotKey.Alt)
        {
            modifiers |= HOT_KEY_MODIFIERS.MOD_ALT;
        }

        if (hotKey.Control)
        {
            modifiers |= HOT_KEY_MODIFIERS.MOD_CONTROL;
        }

        if (hotKey.Shift)
        {
            modifiers |= HOT_KEY_MODIFIERS.MOD_SHIFT;
        }

        if (hotKey.Windows)
        {
            modifiers |= HOT_KEY_MODIFIERS.MOD_WIN;
        }

        if (hotKey.NoRepeat)
        {
            modifiers |= HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        }

        uint virtualKey = (uint)WindowsUiKeys.ToVirtualKey(hotKey.Key);
        int registrationId = nextGlobalHotKeyId++;
        if (!PInvoke.RegisterHotKey(window, registrationId, modifiers, virtualKey))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Registering the configured global hotkey failed; another application may already own it.");
        }

        activeGlobalHotKeyId = registrationId;
        hotKeyRegistered = true;
    }

    /// <summary>Removes the registered system-wide hotkey; does nothing when none is registered.</summary>
    /// <exception cref="InvalidOperationException">This is not the host's thread.</exception>
    /// <exception cref="ObjectDisposedException">The host has been disposed.</exception>
    /// <exception cref="Win32Exception">Windows refused to remove the registration.</exception>
    public void UnregisterGlobalHotKey()
    {
        ThrowIfDisposed();
        EnsureOwnerThread();
        if (!hotKeyRegistered)
        {
            return;
        }

        if (!PInvoke.UnregisterHotKey(window, activeGlobalHotKeyId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Unregistering the global hotkey failed.");
        }

        hotKeyRegistered = false;
    }

    private void UnregisterGlobalHotKey(HWND hwnd)
    {
        if (!hotKeyRegistered)
        {
            return;
        }

        hotKeyRegistered = false;
        if (!PInvoke.UnregisterHotKey(hwnd, activeGlobalHotKeyId))
        {
            callbackFailure ??= new Win32Exception(
                Marshal.GetLastPInvokeError(), "Unregistering the configured global hotkey failed.");
        }
    }

    private LRESULT WindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            if (message == PInvoke.WM_APP + AutomationMessageOffset)
            {
                RunAutomatedWork();
                return default;
            }

            if (takenOver is not null && !automating && IsDeskInput(message))
            {
                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            if (message == PInvoke.WM_CLOSE)
            {
                if (!PInvoke.DestroyWindow(hwnd))
                {
                    callbackFailure ??= new Win32Exception(
                        Marshal.GetLastPInvokeError(),
                        "Destroying the UI window in response to a close request failed.");
                    PInvoke.PostQuitMessage(1);
                }

                return default;
            }

            if (message == PInvoke.WM_DESTROY)
            {
                UnregisterGlobalHotKey(hwnd);
                window = default;
                StopAnimationTimer(hwnd);
                StopSurfaceAnimationTimer(hwnd);
                StopIdleTrimTimer(hwnd);
                animationTimerActive = false;
                if (!suppressQuit)
                {
                    PInvoke.PostQuitMessage(0);
                }

                return default;
            }

            if (message == PInvoke.WM_SIZE)
            {
                if (wParam.Value == PInvoke.SIZE_MINIMIZED)
                {
                    minimized = true;
                    SetPresentationWindowVisible(false);
                    SynchronizeIdleCacheTrim();
                }
                else if (minimized && wParam.Value == PInvoke.SIZE_RESTORED)
                {
                    minimized = false;
                    if (windowShown)
                    {
                        SetPresentationWindowVisible(true);
                    }

                    SynchronizeIdleCacheTrim();
                }

                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            if (message == PInvoke.WM_ACTIVATE)
            {
                bool active = (wParam.Value & 0xFFFF) != PInvoke.WA_INACTIVE;
                if (windowActive != active)
                {
                    windowActive = active;
                    if (activeChrome.HasFocusAwareBorder)
                    {
                        Invalidate();
                    }
                }

                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            if (message == PInvoke.WM_SETTINGCHANGE && WindowsUiSystem.IsColorSchemeChange(lParam.Value))
            {
                UiAppearance next = WindowsUiSystem.ReadAppearance();
                if (next != appearance)
                {
                    appearance = next;
                    Invalidate();
                }

                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            if (message == PInvoke.WM_MOUSEACTIVATE && options.NoActivate)
            {
                return (LRESULT)(nint)PInvoke.MA_NOACTIVATE;
            }

            if (message == PInvoke.WM_HOTKEY && hotKeyRegistered && (int)wParam.Value == activeGlobalHotKeyId)
            {
                if (callbacks?.GlobalHotKeyPressed?.Invoke(clock.Elapsed.TotalSeconds) == true)
                {
                    Invalidate();
                }

                StartRequestedSurfaceAnimation();
                UpdateSurfacePresentation();
                SynchronizeAnimationTimer();
                return default;
            }

            if (!surfaceAcceptsInput && message is PInvoke.WM_LBUTTONDOWN or PInvoke.WM_LBUTTONUP or
                    PInvoke.WM_MBUTTONDOWN or PInvoke.WM_MBUTTONUP or
                    PInvoke.WM_RBUTTONDOWN or PInvoke.WM_RBUTTONUP or
                    PInvoke.WM_MOUSEMOVE or PInvoke.WM_MOUSELEAVE or PInvoke.WM_MOUSEWHEEL or
                    PInvoke.WM_MOUSEHWHEEL or
                    PInvoke.WM_KEYDOWN or PInvoke.WM_KEYUP or PInvoke.WM_CHAR)
            {
                return default;
            }

            if (message == PInvoke.WM_LBUTTONDOWN)
            {
                int x = ClientX(lParam);
                int y = ClientY(lParam);
                ArrangedElement? target = frameCore.Press(x, y, dpi);
                if (frameCore.HasPress)
                {
                    PInvoke.SetCapture(hwnd);
                }

                DispatchInput(CreateInput(WindowsUiInputKind.PointerDown, x, y, target?.Path));
                return default;
            }

            if (message == PInvoke.WM_LBUTTONUP)
            {
                int x = ClientX(lParam);
                int y = ClientY(lParam);
                PointerRelease release = frameCore.Release(x, y, dpi);
                DispatchInput(CreateInput(WindowsUiInputKind.PointerUp, x, y, release.Released?.Path));
                if (!explicitPointerCapture && PInvoke.GetCapture().Value == hwnd.Value)
                {
                    PInvoke.ReleaseCapture();
                }

                if (release.Activated is { } activated)
                {
                    activate?.Invoke(activated);
                    Invalidate();
                    SynchronizeAnimationTimer();
                    return default;
                }

                return default;
            }

            if (message is PInvoke.WM_MBUTTONDOWN or PInvoke.WM_MBUTTONUP)
            {
                int x = ClientX(lParam);
                int y = ClientY(lParam);
                ArrangedElement? target = frameCore.HitTest(x, y, dpi);
                WindowsUiInputKind kind = message == PInvoke.WM_MBUTTONDOWN
                    ? WindowsUiInputKind.PointerDown
                    : WindowsUiInputKind.PointerUp;
                DispatchInput(CreateInput(kind, x, y, target?.Path, button: WindowsUiPointerButton.Middle));
                return default;
            }

            if (message is PInvoke.WM_RBUTTONDOWN or PInvoke.WM_RBUTTONUP)
            {
                int x = ClientX(lParam);
                int y = ClientY(lParam);
                ArrangedElement? target = frameCore.HitTest(x, y, dpi);
                WindowsUiInputKind kind = message == PInvoke.WM_RBUTTONDOWN
                    ? WindowsUiInputKind.PointerDown
                    : WindowsUiInputKind.PointerUp;
                DispatchInput(CreateInput(kind, x, y, target?.Path, button: WindowsUiPointerButton.Secondary));
                return default;
            }

            if (message == PInvoke.WM_SETCURSOR)
            {
                int hitTest = unchecked((short)(lParam.Value & 0xFFFF));
                if (hitTest == PInvoke.HTCLIENT)
                {
                    ApplyCursor(activeCursor);
                    return new LRESULT(1);
                }

                return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
            }

            if (message == PInvoke.WM_MOUSEMOVE)
            {
                TrackMouseLeave(hwnd);
                int x = ClientX(lParam);
                int y = ClientY(lParam);
                pointerInsideClient = true;
                lastPointerX = x;
                lastPointerY = y;
                string? path = frameCore.HitTest(x, y, dpi)?.Path;
                DispatchInput(CreateInput(WindowsUiInputKind.PointerMoved, x, y, path));
                UpdateResolvedCursor(applyImmediately: true);
                return default;
            }

            if (message is PInvoke.WM_MOUSEWHEEL or PInvoke.WM_MOUSEHWHEEL)
            {
                var point = new Point(ClientX(lParam), ClientY(lParam));
                if (!PInvoke.ScreenToClient(hwnd, &point))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(),
                        "Converting the wheel position to client coordinates failed.");
                }

                string? path = frameCore.HitTest(point.X, point.Y, dpi)?.Path;
                int wheelDelta = unchecked((short)((ulong)wParam.Value >> 16));
                DispatchInput(CreateInput(WindowsUiInputKind.PointerWheel, point.X, point.Y, path,
                    wheelDelta: wheelDelta, horizontalWheel: message == PInvoke.WM_MOUSEHWHEEL));
                return default;
            }

            if (message == PInvoke.WM_DROPFILES)
            {
                // Always release the drop handle, even when the surface is hidden or not taking input.
                (IReadOnlyList<string> paths, int x, int y) = ReadDroppedFiles(new HDROP((nint)wParam.Value));
                if (options.AcceptsFileDrops && surfaceAcceptsInput && paths.Count > 0)
                {
                    string? path = frameCore.HitTest(x, y, dpi)?.Path;
                    DispatchInput(CreateInput(WindowsUiInputKind.FilesDropped, x, y, path, paths: paths));
                }

                return default;
            }

            if (message == PInvoke.WM_MOUSELEAVE)
            {
                trackingMouseLeave = false;
                pointerInsideClient = false;
                DispatchInput(CreateInput(WindowsUiInputKind.PointerLeft, -1, -1, null));
                return default;
            }

            if (message == PInvoke.WM_CAPTURECHANGED)
            {
                if (lParam.Value != (nint)hwnd.Value && (frameCore.HasPress || explicitPointerCapture))
                {
                    frameCore.CancelPress();
                    explicitPointerCapture = false;
                    DispatchInput(CreateInput(WindowsUiInputKind.PointerCaptureLost, -1, -1, null));
                }

                return default;
            }

            if (message == PInvoke.WM_KILLFOCUS)
            {
                frameCore.CancelPress();
                explicitPointerCapture = false;
                if (PInvoke.GetCapture().Value == hwnd.Value)
                {
                    PInvoke.ReleaseCapture();
                }

                DispatchInput(CreateInput(WindowsUiInputKind.FocusLost, -1, -1, null));
                return default;
            }

            if (message is PInvoke.WM_KEYDOWN or PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYDOWN or PInvoke.WM_SYSKEYUP)
            {
                // System keys (Alt and anything with it, and F10) reach the application too, then go on to
                // DefWindowProc so Alt+F4, Alt+Space and the rest keep working.
                bool system = message is PInvoke.WM_SYSKEYDOWN or PInvoke.WM_SYSKEYUP;
                WindowsUiKey? key = WindowsUiKeys.FromVirtualKey(wParam.Value);
                if (key is not null && (!system || surfaceAcceptsInput))
                {
                    bool repeated = (((long)lParam.Value) & (1L << 30)) != 0;
                    WindowsUiInputKind kind = message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN
                        ? WindowsUiInputKind.KeyDown
                        : WindowsUiInputKind.KeyUp;
                    DispatchInput(CreateInput(kind, -1, -1, null, key, repeated));
                    if (!system)
                    {
                        return default;
                    }
                }
            }

            if (message == PInvoke.WM_CHAR)
            {
                char character = unchecked((char)wParam.Value);
                if (!WindowsUiKeys.IsShortcutCharacter(character, IsKeyDown(VIRTUAL_KEY.VK_CONTROL),
                        IsKeyDown(VIRTUAL_KEY.VK_MENU)))
                {
                    DispatchInput(CreateInput(WindowsUiInputKind.Character, -1, -1, null, character: character));
                }

                return default;
            }

            if (message == PInvoke.WM_TIMER)
            {
                uint timerId = (uint)wParam.Value;
                if (timerId == CaretBlinkTimerId)
                {
                    DispatchInput(CreateInput(WindowsUiInputKind.CaretBlink, -1, -1, null));
                    return default;
                }

                if (timerId == IdleTrimTimerId)
                {
                    HandleIdleTrimTick();
                    return default;
                }

                if (timerId == AnimationTimerId)
                {
                    if (!animationTimerActive)
                    {
                        return default;
                    }

                    HandleAnimationTick();
                    return default;
                }

                if (surfaceAnimationTimerId != 0 && timerId == surfaceAnimationTimerId)
                {
                    CompleteSurfaceAnimation();
                    return default;
                }

                if (timerId >= FirstSurfaceAnimationTimerId)
                {
                    return default;
                }
            }

            if (message == PInvoke.WM_APP + InvalidateMessageOffset)
            {
                Volatile.Write(ref invalidationPosted, 0);
                RenderPendingFrame();
                return default;
            }

            if (message == PInvoke.WM_APP + CompositorTickMessageOffset)
            {
                if (compositorClock?.TryConsumeTick() == true && compositorClockActive)
                {
                    HandleAnimationTick();
                }

                return default;
            }

            if (message == PInvoke.WM_APP + CompositorFallbackMessageOffset)
            {
                compositorClockActive = false;
                SynchronizeAnimationTimer();
                return default;
            }

            return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }
        catch (Exception exception)
        {
            callbackFailure ??= exception;
            if (!PInvoke.PostMessage(hwnd, PInvoke.WM_CLOSE, default, default))
            {
                PInvoke.PostQuitMessage(1);
            }

            return default;
        }
    }

    private WindowsUiInputEvent CreateInput(WindowsUiInputKind kind, int x, int y, string? elementPath,
        WindowsUiKey? key = null, bool isRepeat = false, char character = '\0', int wheelDelta = 0,
        bool horizontalWheel = false, WindowsUiPointerButton button = WindowsUiPointerButton.Primary,
        IReadOnlyList<string>? paths = null) =>
        new(kind, frameCore.Frame, elementPath, key, x, y, dpi, clock.Elapsed.TotalSeconds, isRepeat,
            IsKeyDown(VIRTUAL_KEY.VK_SHIFT), IsKeyDown(VIRTUAL_KEY.VK_CONTROL), IsKeyDown(VIRTUAL_KEY.VK_MENU),
            character, wheelDelta, horizontalWheel, button, paths);

    private void DispatchInput(WindowsUiInputEvent input)
    {
        if (callbacks?.Input?.Invoke(input) == true)
        {
            Invalidate();
        }

        StartRequestedSurfaceAnimation();
        UpdateSurfacePresentation();
        SynchronizeAnimationTimer();
        SynchronizeCaretBlinkTimer(input.Kind is WindowsUiInputKind.PointerDown or WindowsUiInputKind.PointerUp or
            WindowsUiInputKind.KeyDown or WindowsUiInputKind.Character or WindowsUiInputKind.PointerWheel);
    }

    private void UpdateSurfacePresentation(bool commitWhenUnchanged = false)
    {
        WindowsUiSurfacePresentation presentation =
            callbacks?.PresentSurface?.Invoke() ?? WindowsUiSurfacePresentation.VisibleRest;
        if (visual is null || surfaceScale is null || surfaceEffect is null || devices is null || dpi == 0)
        {
            surfaceAcceptsInput = presentation.AcceptsInput;
            return;
        }

        if (activeSurfaceAnimation is { } animation)
        {
            bool inputWasEnabledDuringAnimation = surfaceAcceptsInput;
            surfaceAcceptsInput = false;
            bool shouldBeVisible = animation.StartPresentation.IsVisible || animation.EndPresentation.IsVisible;
            SetHostWindowsVisible(shouldBeVisible);

            if (inputWasEnabledDuringAnimation)
            {
                CancelNativeInput();
            }

            return;
        }

        if (surfacePresentation == presentation)
        {
            if (commitWhenUnchanged)
            {
                devices.Composition->Commit();
            }

            return;
        }

        bool wasInputEnabled = surfaceAcceptsInput;
        surfaceAcceptsInput = presentation.AcceptsInput;
        surfacePresentation = presentation;

        float pixelsPerDip = dpi / 96f;
        surfaceScale->SetScaleX(presentation.ScaleX);
        surfaceScale->SetScaleY(presentation.ScaleY);
        surfaceEffect->SetOpacity(presentation.Opacity);
        int inset = PresentationPaddingPixels(dpi);
        visual->SetOffsetX(inset + presentation.OffsetXDips * pixelsPerDip);
        visual->SetOffsetY(inset + presentation.OffsetYDips * pixelsPerDip);
        devices.Composition->Commit();

        SetHostWindowsVisible(presentation.IsVisible);

        if (wasInputEnabled && !surfaceAcceptsInput)
        {
            CancelNativeInput();
        }
    }

    private void StartRequestedSurfaceAnimation()
    {
        WindowsUiSurfaceAnimation? animation =
            callbacks?.SurfaceAnimationRequested?.Invoke(clock.Elapsed.TotalSeconds);
        if (animation is not null)
        {
            StartSurfaceAnimation(animation);
        }
    }

    private void StartSurfaceAnimation(WindowsUiSurfaceAnimation animation)
    {
        if (devices is null || visual is null || surfaceScale is null || surfaceEffect is null || dpi == 0)
        {
            throw new InvalidOperationException("The composition surface is not ready for animation.");
        }

        StopSurfaceAnimationTimer(window);
        bool wasInputEnabled = surfaceAcceptsInput;
        surfaceAcceptsInput = false;
        activeSurfaceAnimation = animation;
        surfacePresentation = animation.StartPresentation;
        if (wasInputEnabled)
        {
            CancelNativeInput();
        }

        var replacements = new List<nint>(5);
        try
        {
            WindowsUiSurfacePresentation start = animation.StartPresentation;
            float pixelsPerDip = dpi / 96f;
            surfaceScale->SetScaleX(start.ScaleX);
            surfaceScale->SetScaleY(start.ScaleY);
            surfaceEffect->SetOpacity(start.Opacity);
            int inset = PresentationPaddingPixels(dpi);
            visual->SetOffsetX(inset + start.OffsetXDips * pixelsPerDip);
            visual->SetOffsetY(inset + start.OffsetYDips * pixelsPerDip);

            long absoluteStartTime = GetAbsoluteStartTime(animation.StartTimeSeconds);
            IDCompositionAnimation* offsetX = CreateNativeAnimation(
                animation.OffsetX, absoluteStartTime, pixelsPerDip, replacements, inset);
            IDCompositionAnimation* offsetY = CreateNativeAnimation(
                animation.OffsetY, absoluteStartTime, pixelsPerDip, replacements, inset);
            IDCompositionAnimation* scaleX = CreateNativeAnimation(
                animation.ScaleX, absoluteStartTime, 1, replacements);
            IDCompositionAnimation* scaleY = CreateNativeAnimation(
                animation.ScaleY, absoluteStartTime, 1, replacements);
            IDCompositionAnimation* opacity = CreateNativeAnimation(
                animation.Opacity, absoluteStartTime, 1, replacements);

            visual->SetOffsetX(offsetX);
            visual->SetOffsetY(offsetY);
            surfaceScale->SetScaleX(scaleX);
            surfaceScale->SetScaleY(scaleY);
            surfaceEffect->SetOpacity(opacity);
            devices.Composition->Commit();
        }
        catch
        {
            ReleaseSurfaceAnimations(replacements);
            throw;
        }

        List<nint> previous = [.. surfaceAnimations];
        surfaceAnimations.Clear();
        surfaceAnimations.AddRange(replacements);
        ReleaseSurfaceAnimations(previous);

        ScheduleSurfaceAnimationCompletion(animation.EndTimeSeconds);
        bool shouldBeVisible = animation.StartPresentation.IsVisible || animation.EndPresentation.IsVisible;
        SetHostWindowsVisible(shouldBeVisible);
    }

    private IDCompositionAnimation* CreateNativeAnimation(
        WindowsUiAnimationTrack track,
        long absoluteStartTime,
        float valueScale,
        List<nint> owner,
        float valueOffset = 0)
    {
        IDCompositionAnimation* animation = null;
        devices!.Composition->CreateAnimation(&animation);
        owner.Add((nint)animation);

        IReadOnlyList<WindowsUiAnimationKeyframe> keyframes = track.Keyframes;
        for (int index = 0; index < keyframes.Count - 1; index++)
        {
            WindowsUiAnimationKeyframe from = keyframes[index];
            WindowsUiAnimationKeyframe to = keyframes[index + 1];
            float slope = (to.Value - from.Value) / (float)(to.TimeSeconds - from.TimeSeconds);
            animation->AddCubic(from.TimeSeconds, from.Value * valueScale + valueOffset, slope * valueScale, 0, 0);
        }

        WindowsUiAnimationKeyframe last = keyframes[^1];
        animation->End(track.DurationSeconds, last.Value * valueScale + valueOffset);
        animation->SetAbsoluteBeginTime(absoluteStartTime);
        return animation;
    }

    private long GetAbsoluteStartTime(double startTimeSeconds)
    {
        double deltaSeconds = startTimeSeconds - clock.Elapsed.TotalSeconds;
        double start = Stopwatch.GetTimestamp() + deltaSeconds * Stopwatch.Frequency;
        if (!double.IsFinite(start) || start < long.MinValue || start > long.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(startTimeSeconds),
                "The animation start time is outside the QPC range.");
        }

        return (long)Math.Round(start);
    }

    private void ScheduleSurfaceAnimationCompletion(double endTimeSeconds)
    {
        double delayMilliseconds = Math.Ceiling(Math.Max(0, endTimeSeconds - clock.Elapsed.TotalSeconds) * 1000);
        if (!double.IsFinite(delayMilliseconds) || delayMilliseconds > uint.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(endTimeSeconds),
                "The animation duration exceeds the Win32 timer range.");
        }

        uint timerId = AllocateSurfaceAnimationTimerId();
        uint interval = (uint)Math.Max(1, delayMilliseconds);
        nuint createdTimerId = PInvoke.SetTimer(window, timerId, interval, null);
        if (createdTimerId == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Starting the surface animation completion timer failed.");
        }

        surfaceAnimationTimerId = checked((uint)createdTimerId);
    }

    private uint AllocateSurfaceAnimationTimerId()
    {
        uint timerId = nextSurfaceAnimationTimerId++;
        if (timerId < FirstSurfaceAnimationTimerId)
        {
            timerId = FirstSurfaceAnimationTimerId;
            nextSurfaceAnimationTimerId = FirstSurfaceAnimationTimerId + 1;
        }

        return timerId;
    }

    private void CompleteSurfaceAnimation()
    {
        uint timerId = surfaceAnimationTimerId;
        surfaceAnimationTimerId = 0;
        if (!PInvoke.KillTimer(window, timerId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Stopping the surface animation completion timer failed.");
        }

        if (activeSurfaceAnimation is not { } animation)
        {
            return;
        }

        double nowSeconds = clock.Elapsed.TotalSeconds;
        if (nowSeconds < animation.EndTimeSeconds)
        {
            ScheduleSurfaceAnimationCompletion(animation.EndTimeSeconds);
            return;
        }

        callbacks!.SurfaceAnimationCompleted!(nowSeconds);
        activeSurfaceAnimation = null;
        surfacePresentation = null;
        UpdateSurfacePresentation();
        ReleaseSurfaceAnimations(surfaceAnimations);
        surfaceAnimations.Clear();
        SynchronizeAnimationTimer();
    }

    private void StopSurfaceAnimationTimer(HWND hwnd)
    {
        if (surfaceAnimationTimerId == 0)
        {
            return;
        }

        uint timerId = surfaceAnimationTimerId;
        surfaceAnimationTimerId = 0;
        if (!PInvoke.KillTimer(hwnd, timerId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(),
                "Stopping the surface animation completion timer failed.");
        }
    }

    private static void ReleaseSurfaceAnimations(List<nint> animations)
    {
        for (int index = animations.Count - 1; index >= 0; index--)
        {
            WindowsComOwner.Release(animations[index]);
        }
    }

    private void CancelNativeInput()
    {
        frameCore.CancelPress();
        trackingMouseLeave = false;
        if (PInvoke.GetCapture().Value == window.Value)
        {
            PInvoke.ReleaseCapture();
        }

        DispatchInput(CreateInput(WindowsUiInputKind.FocusLost, -1, -1, null));
    }

    private void HandleAnimationTick()
    {
        bool hasSceneAnimations = callbacks?.HasActiveAnimations?.Invoke() == true;
        bool hasPendingAtlas = renderer?.HasPendingAtlasWork == true;
        if (hasSceneAnimations)
        {
            (double elapsedSeconds, double deltaSeconds) =
                animationTiming.Sample(clock.Elapsed.TotalSeconds);
            if (callbacks!.AdvanceAnimationFrame is not null)
            {
                callbacks.AdvanceAnimationFrame(elapsedSeconds, deltaSeconds);
            }
            else
            {
                callbacks.AdvanceAnimations!(elapsedSeconds);
            }
        }

        if (hasSceneAnimations || hasPendingAtlas)
        {
            Invalidate();
        }

        SynchronizeAnimationTimer();
    }

    private void SynchronizeAnimationTimer()
    {
        if (window.IsNull)
        {
            return;
        }

        bool shouldRun = (callbacks?.HasActiveAnimations?.Invoke() == true) ||
                         (renderer?.HasPendingAtlasWork == true);
        bool isRunning = compositorClockActive || animationTimerActive;
        if (shouldRun == isRunning)
        {
            return;
        }

        if (shouldRun)
        {
            if (compositorClock?.Start() == true)
            {
                animationTiming.Start(clock.Elapsed.TotalSeconds);
                compositorClockActive = true;
                return;
            }

            if (PInvoke.SetTimer(window, AnimationTimerId, AnimationIntervalMilliseconds, null) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Starting the UI animation timer failed.");
            }

            animationTiming.Start(clock.Elapsed.TotalSeconds);
            animationTimerActive = true;
        }
        else
        {
            StopAnimationTimer(window);
        }
    }

    private void SynchronizeCaretBlinkTimer(bool restart = false)
    {
        if (window.IsNull)
        {
            return;
        }

        bool shouldRun = windowShown && surfaceAcceptsInput && callbacks?.HasFocusedTextEditor?.Invoke() == true;
        if (!shouldRun)
        {
            StopCaretBlinkTimer(window);
            return;
        }

        if (caretBlinkTimerActive && !restart)
        {
            return;
        }

        StopCaretBlinkTimer(window);
        if (PInvoke.SetTimer(window, CaretBlinkTimerId, CaretBlinkIntervalMilliseconds, null) == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Starting the text caret timer failed.");
        }

        caretBlinkTimerActive = true;
    }

    private void StopCaretBlinkTimer(HWND hwnd)
    {
        if (!caretBlinkTimerActive)
        {
            return;
        }

        caretBlinkTimerActive = false;
        if (!PInvoke.KillTimer(hwnd, CaretBlinkTimerId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Stopping the text caret timer failed.");
        }
    }

    private void StopAnimationTimer(HWND hwnd)
    {
        if (compositorClockActive)
        {
            compositorClockActive = false;
            compositorClock?.Stop();
        }

        if (!animationTimerActive)
        {
            return;
        }

        animationTimerActive = false;
        if (!PInvoke.KillTimer(hwnd, AnimationTimerId))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Stopping the UI animation timer failed.");
        }
    }

    private void TrackMouseLeave(HWND hwnd)
    {
        // Windows would report at once that its own mouse isn't here.
        if (trackingMouseLeave || automating)
        {
            return;
        }

        var tracking = new TRACKMOUSEEVENT
        {
            cbSize = (uint)sizeof(TRACKMOUSEEVENT),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE,
            hwndTrack = hwnd
        };
        if (!PInvoke.TrackMouseEvent(&tracking))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Tracking pointer leave failed.");
        }

        trackingMouseLeave = true;
    }

    private static bool IsKeyDown(VIRTUAL_KEY key) => PInvoke.GetKeyState((int)key) < 0;

    private void SynchronizeIdleCacheTrim()
    {
        if (window.IsNull || disposed)
        {
            return;
        }

        bool isHidden = !windowShown || minimized;
        double now = clock.Elapsed.TotalSeconds;
        CacheTrimStage? transition = idleCacheTrimPolicy.Advance(isHidden, now);
        ApplyIdleTrimTransition(transition);
        ScheduleNextIdleTrimTimer(now);
    }

    private void HandleIdleTrimTick()
    {
        if (window.IsNull || disposed)
        {
            return;
        }

        StopIdleTrimTimer(window);
        bool isHidden = !windowShown || minimized;
        double now = clock.Elapsed.TotalSeconds;
        CacheTrimStage? transition = idleCacheTrimPolicy.Advance(isHidden, now);
        ApplyIdleTrimTransition(transition);
        ScheduleNextIdleTrimTimer(now);
    }

    private void ApplyIdleTrimTransition(CacheTrimStage? transition)
    {
        if (transition == CacheTrimStage.Shallow)
        {
            TrimCaches(retainTextLayouts: 128);
        }
        else if (transition == CacheTrimStage.Deep)
        {
            TrimCaches(retainTextLayouts: 0);
        }
    }

    private void ScheduleNextIdleTrimTimer(double nowSeconds)
    {
        if (window.IsNull || disposed)
        {
            return;
        }

        double? delaySeconds = idleCacheTrimPolicy.NextDelaySeconds(nowSeconds);
        if (delaySeconds is not { } remaining)
        {
            StopIdleTrimTimer(window);
            return;
        }

        uint delayMs = (uint)Math.Clamp(Math.Ceiling(remaining * 1000.0), 100, int.MaxValue);
        if (PInvoke.SetTimer(window, IdleTrimTimerId, delayMs, null) != 0)
        {
            idleTrimTimerActive = true;
        }
    }

    private void StopIdleTrimTimer(HWND hwnd)
    {
        if (!idleTrimTimerActive || hwnd.IsNull)
        {
            return;
        }

        idleTrimTimerActive = false;
        PInvoke.KillTimer(hwnd, IdleTrimTimerId);
    }

    private void RenderPendingFrame()
    {
        if (describe is null)
        {
            return;
        }

        frameStats?.BeginFrame();
        describeBuilder.BeginHostPass(CurrentViewport(), appearance);
        try
        {
            describe(describeBuilder, text!);
            frameStats?.MarkDescribed();
            RenderFrame(describeBuilder);
        }
        finally
        {
            describeBuilder.EndHostPass();
        }
    }

    /// <summary>The window's size in DIPs and its scale, for <see cref="UiBuilder.Viewport"/>.</summary>
    private UiViewport CurrentViewport() =>
        new(FrameCore.ToDips(bounds.Width, dpi), FrameCore.ToDips(bounds.Height, dpi), dpi / 96f);

    private void RenderFrame(UiBuilder builder)
    {
        WindowsUiWindowChrome nextChrome = callbacks?.PresentChrome?.Invoke() ?? options.Chrome;
        bool chromeChanged = nextChrome != activeChrome;
        if (chromeChanged)
        {
            nextChrome.Validate(nameof(callbacks.PresentChrome));
            ApplyChromeChange(nextChrome);
        }

        WindowsUiChromeGeometry geometry = ChromeGeometry(bounds, dpi, activeChrome);
        int shadowMarginPx = geometry.ShadowMarginPixels;
        float width = FrameCore.ToDips(bounds.Width, dpi);
        float height = FrameCore.ToDips(bounds.Height, dpi);
        ElementFrame frame = frameCore.Arrange(builder, bounds.Width, bounds.Height, dpi,
            arrangedWatcher is null ? callbacks?.PresentFrame : PresentWatchedFrame);
        frameStats?.MarkArranged();
        bool hadPendingAtlas = renderer?.HasPendingAtlasWork == true;
        bool focusChanged = activeChrome.HasFocusAwareBorder && renderedWindowActive != windowActive;
        DirtyRegionResult dirty = frameCore.DirtyRegion(hadPendingAtlas || chromeChanged || focusChanged,
            bounds.Width, bounds.Height, dpi);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (dirty.Kind != DirtyRegionKind.Unchanged)
            {
                RECT? updateRect = dirty.Kind == DirtyRegionKind.Partial
                    ? new RECT
                    {
                        left = dirty.Rect.Left + shadowMarginPx,
                        top = dirty.Rect.Top + shadowMarginPx,
                        right = dirty.Rect.Right + shadowMarginPx,
                        bottom = dirty.Rect.Bottom + shadowMarginPx
                    }
                    : null;

                bool prepared = renderer!.PrepareEncoded(frameCore.EncodedCommands, dpi);
                bool drawn = prepared && devices!.DrawIntoSurface(
                    surface!,
                    geometry.SurfaceSize.Width,
                    geometry.SurfaceSize.Height,
                    dpi,
                    updateRect,
                    (Devices: devices!, Renderer: renderer!, FrameCore: frameCore, Dpi: dpi, Chrome: activeChrome,
                        ContentBounds: new DrawRect(0, 0, width, height), IsActive: windowActive),
                    static (state, context) =>
                    {
                        WindowChromeCommands.DrawShadow(state.Devices, context, state.Chrome, state.ContentBounds);
                        state.Renderer.Draw(state.FrameCore.EncodedCommands, context, state.Dpi);
                        WindowChromeCommands.DrawBorder(state.Devices, context, state.Chrome, state.ContentBounds,
                            state.IsActive);
                    },
                    shadowMarginPx);

                if (!drawn)
                {
                    if (attempt == 0)
                    {
                        RecoverGraphicsDevice();
                        dirty = DirtyRegionResult.FullSurface;
                        continue;
                    }

                    throw new InvalidOperationException("Graphics device recovery failed after device loss.");
                }

                frameCore.MarkRendered();
                renderedWindowActive = windowActive;
            }

            try
            {
                StartRequestedSurfaceAnimation();
                UpdateSurfacePresentation(commitWhenUnchanged: true);
            }
            catch (COMException exception) when (attempt == 0 && WindowsGraphicsDevice.IsDeviceLost(exception.HResult))
            {
                RecoverGraphicsDevice();
                dirty = DirtyRegionResult.FullSurface;
                continue;
            }

            break;
        }

        UpdateResolvedCursor(applyImmediately: pointerInsideClient || cursorOverride.HasValue);
        SynchronizeAnimationTimer();
        frameStats?.EndFrame((int)dirty.Kind);
    }

    private void ApplyChromeChange(WindowsUiWindowChrome nextChrome)
    {
        WindowsUiChromeGeometry oldGeometry = ChromeGeometry(bounds, dpi, activeChrome);
        WindowsUiChromeGeometry newGeometry = ChromeGeometry(bounds, dpi, nextChrome);
        activeChrome = nextChrome;

        if (devices is null || visual is null || surfaceScale is null || surface is null)
        {
            return;
        }

        if (newGeometry.NeedsPresentationWindow && presentationWindow.IsNull)
        {
            CreatePresentationWindow();
            if (windowShown && !minimized)
            {
                SetPresentationWindowVisible(true);
            }

            RebuildCompositionTree();
            return;
        }

        if (!presentationWindow.IsNull && oldGeometry.PresentationBounds != newGeometry.PresentationBounds)
        {
            ScreenPixelRect nextPresentationBounds = newGeometry.PresentationBounds;
            if (!PInvoke.SetWindowPos(
                    presentationWindow,
                    default,
                    nextPresentationBounds.X,
                    nextPresentationBounds.Y,
                    nextPresentationBounds.Width,
                    nextPresentationBounds.Height,
                    SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(),
                    "Resizing the presentation window for chrome update failed.");
            }
        }

        if (oldGeometry.SurfaceSize != newGeometry.SurfaceSize)
        {
            IDCompositionSurface* replacement = devices.CreateSurface(
                newGeometry.SurfaceSize.Width,
                newGeometry.SurfaceSize.Height);
            IDCompositionSurface* previous = surface;
            try
            {
                visual->SetContent((IUnknown*)replacement);
                surface = replacement;
                replacement = null;
                surfaceScale->SetCenterX(newGeometry.SurfaceSize.Width / 2f);
                surfaceScale->SetCenterY(newGeometry.SurfaceSize.Height / 2f);
                visual->SetOffsetX(newGeometry.PresentationPaddingPixels);
                visual->SetOffsetY(newGeometry.PresentationPaddingPixels);
                surfacePresentation = null;
                frameCore.ForgetRendered();
            }
            finally
            {
                WindowsComOwner.Release(replacement);
                WindowsComOwner.Release(previous);
            }
        }
    }

    private void RebuildCompositionTree()
    {
        IDCompositionScaleTransform* ownedScale = surfaceScale;
        surfaceScale = null;
        WindowsComOwner.Release(ownedScale);
        IDCompositionEffectGroup* ownedEffect = surfaceEffect;
        surfaceEffect = null;
        WindowsComOwner.Release(ownedEffect);
        IDCompositionSurface* ownedSurface = surface;
        surface = null;
        WindowsComOwner.Release(ownedSurface);
        IDCompositionVisual* ownedVisual = visual;
        visual = null;
        WindowsComOwner.Release(ownedVisual);
        IDCompositionTarget* ownedTarget = target;
        target = null;
        WindowsComOwner.Release(ownedTarget);
        ReleaseSurfaceAnimations(surfaceAnimations);
        surfaceAnimations.Clear();
        activeSurfaceAnimation = null;
        surfacePresentation = null;
        frameCore.ForgetRendered();

        BuildCompositionTree();
    }

    private void UpdateResolvedCursor(bool applyImmediately)
    {
        UiCursor next = cursorOverride ?? frameCore.ResolveCursor(pointerInsideClient, lastPointerX, lastPointerY, dpi);

        bool changed = next != activeCursor;
        activeCursor = next;

        if (applyImmediately &&
            !window.IsNull &&
            (changed || cursorOverride.HasValue) &&
            (pointerInsideClient || PInvoke.GetCapture().Value == window.Value))
        {
            ApplyCursor(activeCursor);
        }
    }

    private void ApplyCursor(UiCursor cursor)
    {
        if (cursor == UiCursor.None)
        {
            PInvoke.SetCursor(default);
            return;
        }

        PInvoke.SetCursor(GetStandardCursor(cursor));
    }

    private HCURSOR GetStandardCursor(UiCursor cursor)
    {
        if (cursorHandles.TryGetValue(cursor, out HCURSOR cached))
        {
            return cached;
        }

        PCWSTR resourceId = cursor switch
        {
            UiCursor.Pointer => PInvoke.IDC_HAND,
            UiCursor.Text => PInvoke.IDC_IBEAM,
            UiCursor.Crosshair => PInvoke.IDC_CROSS,
            UiCursor.Move => PInvoke.IDC_SIZEALL,
            UiCursor.NotAllowed => PInvoke.IDC_NO,
            UiCursor.Wait => PInvoke.IDC_WAIT,
            UiCursor.Progress => PInvoke.IDC_APPSTARTING,
            UiCursor.Help => PInvoke.IDC_HELP,
            UiCursor.ResizeHorizontal => PInvoke.IDC_SIZEWE,
            UiCursor.ResizeVertical => PInvoke.IDC_SIZENS,
            UiCursor.ResizeNwSe => PInvoke.IDC_SIZENWSE,
            UiCursor.ResizeNeSw => PInvoke.IDC_SIZENESW,
            _ => PInvoke.IDC_ARROW
        };

        HCURSOR loaded = PInvoke.LoadCursor(default, resourceId);
        if (loaded.IsNull && cursor != UiCursor.Default)
        {
            loaded = PInvoke.LoadCursor(default, PInvoke.IDC_ARROW);
        }

        cursorHandles[cursor] = loaded;
        return loaded;
    }

    private void RecoverGraphicsDevice()
    {
        IDCompositionScaleTransform* ownedScale = surfaceScale;
        surfaceScale = null;
        WindowsComOwner.Release(ownedScale);
        IDCompositionEffectGroup* ownedEffect = surfaceEffect;
        surfaceEffect = null;
        WindowsComOwner.Release(ownedEffect);
        IDCompositionSurface* ownedSurface = surface;
        surface = null;
        WindowsComOwner.Release(ownedSurface);
        IDCompositionVisual* ownedVisual = visual;
        visual = null;
        WindowsComOwner.Release(ownedVisual);
        IDCompositionTarget* ownedTarget = target;
        target = null;
        WindowsComOwner.Release(ownedTarget);
        ReleaseSurfaceAnimations(surfaceAnimations);
        surfaceAnimations.Clear();
        activeSurfaceAnimation = null;
        surfacePresentation = null;
        frameCore.ForgetRendered();

        renderer?.Dispose();
        renderer = null;
        devices?.Dispose();
        devices = null;

        devices = new WindowsGraphicsDevice(softwareRendering);
        renderer = new WindowsCommandRenderer(devices, text!);
        BuildCompositionTree();
    }

    private Action<UiBuilder, ITextLayoutMeasurer>? describe;
    private Action<ArrangedElement>? activate;

    private static int ClientX(LPARAM value) => unchecked((short)(value.Value & 0xFFFF));
    private static int ClientY(LPARAM value) => unchecked((short)((value.Value >> 16) & 0xFFFF));

    private void DisposeResources()
    {
        Exception? failure = null;

        void Attempt(Action release)
        {
            try
            {
                release();
            }
            catch (Exception exception)
            {
                failure ??= exception;
            }
        }

        if (!presentationWindow.IsNull)
        {
            HWND ownedPresentationWindow = presentationWindow;
            presentationWindow = default;
            presentationWindowShown = false;
            Attempt(() =>
            {
                if (!PInvoke.DestroyWindow(ownedPresentationWindow))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(),
                        "Destroying the presentation window failed.");
                }
            });
        }

        Attempt(() => compositorClock?.Dispose());
        compositorClock = null;
        compositorClockActive = false;

        if (!window.IsNull)
        {
            HWND ownedWindow = window;
            window = default;
            UnregisterGlobalHotKey(ownedWindow);
            Attempt(() => StopAnimationTimer(ownedWindow));
            Attempt(() => StopCaretBlinkTimer(ownedWindow));
            Attempt(() => StopSurfaceAnimationTimer(ownedWindow));
            Attempt(() => StopIdleTrimTimer(ownedWindow));
            Attempt(() =>
            {
                if (!PInvoke.DestroyWindow(ownedWindow))
                {
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "Destroying the UI window failed.");
                }
            });
            ActiveWindows.TryRemove((nint)ownedWindow.Value, out _);
        }

        IDCompositionScaleTransform* ownedScale = surfaceScale;
        surfaceScale = null;
        Attempt(() => WindowsComOwner.Release(ownedScale));
        IDCompositionEffectGroup* ownedEffect = surfaceEffect;
        surfaceEffect = null;
        Attempt(() => WindowsComOwner.Release(ownedEffect));
        IDCompositionSurface* ownedSurface = surface;
        surface = null;
        Attempt(() => WindowsComOwner.Release(ownedSurface));
        IDCompositionVisual* ownedVisual = visual;
        visual = null;
        Attempt(() => WindowsComOwner.Release(ownedVisual));
        IDCompositionTarget* ownedTarget = target;
        target = null;
        Attempt(() => WindowsComOwner.Release(ownedTarget));
        Attempt(() => ReleaseSurfaceAnimations(surfaceAnimations));
        surfaceAnimations.Clear();
        activeSurfaceAnimation = null;
        Attempt(frameCore.ReleaseLayout);
        Attempt(() => renderer?.Dispose());
        renderer = null;
        Attempt(() => text?.Dispose());
        text = null;
        Attempt(() => devices?.Dispose());
        devices = null;
        frameStats?.Write();

        if (classRegistered)
        {
            classRegistered = false;
            Attempt(UnregisterWindowClass);
        }

        if (presentationClassRegistered)
        {
            presentationClassRegistered = false;
            Attempt(UnregisterPresentationWindowClass);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    private void UnregisterWindowClass()
    {
        fixed (char* classNamePointer = className)
        {
            if (!PInvoke.UnregisterClass(classNamePointer, module))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), "Unregistering the UI window class failed.");
            }
        }
    }

    private void UnregisterPresentationWindowClass()
    {
        fixed (char* classNamePointer = presentationClassName)
        {
            if (!PInvoke.UnregisterClass(classNamePointer, module))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(),
                    "Unregistering the presentation window class failed.");
            }
        }
    }

    private void EnsureOwnerThread()
    {
        if (Environment.CurrentManagedThreadId != ownerThreadId)
        {
            throw new InvalidOperationException(
                "Window, rendering, and composition work must remain on the host's owning UI thread.");
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
    }
}