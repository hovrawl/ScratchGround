namespace ScratchGround;

/// <summary>
/// A ScratchGround scene drawn on a <c>&lt;canvas&gt;</c> in the app's own web page. Subclass it, describe the UI
/// from app state in <see cref="Describe"/>, and mount it once the .NET runtime has started.
/// </summary>
/// <remarks>
/// <para>
/// The browser counterpart of the Windows host's <c>WindowsUiWindow</c>, with the same hooks, in the same order. It
/// owns one <see cref="BrowserUiHost"/> and one canvas. The page around the canvas, the server that serves it and
/// how the runtime starts all stay the app's: ScratchGround ships no page, template or dev server.
/// </para>
/// <para>
/// Input arrives as the platform-neutral <see cref="UiInputEvent"/>, with positions in DIPs (CSS pixels).
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Program.cs of a .NET WebAssembly app (Microsoft.NET.Sdk.WebAssembly). The page has &lt;canvas id="app"&gt;.
/// var canvas = new CounterCanvas();
/// await canvas.MountAsync();
///
/// internal sealed class CounterCanvas() : BrowserUiCanvas(new BrowserUiHostOptions("app"))
/// {
///     private static readonly TextStyle Body = new("Segoe UI", 16);
///     private int clicks;
///
///     protected override IReadOnlyList&lt;ElementDescription&gt; Describe(ITextLayoutMeasurer layout)
///     {
///         var ui = new UiBuilder();
///         using (ui.OpenElement("root", new ElementOptions
///                {
///                    Layout = new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 16)
///                    {
///                        Width = ElementSize.Grow, Height = ElementSize.Grow
///                    }
///                }))
///         {
///             ui.Text("count", $"Clicked {clicks} times", Body);
///             using (ui.OpenElement("button", new ElementOptions
///                    {
///                        Interaction = new ElementInteraction("increment")
///                    }))
///             {
///                 ui.Text("label", "Click me", Body);
///             }
///         }
///
///         return ui.Complete();
///     }
///
///     protected override void OnActivate(ArrangedElement element) => clicks++;
/// }
/// </code>
/// </example>
public abstract class BrowserUiCanvas : IDisposable, IUiAutomationHost
{
    private bool disposed;

    /// <summary>Creates the canvas's host. Nothing touches the page until <see cref="MountAsync"/>.</summary>
    /// <param name="options">Which canvas to draw into and how.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    protected BrowserUiCanvas(BrowserUiHostOptions options)
    {
        Host = new BrowserUiHost(options);
    }

    /// <summary>The host that draws into the canvas. Use it to redraw, focus the canvas, capture the pointer and
    /// set the cursor.</summary>
    protected BrowserUiHost Host { get; }

    /// <summary>Completes when the canvas is unmounted, or faults with the exception from a hook that stopped
    /// it.</summary>
    public Task Stopped => Host.Stopped;

