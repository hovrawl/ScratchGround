namespace ScratchGround;

/// <summary>
/// The base class for an app window: derive from it, describe the UI in <see cref="Describe"/>, handle clicks in
/// <see cref="OnActivate"/>, and call <see cref="Run"/> from <c>Main</c>.
/// </summary>
/// <remarks>
/// <para>
/// The window is borderless: no frame, title bar, caption buttons or resize edges. The user can't move or resize it
/// unless the app does so with <see cref="WindowsUiHost.SetBounds"/> (for example from a drag on a title-bar element),
/// and closing or minimising is up to the app (<see cref="WindowsUiHost.Close"/>,
/// <see cref="WindowsUiHost.Minimize"/>); Alt+F4 still closes it. The host does not follow DPI changes by itself:
/// when the window should move to a monitor with another DPI, call <see cref="WindowsUiHost.SetBounds"/> with that
/// monitor's DPI. The app needs a PerMonitorV2 DPI-awareness manifest, or it looks blurry on scaled displays.
/// </para>
/// <para>
/// Everything runs on the thread that constructed the window: construct it, call <see cref="Run"/> and dispose it on
/// the same thread, normally the <c>[STAThread]</c> <c>Main</c> thread. Every hook below runs on that thread too. From
/// background threads use only <see cref="WindowsUiHost.PostInvalidate"/> and <see cref="WindowsUiHost.PostClose"/>;
/// most other host members throw <see cref="InvalidOperationException"/> off that thread.
/// </para>
/// <para>
/// An exception thrown from <see cref="Describe"/> or any hook closes the window, ends <see cref="Run"/>, and is
/// rethrown from it with its original stack trace. The window is not usable after that; dispose it.
/// </para>
/// <para>
/// The app owns all policy: focus, what keys mean, widgets, placement and animation. The library draws what
/// <see cref="Describe"/> returns and reports input.
/// </para>
/// </remarks>
/// <example>
/// A minimal window with a close button:
/// <code>
/// using ScratchGround;
///
/// internal sealed class MyWindow : WindowsUiWindow
/// {
///     public MyWindow() : base(CreateOptions())
///     {
///     }
///
///     private static WindowsUiHostOptions CreateOptions()
///     {
///         WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
///         PixelSize size = WindowsUiGeometry.ToPixels(480, 320, monitor.Dpi);
///         return new WindowsUiHostOptions("My app", WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size));
///     }
///
///     protected override IReadOnlyList&lt;ElementDescription&gt; Describe(ITextLayoutMeasurer layout)
///     {
///         var ui = new UiBuilder();
///         using (ui.OpenElement("root", new ElementOptions
///                {
///                    Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8)
///                    {
///                        Width = ElementSize.Grow,
///                        Height = ElementSize.Grow
///                    },
///                    Background = new ElementBackground(new DrawColor(0.12f, 0.12f, 0.14f), 12)
///                }))
///         {
///             using (ui.OpenElement("close", new ElementOptions
///                    {
///                        Layout = new ElementLayout(ElementDirection.Row, Padding: 8),
///                        Background = new ElementBackground(new DrawColor(0.55f, 0.20f, 0.23f), 6),
///                        Interaction = new ElementInteraction("close", 6)
///                    }))
///             {
///                 using (ui.OpenElement("label", new ElementOptions
///                        {
///                            Text = new ElementText(
///                                "Close", new TextStyle("Segoe UI", 13, 600), new DrawColor(1, 1, 1))
///                        }))
///                 {
///                 }
///             }
///         }
///
///         return ui.Complete();
///     }
///
///     protected override void OnActivate(ArrangedElement element)
///     {
///         switch (element.Options.Interaction?.Action)
///         {
///             case "close":
///                 Host.Close();
///                 break;
///         }
///     }
/// }
///
/// internal static class Program
/// {
///     [STAThread]
///     private static int Main()
///     {
///         using var window = new MyWindow();
///         return window.Run();
///     }
/// }
/// </code>
/// </example>
public abstract class WindowsUiWindow : IDisposable, IUiAutomationHost
{
    private bool hasRun;
    private bool disposed;

