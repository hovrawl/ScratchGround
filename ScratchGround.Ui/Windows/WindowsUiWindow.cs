namespace ScratchGround;

/// <summary>Owns one managed host and provides virtual application hooks for its lifetime.</summary>
public abstract class WindowsUiWindow : IDisposable
{
    private bool hasRun;
    private bool disposed;

    protected WindowsUiWindow(WindowsUiHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Host = new WindowsUiHost(options);
    }

    /// <summary>The native and rendering host owned by this application window.</summary>
    protected WindowsUiHost Host { get; }

    /// <summary>Runs this window once on the thread that constructed it.</summary>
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

    protected virtual void OnStarted()
    {
    }

    protected abstract IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout);

    protected virtual void OnActivate(ArrangedElement element)
    {
    }

    protected virtual bool IsTextEditorFocused() => false;

    protected virtual bool OnInput(WindowsUiInputEvent input) => false;

    protected virtual bool HasActiveAnimations() => false;

    protected virtual void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
    {
    }

    protected virtual ElementFrame PresentFrame(ElementFrame arrangedFrame) => arrangedFrame;

    protected virtual WindowsUiWindowChrome PresentChrome() => Host.InitialChrome;

    protected virtual bool HasSurfacePresentation => false;

    protected virtual WindowsUiSurfacePresentation PresentSurface() => WindowsUiSurfacePresentation.VisibleRest;

    protected virtual WindowsUiSurfaceAnimation? RequestSurfaceAnimation(double nowSeconds) => null;

    protected virtual void CompleteSurfaceAnimation(double nowSeconds)
    {
    }

    protected virtual bool OnGlobalHotKeyPressed(double nowSeconds) => false;

    protected virtual void DisposeApplicationResources()
    {
    }

    private void AdvanceAnimationFrame(double elapsedSeconds, double deltaSeconds) =>
        AdvanceAnimations(elapsedSeconds, deltaSeconds);
}