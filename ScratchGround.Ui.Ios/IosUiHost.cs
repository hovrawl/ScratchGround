using System.Runtime.InteropServices;
using CoreAnimation;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace ScratchGround;

/// <summary>
/// The iPhone and iPad host: the plumbing between a <see cref="IosUiView"/> and the shared ScratchGround pipeline
/// (describe, layout, presentation, hit testing, draw commands), which it draws with Metal.
/// </summary>
/// <remarks>
/// <para>
/// The app owns its delegates, view controllers and where the view sits; the view's size decides the surface. Frames
/// come from the display's own clock, and only when something changed: an input hook that returned true, an
/// activation, <see cref="Invalidate"/>, a resize, or running animations. Nothing is drawn while the view is off
/// screen or its scene is in the background, where iOS ends apps that draw.
/// </para>
/// <para>
/// Call it only from the main thread. An exception thrown from a hook stops the host: it is written to the console,
/// and <see cref="Stopped"/> faults with it.
/// </para>
/// </remarks>
public sealed class IosUiHost : IDisposable
{
    private readonly IosUiView view;
    private readonly FrameCore core = new();
    private readonly UiBuilder describeBuilder = new();
    private readonly CoreTextMeasure measure = new();
    private readonly TextLineService text;
    private readonly CoreInk ink = new();
    private readonly TouchRouter touches;
    private readonly Dictionary<NativeHandle, int> touchIds = [];
    private readonly List<NSObject> observers = [];
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly double startSeconds = CAAnimation.CurrentMediaTime();
    private readonly Func<ElementFrame, ElementFrame> present;
    private MetalRenderer? renderer;
    private CADisplayLink? clock;
    private int nextTouchId;
    private int pixelWidth;
    private int pixelHeight;
    private float scale = 1;
    private bool redrawAll = true;
    private bool frameRequested = true;
    private bool animating;
    private bool started;
    private bool background;
    private bool disposed;
    private double lastAnimationSeconds;

    internal IosUiHost(IosUiView view, IosUiHostOptions options)
    {
        this.view = view;
        Options = options;
        present = view.InvokePresentFrame;
        text = new TextLineService(measure);
        core.SetUpLayout(text, options.LayoutCapacity, options.AspectRenderer);
        touches = new TouchRouter(core, options.MultiTouch, Dispatch, Activate, () => NowSeconds);
    }

    /// <summary>The options the host was created with.</summary>
    public IosUiHostOptions Options { get; }

    /// <summary>The view's width in DIPs, which on iOS are points.</summary>
    public float Width { get; private set; }

    /// <summary>The view's height in DIPs, which on iOS are points.</summary>
    public float Height { get; private set; }

    /// <summary>Physical pixels per DIP: 2 or 3.</summary>
    public float PixelsPerDip => scale;

    /// <summary>Seconds since the host was made, on the clock its input and animation hooks use.</summary>
    public double NowSeconds => Seconds(CAAnimation.CurrentMediaTime());

    /// <summary>The text layout the host measures and draws with.</summary>
    public ITextEditorLayout TextLayout => text;

    /// <summary>Light or dark, as the next <c>Describe</c> sees it in <see cref="UiBuilder.Appearance"/>.</summary>
    public UiAppearance Appearance { get; private set; }

    /// <summary>Completes when the view is disposed, or faults with the exception that stopped it.</summary>
    public Task Stopped => stopped.Task;

    private bool Running => !disposed && !stopped.Task.IsCompleted;

    /// <summary>Asks for a redraw: the scene is described and drawn on the next frame.</summary>
    /// <remarks>Call it when app state changes outside an input hook, for example when data loads. Calls before the
    /// next frame share one redraw.</remarks>
    public void Invalidate()
    {
        frameRequested = true;
        SynchronizeClock();
    }

    /// <summary>Measures and draws all text again. Call it after registering a font while the app runs; fonts listed in
    /// the app's <c>Info.plist</c> (<c>UIAppFonts</c>) are there from the start and need nothing.</summary>
    public void FontsChanged()
    {
        IosFonts.Clear();
        measure.Clear();
        text.Clear();
        ink.Clear();
        redrawAll = true;
        Invalidate();
    }