    /// <summary>Creates the window's host from the given options. The native window is created when
    /// <see cref="Run"/> starts.</summary>
    /// <param name="options">The window's title, bounds and behaviour.</param>
    /// <remarks>The calling thread becomes the window's UI thread; <see cref="Run"/> and <see cref="Dispose"/> must
    /// be called on it.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    protected WindowsUiWindow(WindowsUiHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Host = new WindowsUiHost(options);
    }

    /// <summary>The host that owns the native window and rendering. Use it to close, minimise, move or redraw the
    /// window, capture the pointer, register hotkeys and show file dialogs.</summary>
    protected WindowsUiHost Host { get; }

    /// <summary>Creates and shows the window, then runs its message loop until the window closes.</summary>
    /// <returns>The exit code: 0 after a normal close.</returns>
    /// <remarks>Blocks the calling thread for the window's lifetime. A window can run only once; dispose it after
    /// <see cref="Run"/> returns or throws.</remarks>
    /// <exception cref="ObjectDisposedException">The window has been disposed.</exception>
    /// <exception cref="InvalidOperationException"><see cref="Run"/> was already called, or this is not the thread
    /// that constructed the window.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">Windows refused to create the window or register
    /// <see cref="WindowsUiHostOptions.HotKey"/> (another program may own it).</exception>
    /// <exception cref="Exception">Any exception thrown from <see cref="Describe"/> or a hook, rethrown after the
    /// window closes.</exception>
    public int Run()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (hasRun)
        {
            throw new InvalidOperationException("An application window can only be run once.");
        }

        hasRun = true;
        return Host.Run(Describe, OnActivate, CreateCallbacks());
    }

    /// <summary>Releases the app's resources (<see cref="DisposeApplicationResources"/>) and then the host. Call it
    /// after <see cref="Run"/> returns, on the same thread; later calls do nothing.</summary>
    /// <exception cref="AggregateException">Releasing the app's resources or the host failed; for example the
    /// window is still running or this is not its thread.</exception>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        List<Exception> failures = [];
        try
        {
            DisposeApplicationResources();
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        try
        {
            Host.Dispose();
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("One or more application window resources could not be disposed.", failures);
        }
    }

    /// <summary>The host, for tests and tools.</summary>
    internal WindowsUiHost WindowHost => Host;

    string IUiAutomationHost.AutomationName => Host.AutomationName;
    ElementFrame? IUiAutomationHost.PresentedFrame => Host.PresentedFrame;
    float IUiAutomationHost.PixelScale => Host.Dpi / 96f;
    bool IUiAutomationHost.IsAnimating => Host.IsAnimating;
    bool IUiAutomationHost.IsFramePending => Host.IsFramePending;
    Exception? IUiAutomationHost.StoppedBy => Host.StoppedBy;
    void IUiAutomationHost.WatchArranged(Action<ElementFrame>? arranged) => Host.WatchArranged(arranged);
    Task IUiAutomationHost.AutomateAsync(Action action) => Host.AutomateAsync(action);
    void IUiAutomationHost.Automate(in AutomatedInput input) => Host.Automate(input);
    (int Width, int Height, byte[] Rgba)? IUiAutomationHost.DrawPicture() => Host.AutomatedPicture();

    internal WindowsUiHostCallbacks CreateCallbacks() => new()
    {
        Started = OnStarted,
        HasFocusedTextEditor = IsTextEditorFocused,
        Input = OnInput,
        HasActiveAnimations = HasActiveAnimations,
        AdvanceAnimationFrame = AdvanceAnimationFrame,
        PresentFrame = PresentFrame,
        PresentChrome = PresentChrome,
        PresentSurface = HasSurfacePresentation ? PresentSurface : null,
        SurfaceAnimationRequested = HasSurfacePresentation ? RequestSurfaceAnimation : null,
        SurfaceAnimationCompleted = HasSurfacePresentation ? CompleteSurfaceAnimation : null,
        GlobalHotKeyPressed = OnGlobalHotKeyPressed
    };

    /// <summary>Runs once after the window is created and its first frame is drawn, before the message loop starts.
    /// Start loading data or background work here.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>Describes the whole UI for one frame into the host-owned <paramref name="ui"/> builder.</summary>
    /// <param name="ui">The host-owned reusable builder for this frame. Do not keep or mutate it outside <see cref="Describe"/>.</param>
    /// <param name="layout">The host's DirectWrite text measurer, for measuring text while describing (for example to
    /// size a column to its widest label).</param>
    /// <remarks>
    /// <para>
    /// Called for the first frame and every time the host redraws: after an activation, after <see cref="OnInput"/>
    /// or <see cref="OnGlobalHotKeyPressed"/> returns true, on every animation frame while
    /// <see cref="HasActiveAnimations"/> is true, after <see cref="WindowsUiHost.Invalidate"/> or
    /// <see cref="WindowsUiHost.PostInvalidate"/>, and after <see cref="WindowsUiHost.SetBounds"/>. Build the
    /// description from app state each time and keep it quick; don't change state here.
    /// </para>
    /// <para>
    /// A description that breaks a layout rule throws and ends <see cref="Run"/>. The ScratchGround.Ui analyzers flag
    /// most of these while you type: text elements must be leaves (rule SGUI002); interactive elements need a named id
    /// and a non-empty action (SGUI003); sibling ids must be unique (SGUI004); padding and gap must be whole numbers of
    /// 0 or more (SGUI005); every <see cref="UiBuilder.OpenElement"/> scope must be disposed (SGUI006); and more
    /// elements than <see cref="WindowsUiHostOptions.LayoutCapacity"/> allows also throw.
    /// </para>
    /// </remarks>
    protected abstract void Describe(UiBuilder ui, ITextLayoutMeasurer layout);

    /// <summary>Called when the user clicks an interactive element: a primary press and release on the same element
    /// that has <see cref="ElementOptions.Interaction"/>.</summary>
    /// <param name="element">The clicked element. Read <c>element.Options.Interaction?.Action</c> (and
    /// <see cref="ElementInteraction.Payload"/>) to decide what to do.</param>
    /// <remarks>Runs after <see cref="OnInput"/> has seen the <see cref="WindowsUiInputKind.PointerUp"/>. The host
    /// redraws afterwards, so change state here and let <see cref="Describe"/> show it. Keyboard activation (Enter,
    /// Space) is not built in; handle it in <see cref="OnInput"/> if the app wants it.</remarks>
    protected virtual void OnActivate(ArrangedElement element)
    {
    }

    /// <summary>Return true while an app-owned text editor has focus, so the host sends
    /// <see cref="WindowsUiInputKind.CaretBlink"/> ticks to <see cref="OnInput"/>. Checked after each input
    /// event.</summary>
    /// <returns>Whether a text editor has focus.</returns>
    protected virtual bool IsTextEditorFocused() => false;

    /// <summary>Receives every input event: pointer, keys, typed characters, wheel, caret blinks, focus loss and file
    /// drops.</summary>
    /// <param name="input">The event. See <see cref="WindowsUiInputKind"/> for what each kind carries.</param>
    /// <returns>True when app state changed and the window must be redrawn (<see cref="Describe"/> runs again);
    /// false to leave the frame as it is.</returns>
    /// <remarks>Clicks on interactive elements also arrive at <see cref="OnActivate"/>; use this for everything
    /// else, such as shortcuts, text editing, scrolling, hover and drags.</remarks>
    protected virtual bool OnInput(WindowsUiInputEvent input) => false;

    /// <summary>Return true while app-owned animation is running, so the host keeps calling
    /// <see cref="AdvanceAnimations"/> and redrawing once per compositor frame.</summary>
    /// <returns>Whether animation frames are needed.</returns>
    /// <remarks>Return false as soon as animations settle; while it returns true the window redraws every frame.
    /// Checked after each input, hotkey and animation frame.</remarks>
    protected virtual bool HasActiveAnimations() => false;

    /// <summary>Advances app-owned animation by one frame, before the frame is described and drawn.</summary>
    /// <param name="elapsedSeconds">Seconds since <see cref="Run"/> started.</param>
    /// <param name="deltaSeconds">Seconds since the previous animation frame (or since animation started).</param>
    protected virtual void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
    }

    /// <summary>Returns the frame to draw and hit-test in place of the freshly arranged one.</summary>
    /// <param name="arrangedFrame">The frame as laid out from <see cref="Describe"/>.</param>
    /// <returns>The frame to show; by default <paramref name="arrangedFrame"/> unchanged.</returns>
    /// <remarks>Override to map elements for animation, for example with <see cref="ElementPresentation"/>. The
    /// returned frame is also what <see cref="WindowsUiInputEvent.PresentedFrame"/> and activation hit-test
    /// against.</remarks>
    protected virtual ElementFrame PresentFrame(ElementFrame arrangedFrame) => arrangedFrame;

    /// <summary>Returns the host-owned window chrome (drop shadow and border) for the current frame.</summary>
    /// <returns>The window chrome; by default <see cref="WindowsUiHost.InitialChrome"/>.</returns>
    protected virtual WindowsUiWindowChrome PresentChrome() => Host.InitialChrome;

    /// <summary>Override to return true to use <see cref="PresentSurface"/>, <see cref="RequestSurfaceAnimation"/>
    /// and <see cref="CompleteSurfaceAnimation"/>.</summary>
    /// <remarks>Read once when <see cref="Run"/> starts; changing the value later has no effect.</remarks>
    protected virtual bool HasSurfacePresentation => false;

    /// <summary>Returns how the whole window surface should be shown at rest: offset, scale, opacity, whether it is
    /// visible and whether it takes input. Used only when <see cref="HasSurfacePresentation"/> is true.</summary>
    /// <returns>The presentation; by default <see cref="WindowsUiSurfacePresentation.VisibleRest"/>.</returns>
    /// <remarks>Read after each input, hotkey and frame. If the answer changes for another reason (a timer, a
    /// background result), call <see cref="WindowsUiHost.Invalidate"/> so it is read again. Returning an invisible
    /// presentation hides the window, also for the first frame.</remarks>
    protected virtual WindowsUiSurfacePresentation PresentSurface() => WindowsUiSurfacePresentation.VisibleRest;

    /// <summary>Returns a surface animation to start now, or null. Used only when
    /// <see cref="HasSurfacePresentation"/> is true.</summary>
    /// <param name="nowSeconds">The current host time in seconds since <see cref="Run"/> started; use it as the
    /// animation's start time.</param>
    /// <returns>The animation to play, or null for none.</returns>
    /// <remarks>Called after each input, hotkey and frame, so return a given animation once and then null; returning
    /// one again restarts it. A new animation replaces one that is playing without a
    /// <see cref="CompleteSurfaceAnimation"/> call for the old one.</remarks>
    protected virtual WindowsUiSurfaceAnimation? RequestSurfaceAnimation(double nowSeconds) => null;

    /// <summary>Called when a surface animation has finished playing. Settle app state so
    /// <see cref="PresentSurface"/> returns the animation's end presentation; it is read right after.</summary>
    /// <param name="nowSeconds">The current host time in seconds since <see cref="Run"/> started.</param>
    protected virtual void CompleteSurfaceAnimation(double nowSeconds)
    {
    }

    /// <summary>Called when the global hotkey (<see cref="WindowsUiHostOptions.HotKey"/> or one registered with
    /// <see cref="WindowsUiHost.RegisterGlobalHotKey"/>) is pressed, also while the window is hidden or another app
    /// has focus.</summary>
    /// <param name="nowSeconds">The current host time in seconds since <see cref="Run"/> started.</param>
    /// <returns>True when the window must be redrawn.</returns>
    /// <remarks>Showing the window does not give it keyboard focus; call <see cref="WindowsUiHost.Activate"/> for
    /// that.</remarks>
    protected virtual bool OnGlobalHotKeyPressed(double nowSeconds) => false;

    /// <summary>Releases app-owned resources (background workers, files, caches). Called once from
    /// <see cref="Dispose"/>, before the host is released.</summary>
    /// <remarks>An exception here does not stop the host from being released; it is reported in the
    /// <see cref="AggregateException"/> that <see cref="Dispose"/> throws.</remarks>
    protected virtual void DisposeApplicationResources()
    {
    }

    private void AdvanceAnimationFrame(double elapsedSeconds, double deltaSeconds) =>
        AdvanceAnimations(elapsedSeconds, deltaSeconds);
}