    /// <summary>Loads the host's JavaScript module if needed, attaches to the canvas and schedules the first frame.
    /// </summary>
    /// <returns>A task that completes once the canvas is attached; the first frame follows on the next animation
    /// frame.</returns>
    /// <exception cref="ObjectDisposedException">The canvas has been disposed.</exception>
    /// <exception cref="InvalidOperationException">It was already mounted.</exception>
    /// <exception cref="System.Runtime.InteropServices.JavaScript.JSException">The page has no canvas with the
    /// configured id, or the module could not be loaded.</exception>
    public Task MountAsync()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return Host.MountAsync(this);
    }

    /// <summary>Detaches from the canvas, then releases app resources
    /// (<see cref="DisposeApplicationResources"/>). Later calls do nothing.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            Host.Dispose();
        }
        finally
        {
            DisposeApplicationResources();
        }
    }

    /// <summary>The host, for ScratchGround.Testing, which mounts the canvas on a stand-in for the page.</summary>
    internal BrowserUiHost CanvasHost => Host;

    string IUiAutomationHost.AutomationName => Host.Options.CanvasId;
    ElementFrame? IUiAutomationHost.PresentedFrame => Host.PresentedFrame;
    float IUiAutomationHost.PixelScale => (float)Host.DevicePixelRatio;
    bool IUiAutomationHost.IsAnimating => Host.IsAnimating;
    bool IUiAutomationHost.IsFramePending => Host.IsFramePending;
    Exception? IUiAutomationHost.StoppedBy => Host.Stopped.Exception?.InnerException;
    void IUiAutomationHost.WatchArranged(Action<ElementFrame>? arranged) => Host.WatchArranged(this, arranged);
    void IUiAutomationHost.Automate(in AutomatedInput input) => Host.Automate(input);

    // The page has one thread, so this is already on it.
    Task IUiAutomationHost.AutomateAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }

    (int Width, int Height, byte[] Rgba)? IUiAutomationHost.DrawPicture() => null;

    internal void InvokeDescribe(UiBuilder ui, ITextLayoutMeasurer layout) => Describe(ui, layout);
    internal void InvokeActivate(ArrangedElement element) => OnActivate(element);
    internal bool InvokeInput(UiInputEvent input) => OnInput(input);
    internal bool InvokeIsTextEditorFocused() => IsTextEditorFocused();
    internal bool InvokeHasActiveAnimations() => HasActiveAnimations();
    internal void InvokeAdvanceAnimations(double elapsed, double delta) => AdvanceAnimations(elapsed, delta);
    internal ElementFrame InvokePresentFrame(ElementFrame arranged) => PresentFrame(arranged);
    internal void InvokeStarted() => OnStarted();

    /// <summary>Runs once after the first frame is drawn. Start loading data here.</summary>
    protected virtual void OnStarted()
    {
    }

    /// <summary>Describes the whole UI for one frame into the host-owned <paramref name="ui"/> builder.</summary>
    /// <param name="ui">The host-owned reusable builder for this frame. Do not keep or mutate it outside <see cref="Describe"/>.</param>
    /// <param name="layout">The host's text measurer (it also implements <see cref="ITextEditorLayout"/>), for
    /// measuring text while describing.</param>
    /// <remarks>Called for the first frame and on every redraw: after an activation, after <see cref="OnInput"/>
    /// returns true, on every animation frame while <see cref="HasActiveAnimations"/> is true, after
    /// <see cref="BrowserUiHost.Invalidate"/>, and when the canvas is resized. Build the description from app state
    /// and don't change state here. A description that breaks a layout rule throws and stops the host.</remarks>
    protected abstract void Describe(UiBuilder ui, ITextLayoutMeasurer layout);

    /// <summary>Called when the user clicks or taps an interactive element: a primary press and release on the same
    /// element that has <see cref="ElementOptions.Interaction"/>. The host redraws afterwards.</summary>
    /// <param name="element">The activated element.</param>
    protected virtual void OnActivate(ArrangedElement element)
    {
    }

    /// <summary>Return true while an app-owned text editor has focus, so the host sends
    /// <see cref="UiInputKind.CaretBlink"/> ticks while the canvas has focus.</summary>
    /// <returns>Whether a text editor has focus.</returns>
    protected virtual bool IsTextEditorFocused() => false;

    /// <summary>Receives every input event: pointer, keys, text, wheel, caret blinks and focus loss.</summary>
    /// <param name="input">The event.</param>
    /// <returns>True when app state changed and the canvas must be redrawn; for keys, wheel and text it also stops
    /// the browser's own handling (scrolling the page, for example).</returns>
    protected virtual bool OnInput(UiInputEvent input) => false;

    /// <summary>Return true while app-owned animation is running, so the host keeps calling
    /// <see cref="AdvanceAnimations"/> and redrawing on every animation frame.</summary>
    /// <returns>Whether animation frames are needed.</returns>
    protected virtual bool HasActiveAnimations() => false;

    /// <summary>Advances app-owned animation by one frame, before the frame is described and drawn.</summary>
    /// <param name="elapsedSeconds">Seconds since the canvas was mounted.</param>
    /// <param name="deltaSeconds">Seconds since the previous animation frame.</param>
    protected virtual void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
    }

    /// <summary>Returns the frame to draw and hit-test in place of the freshly arranged one.</summary>
    /// <param name="arrangedFrame">The frame as laid out from <see cref="Describe"/>.</param>
    /// <returns>The frame to show; by default <paramref name="arrangedFrame"/> unchanged.</returns>
    protected virtual ElementFrame PresentFrame(ElementFrame arrangedFrame) => arrangedFrame;

    /// <summary>Releases app-owned resources. Called once from <see cref="Dispose"/>, after the host has
    /// unmounted.</summary>
    protected virtual void DisposeApplicationResources()
    {
    }
}