    /// <summary>Releases layout caches and trims oversized buffers. Safe to call when hidden or idle.</summary>
    public void TrimCaches()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        core.TrimLayoutCaches();
        describeBuilder.TrimExcess();
    }

    /// <summary>Stops the clock and lets go of the graphics.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Detach();
        renderer?.Dispose();
        renderer = null;
        stopped.TrySetResult();
    }

    /// <summary>The view came onto a window.</summary>
    internal void Attach(UIWindow window)
    {
        if (!Running || clock is not null)
        {
            return;
        }

        clock = CADisplayLink.Create(() => Guard(OnFrame));
        clock.Paused = true;
        clock.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
        // The view's own scene: on iPad another window of the app may still be in front.
        background = window.WindowScene?.ActivationState == UISceneActivationState.Background;
        NSNotificationCenter center = NSNotificationCenter.DefaultCenter;
        observers.Add(center.AddObserver(UIScene.DidEnterBackgroundNotification, _ => SetBackground(true), window.WindowScene));
        observers.Add(center.AddObserver(UIScene.WillEnterForegroundNotification, _ => SetBackground(false), window.WindowScene));
        redrawAll = true;
        Invalidate();
    }

    /// <summary>The view left its window.</summary>
    internal void Detach()
    {
        clock?.Invalidate();
        clock?.Dispose();
        clock = null;
        foreach (NSObject observer in observers)
        {
            NSNotificationCenter.DefaultCenter.RemoveObserver(observer);
        }

        observers.Clear();
    }

    private void SetBackground(bool now)
    {
        background = now;
        if (!now)
        {
            // The time away isn't animation time, and iOS may have dropped what was on the screen.
            lastAnimationSeconds = NowSeconds;
            redrawAll = true;
            frameRequested = true;
        }

        SynchronizeClock();
    }

    internal void Resize(double width, double height, double displayScale) => Guard(() =>
    {
        int newWidth = (int)Math.Round(width * displayScale), newHeight = (int)Math.Round(height * displayScale);
        if (newWidth == pixelWidth && newHeight == pixelHeight && (float)displayScale == scale)
        {
            return;
        }

        pixelWidth = newWidth;
        pixelHeight = newHeight;
        scale = (float)displayScale;
        Width = pixelWidth / scale;
        Height = pixelHeight / scale;
        redrawAll = true;
        core.ForgetRendered();
        Invalidate();
    });

    internal void SetAppearance(UIUserInterfaceStyle style) => Guard(() =>
    {
        UiAppearance next = new(style switch
        {
            UIUserInterfaceStyle.Light => UiColorScheme.Light,
            UIUserInterfaceStyle.Dark => UiColorScheme.Dark,
            _ => UiColorScheme.Unknown,
        });
        if (next != Appearance)
        {
            Appearance = next;
            Invalidate();
        }
    });

    internal void Touch(UITouch touch) => Guard(() =>
    {
        UiPointerKind kind = touch.Type switch
        {
            UITouchType.Stylus => UiPointerKind.Pen,
            UITouchType.IndirectPointer => UiPointerKind.Mouse,
            _ => UiPointerKind.Touch,
        };
        CoreGraphics.CGPoint at = touch.LocationInView(view);
        float x = (float)at.X, y = (float)at.Y;
        // UIKit uses one object for a finger from when it lands until it lifts.
        if (touch.Phase == UITouchPhase.Began)
        {
            touchIds[touch.Handle] = ++nextTouchId;
        }

        if (!touchIds.TryGetValue(touch.Handle, out int id))
        {
            return;
        }

        switch (touch.Phase)
        {
            case UITouchPhase.Began:
                touches.Down(id, x, y, kind);
                break;
            case UITouchPhase.Moved:
                touches.Moved(id, x, y, kind);
                break;
            case UITouchPhase.Ended:
                touchIds.Remove(touch.Handle);
                touches.Up(id, x, y, kind);
                break;
            case UITouchPhase.Cancelled:
                touchIds.Remove(touch.Handle);
                touches.Cancelled(id, kind);
                break;
        }
    });

    private void OnFrame()
    {
        frameRequested = false;
        double now = Seconds(clock!.Timestamp);
        if (animating)
        {
            view.InvokeAdvanceAnimations(now, Math.Max(0, now - lastAnimationSeconds));
            lastAnimationSeconds = now;
        }

        bool drawn = Render();
        if (!started && drawn)
        {
            started = true;
            view.InvokeStarted();
        }

        SynchronizeAnimation();
    }

    private bool Render()
    {
        if (pixelWidth <= 0 || pixelHeight <= 0)
        {
            return false;
        }

        ElementFrame frame;
        describeBuilder.BeginHostPass(new UiViewport(Width, Height, scale), Appearance);
        try
        {
            view.InvokeDescribe(describeBuilder, text);
            // 96 is one DIP to a pixel, so 288 is a 3x screen.
            frame = core.Arrange(describeBuilder, pixelWidth, pixelHeight, (uint)MathF.Round(96 * scale), present);
        }
        finally
        {
            describeBuilder.EndHostPass();
        }

        // A Metal layer gives a fresh surface each time, so a frame is drawn whole or not at all.
        if (core.DirtyRegion(redrawAll, pixelWidth, pixelHeight, (uint)MathF.Round(96 * scale)).Kind == DirtyRegionKind.Unchanged)
        {
            return true;
        }

        if (renderer is null)
        {
            renderer = new MetalRenderer((CAMetalLayer)view.Layer, Options.ClearColor is { A: >= 1 }, text, ink);
        }

        var layer = (CAMetalLayer)view.Layer;
        var size = new CoreGraphics.CGSize(pixelWidth, pixelHeight);
        if (layer.DrawableSize != size)
        {
            layer.DrawableSize = size;
        }

        if (!renderer.Draw(frame.Commands, pixelWidth, pixelHeight, scale, Options.ClearColor))
        {
            redrawAll = true;
            frameRequested = true;
            return false;
        }

        core.MarkRendered();
        redrawAll = false;
        return true;
    }

    private void Activate(ArrangedElement element)
    {
        view.InvokeActivate(element);
        Invalidate();
    }

    private bool Dispatch(UiInputEvent input)
    {
        bool changed = view.InvokeInput(input);
        if (changed)
        {
            Invalidate();
        }

        SynchronizeAnimation();
        return changed;
    }

    private void SynchronizeAnimation()
    {
        bool shouldRun = view.InvokeHasActiveAnimations();
        if (shouldRun && !animating)
        {
            lastAnimationSeconds = NowSeconds;
        }

        animating = shouldRun;
        SynchronizeClock();
    }

    private void SynchronizeClock()
    {
        if (clock is not null)
        {
            clock.Paused = background || !Running || !(frameRequested || animating);
        }
    }

    private double Seconds(double mediaTime) => Math.Max(0, mediaTime - startSeconds);

    private void Guard(Action action)
    {
        if (!Running)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"ScratchGround: the iOS host stopped: {exception}");
            stopped.TrySetException(exception);
            SynchronizeClock();
        }
    }
}
