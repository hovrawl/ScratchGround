namespace ScratchGround;

/// <summary>
/// The browser host: the plumbing between a <c>&lt;canvas&gt;</c> on the app's page and the shared ScratchGround
/// pipeline (describe, layout, presentation, hit testing, draw commands).
/// </summary>
/// <remarks>
/// <para>
/// The app owns the page, its server and how the .NET runtime starts. A <see cref="BrowserUiCanvas"/> makes one of
/// these and mounts it on a canvas the page placed; the page's CSS decides the canvas's size, and the host follows it
/// with a resize observer, drawing at the screen's pixel ratio. Several canvases on one page each get their own host.
/// </para>
/// <para>
/// Frames are drawn from <c>requestAnimationFrame</c>, and only when something changed: an input hook that returned
/// true, an activation, <see cref="Invalidate"/>, a resize, or running animations. Each frame is one call into
/// JavaScript, which replays the draw commands on the canvas's 2D context.
/// </para>
/// <para>
/// Everything runs on the browser's main thread, as JavaScript does; call the host only from there (from hooks,
/// input or code the page runs). An exception thrown from a hook stops the host: it is written to the browser
/// console, the host unmounts, and <see cref="Stopped"/> faults with it.
/// </para>
/// </remarks>
public sealed class BrowserUiHost : IDisposable
{
    private const int AutomatedPointerId = 1_000_000;
    private static int nextId;

    private readonly FrameCore core = new();
    private readonly UiBuilder describeBuilder = new();
    private readonly CanvasFontMeasure fontMeasure;
    private readonly TextLineService text;
    private readonly BrowserImageCache images;
    private readonly BrowserCommandEncoder encoder;
    private readonly TaskCompletionSource stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly double[]? clearColor;
    private readonly double[] eventArgs = new double[BrowserEvents.MaxArguments];
    private BrowserPage page = JsBrowserPage.Instance;
    private BrowserUiCanvas? scene;
    private Func<ElementFrame, ElementFrame>? present;
    private int id;
    private bool mounted;
    private bool disposed;
    private bool started;
    private bool redrawAll = true;
    private bool frameRequested;
    private bool animating;
    private bool caretRunning;
    private bool textInput;
    private bool focused;
    private bool pointerInside;
    private bool appCapture;
    // Pointer ids can be any number (Safari's are large negative ones), so "none" is null, not -1.
    private int? capturedPointerId;
    private string? pinchPath;
    private int? lastPointerId;

    // With MultiTouch: the finger holding the current press. Other fingers neither press nor feed the press.
    private int? pressPointerId;
    private int? releasedPointerId;
    private int cssWidth;
    private float keyboardInset;
    private UiAppearance appearance;
    private int cssHeight;
    private double devicePixelRatio = 1;
    private double startMilliseconds;
    private double lastAnimationSeconds;
    private float pointerX = -1;
    private float pointerY = -1;
    private UiCursor? cursorOverride;
    private UiCursor appliedCursor = UiCursor.Default;

    /// <summary>Creates a host that will draw into the canvas named in <paramref name="options"/>. Nothing touches
    /// the page until it is mounted.</summary>
    /// <param name="options">The canvas to use and how to draw.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException">The canvas id is empty.</exception>
    public BrowserUiHost(BrowserUiHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.CanvasId);
        Options = options;
        fontMeasure = new CanvasFontMeasure(this);
        text = new TextLineService(fontMeasure);
        core.SetUpLayout(text, options.LayoutCapacity, options.AspectRenderer);
        images = new BrowserImageCache(this);
        encoder = new BrowserCommandEncoder(text, images);
        Clipboard = new BrowserTextClipboard(this);
        clearColor = options.ClearColor is { } color ? [color.R, color.G, color.B, color.A] : null;
    }

    /// <summary>The options the host was created with.</summary>
    public BrowserUiHostOptions Options { get; }

    /// <summary>The canvas's width in logical units (CSS pixels, which are DIPs), as the page laid it out.</summary>
    public float Width => cssWidth;

    /// <summary>The canvas's height in logical units (CSS pixels, which are DIPs), as the page laid it out.</summary>
    public float Height => cssHeight;

    /// <summary>Physical pixels per logical unit (the browser's <c>devicePixelRatio</c>): 1 at 100% zoom on a
    /// standard screen, 2 on most high-density screens.</summary>
    public double DevicePixelRatio => devicePixelRatio;

    /// <summary>
    /// The renderer drawing the canvas, known once mounted: <see cref="BrowserUiHostOptions.Renderer"/>, or
    /// <see cref="BrowserRenderer.Canvas2D"/> when WebGL was asked for and the browser has no WebGL 2.
    /// </summary>
    public BrowserRenderer ActiveRenderer { get; private set; }

    /// <summary>
    /// How many frames the canvas has drawn and the milliseconds spent drawing them in JavaScript (the GPU's own time
    /// is not included), for comparing renderers. Zero before mounting.
    /// </summary>
    /// <returns>The frame count, the total milliseconds and the last frame's milliseconds.</returns>
    public (int Frames, double TotalMilliseconds, double LastMilliseconds) DrawStats()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!mounted)
        {
            return (0, 0, 0);
        }

        double[] stats = BrowserInterop.DrawStats(id);
        return stats.Length >= 3 ? ((int)stats[0], stats[1], stats[2]) : (0, 0, 0);
    }

    /// <summary>Whether the canvas has keyboard focus.</summary>
    public bool HasFocus => focused;

    /// <summary>Whether the host is mounted on its canvas.</summary>
    public bool IsMounted => mounted;

    /// <summary>Seconds since the host was mounted, on the clock its input and animation hooks use.</summary>
    public double NowSeconds => mounted ? Seconds(page.Now()) : 0;

    /// <summary>The text layout the host measures and draws with, for <see cref="TextEditor"/> calls outside
    /// <see cref="BrowserUiCanvas.Describe"/>.</summary>
    public ITextEditorLayout TextLayout => text;

    /// <summary>The browser clipboard, for <see cref="TextEditor.KeyDown"/>.</summary>
    /// <remarks>Writing works (copy and cut). Browsers don't let a page read the clipboard synchronously, so
    /// <see cref="ITextClipboard.ReadText"/> returns null; pasted text arrives as <see cref="UiInputKind.Text"/>
    /// input instead, which an editor inserts like typing.</remarks>
    public ITextClipboard Clipboard { get; }

    /// <summary>Completes when the host is unmounted, or faults with the exception that stopped it.</summary>
    public Task Stopped => stopped.Task;

    internal int Id => id;

    /// <summary>The page this host is on. The real one unless a test sets another before mounting.</summary>
    internal BrowserPage Page
    {
        get => page;
        set => page = scene is null
            ? value
            : throw new InvalidOperationException("The page can only be changed before the host is mounted.");
    }

    /// <summary>The frame on screen, for tests and tools; null before the first one.</summary>
    internal ElementFrame? PresentedFrame => core.Frame;

    /// <summary>Whether the scene asked for animation frames after the last input or frame.</summary>
    internal bool IsAnimating => animating;

    /// <summary>Whether a frame has been asked for and not drawn yet.</summary>
    internal bool IsFramePending => frameRequested;

    /// <summary>Calls <paramref name="arranged"/> with each frame before <paramref name="canvas"/> presents it; null
    /// stops. The canvas is the one this host is for, mounted or not.</summary>
    internal void WatchArranged(BrowserUiCanvas canvas, Action<ElementFrame>? arranged) => present = arranged is null
        ? canvas.InvokePresentFrame
        : frame =>
        {
            arranged(frame);
            return canvas.InvokePresentFrame(frame);
        };

    /// <summary>Asks for a redraw: the scene is described and drawn on the next animation frame.</summary>
    /// <remarks>Call it when app state changes outside an input hook, for example when data loads. Calls before the
    /// next frame share one redraw.</remarks>
    public void Invalidate() => RequestFrame();

    /// <summary>Moves keyboard focus to the canvas.</summary>
    public void Focus()
    {
        if (mounted)
        {
            page.Focus(id);
        }
    }

    /// <summary>Keeps sending the current pointer's input to this canvas while it moves outside, for drags. Browsers
    /// end capture when the pointer is released.</summary>
    public void CapturePointer()
    {
        if (mounted && lastPointerId is { } last)
        {
            appCapture = true;
            Capture(last);
        }
    }

    /// <summary>Ends a capture started with <see cref="CapturePointer"/>.</summary>
    public void ReleasePointerCapture()
    {
        appCapture = false;
        if (!core.HasPress)
        {
            ReleaseCapture();
        }
    }

    /// <summary>Shows <paramref name="cursor"/> over the whole canvas, or with null goes back to the cursor each
    /// element asks for.</summary>
    /// <param name="cursor">The cursor to show, or null.</param>
    public void SetCursorOverride(UiCursor? cursor)
    {
        cursorOverride = cursor;
        UpdateCursor();
    }

    /// <summary>Detaches from the canvas: stops listening to its input and drawing to it. The canvas keeps its last
    /// frame. <see cref="Stopped"/> completes.</summary>
    public void Unmount()
    {
        if (!mounted)
        {
            return;
        }

        mounted = false;
        try
        {
            page.Unmount(id);
        }
        finally
        {
            stopped.TrySetResult();
        }
    }

    /// <summary>Unmounts the host. Later calls do nothing.</summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        Unmount();
    }

    internal async Task MountAsync(BrowserUiCanvas canvas)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (scene is not null)
        {
            throw new InvalidOperationException("A browser host can only be mounted once.");
        }

        scene = canvas;
        present ??= canvas.InvokePresentFrame;
        await page.Load();
        if (Options.Fonts.Count > 0)
        {
            foreach (BrowserFontFace font in Options.Fonts)
            {
                if (!string.IsNullOrWhiteSpace(font.Family) && !font.Bytes.IsEmpty)
                {
                    await page.LoadFont(font.Family, font.Weight, font.Bytes.ToArray());
                }
            }

            fontMeasure.Clear();
        }
        id = ++nextId;
        mounted = true;
        startMilliseconds = page.Now();
        try
        {
            // Assume the renderer asked for, so the first frame's description sees it; correct it if the browser fell back.
            ActiveRenderer = Options.Renderer;
            string used = await page.Mount(id, Options.CanvasId, HandleEvent, HandleFrame,
                Options.Renderer == BrowserRenderer.WebGL ? "webgl" : "canvas");
            BrowserRenderer active = used == "webgl" ? BrowserRenderer.WebGL : BrowserRenderer.Canvas2D;
            if (active != ActiveRenderer)
            {
                ActiveRenderer = active;
                RequestFrame();
            }

            if (Options.MultiTouch)
            {
                page.SetMultiTouch(id, true);
            }
        }
        catch
        {
            mounted = false;
            throw;
        }
    }

    /// <summary>The single entry for everything but frames: scratchground.js calls it with an event kind and, for
    /// keys and text, a string; the event's numbers are read back with <see cref="BrowserPage.ReadEvent"/>.</summary>
    /// <returns>For keys, wheel and text, whether the scene handled it, so the page's default action is
    /// stopped.</returns>
    internal bool HandleEvent(int kind, string? text)
    {
        if (!mounted)
        {
            return false;
        }

        double[] a = eventArgs;
        if (BrowserEvents.HasArguments(kind))
        {
            page.ReadEvent(a);
        }

        switch (kind)
        {
            case BrowserEvents.Resize:
                HandleResize(a[0], a[1], a[2], a[3]);
                return false;
            case BrowserEvents.Pointer:
                HandlePointer((int)a[0], (float)a[1], (float)a[2], (int)a[3], (int)a[4], (int)a[5], (int)a[6]);
                return false;
            case BrowserEvents.LostPointerCapture:
                HandleLostPointerCapture((int)a[0]);
                return false;
            case BrowserEvents.Wheel:
                return HandleWheel((float)a[0], (float)a[1], a[2], a[3], (int)a[4], (int)a[5]);
            case BrowserEvents.Key:
                return HandleKey(a[0] != 0, text ?? "", a[1] != 0, (int)a[2]);
            case BrowserEvents.Text:
                return HandleText(text ?? "");
            case BrowserEvents.Focus:
                HandleFocus(a[0] != 0);
                return false;
            case BrowserEvents.CaretTick:
                HandleCaretTick();
                return false;
            case BrowserEvents.Appearance:
                HandleAppearance((int)a[0]);
                return false;
            case BrowserEvents.Redraw:
                Guard(() =>
                {
                    redrawAll = true;
                    core.ForgetRendered();
                    RequestFrame();
                });
                return false;
            case BrowserEvents.Pinch:
                HandlePinch((int)a[0], (float)a[1], (float)a[2], (float)a[3], (int)a[4]);
                return false;
            default:
                return false;
        }
    }

    /// <summary>Handles input that didn't come from the page, for tools that use a running app.</summary>
    internal void Automate(in AutomatedInput input)
    {
        // The page's own pointers have small ids. One it doesn't know can't be captured there, which is harmless.
        int pointerId = AutomatedPointerId + input.PointerId;
        int modifiers = (input.Shift ? 1 : 0) | (input.Control ? 2 : 0) | (input.Alt ? 4 : 0) | (input.Meta ? 8 : 0);
        int button = input.Button switch { UiPointerButton.Middle => 1, UiPointerButton.Secondary => 2, _ => 0 };
        switch (input.Kind)
        {
            case AutomatedInputKind.PointerMove:
                HandlePointer(0, input.X, input.Y, -1, (int)input.Pointer, pointerId, modifiers);
                break;
            case AutomatedInputKind.PointerDown:
                HandleFocus(true);
                HandlePointer(1, input.X, input.Y, button, (int)input.Pointer, pointerId, modifiers);
                break;
            case AutomatedInputKind.PointerUp:
                HandlePointer(2, input.X, input.Y, button, (int)input.Pointer, pointerId, modifiers);
                break;
            case AutomatedInputKind.PointerCancel:
                HandlePointer(4, -1, -1, 0, (int)input.Pointer, pointerId, modifiers);
                break;
            case AutomatedInputKind.Wheel:
                // What a browser reports for that many notches: 100 pixels each, down and right being positive.
                HandleWheel(input.X, input.Y, input.IsHorizontal ? input.WheelDelta / 1.2 : 0,
                    input.IsHorizontal ? 0 : -input.WheelDelta / 1.2, 0, modifiers);
                break;
            case AutomatedInputKind.KeyDown or AutomatedInputKind.KeyUp:
                HandleFocus(true);
                HandleKey(input.Kind == AutomatedInputKind.KeyDown, BrowserKeys.ToCode(input.Key), input.IsRepeat, modifiers);
                if (input.Kind == AutomatedInputKind.KeyDown && !input.Control && !input.Alt && !input.Meta &&
                    BrowserKeys.TextFor(input.Key, input.Shift) is { } typed)
                {
                    HandleText(typed);
                }

                break;
            case AutomatedInputKind.Text:
                HandleFocus(true);
                HandleText(input.Text ?? "");
                break;
            case AutomatedInputKind.ColorScheme:
                HandleAppearance(input.ColorScheme switch { UiColorScheme.Light => 1, UiColorScheme.Dark => 2, _ => 0 });
                break;
            default:
                throw new NotSupportedException("The page decides how big its canvas is.");
        }
    }

    internal void HandleAppearance(int scheme) => Guard(() =>
    {
        UiAppearance next = new(scheme switch { 1 => UiColorScheme.Light, 2 => UiColorScheme.Dark, _ => UiColorScheme.Unknown });
        if (next != appearance)
        {
            appearance = next;
            RequestFrame();
        }
    });

    /// <summary>
    /// Whether the browser reports a light or dark preference (<c>prefers-color-scheme</c>), as the next
    /// <c>Describe</c> sees it in <see cref="UiBuilder.Appearance"/>. The host describes again when it changes.
    /// </summary>
    public UiAppearance Appearance => appearance;

    internal void HandleResize(double width, double height, double ratio, double bottomInset = 0) => Guard(() =>
    {
        int newWidth = (int)Math.Round(width);
        int newHeight = (int)Math.Round(height);
        float inset = double.IsFinite(bottomInset) ? (float)Math.Clamp(Math.Round(bottomInset), 0, newHeight) : 0;
        if (newWidth == cssWidth && newHeight == cssHeight && ratio == devicePixelRatio && started)
        {
            if (inset != keyboardInset)
            {
                // Only the on-screen keyboard moved: the canvas is unchanged, so describe again without clearing it.
                keyboardInset = inset;
                RequestFrame();
            }

            return;
        }

        keyboardInset = inset;

        cssWidth = newWidth;
        cssHeight = newHeight;
        devicePixelRatio = ratio;
        // A resized canvas is cleared by the browser, so the next frame draws all of it.
        redrawAll = true;
        core.ForgetRendered();
        RequestFrame();
    });

    internal void HandleFrame(double timeMilliseconds) => Guard(() =>
    {
        frameRequested = false;
        double now = Seconds(timeMilliseconds);
        if (animating)
        {
            scene!.InvokeAdvanceAnimations(now, Math.Max(0, now - lastAnimationSeconds));
            lastAnimationSeconds = now;
        }

        Render();
        if (!started && cssWidth > 0 && cssHeight > 0)
        {
            started = true;
            scene!.InvokeStarted();
            SynchronizeCaret();
        }

        SynchronizeAnimation(now);
    });

    internal void HandlePointer(int action, float x, float y, int button, int pointerKind, int pointerId,
        int modifiers) => Guard(() =>
    {
        lastPointerId = pointerId;
        var kind = (UiPointerKind)Math.Clamp(pointerKind, 0, 2);
        // Another finger while one holds a press (MultiTouch only): it reports where it is, and that's all.
        bool bystander = Options.MultiTouch && kind == UiPointerKind.Touch && core.HasPress && pointerId != pressPointerId;
        if (bystander && action is 0 or 1 or 2 or 4)
        {
            var kindOf = action switch
            {
                0 => UiInputKind.PointerMoved, 1 => UiInputKind.PointerDown, 2 => UiInputKind.PointerUp,
                _ => UiInputKind.PointerCaptureLost,
            };
            bool placed = action != 4;
            Dispatch(Input(kindOf, placed ? x : -1, placed ? y : -1, placed ? core.HitTestDips(x, y)?.Path : null, modifiers) with
            {
                Button = action is 1 or 2 ? Button(button) : UiPointerButton.Primary,
                PointerKind = kind,
                PointerId = pointerId
            });
            return;
        }
        switch (action)
        {
            case 0:
                pointerInside = true;
                pointerX = x;
                pointerY = y;
                core.MovedDips(x, y, kind);
                Dispatch(Input(UiInputKind.PointerMoved, x, y, core.HitTestDips(x, y)?.Path, modifiers) with
                {
                    PointerKind = kind,
                    PointerId = pointerId
                });
                UpdateCursor();
                break;

            case 1:
            {
                pointerInside = true;
                pointerX = x;
                pointerY = y;
                UiPointerButton pressed = Button(button);
                ArrangedElement? target;
                if (pressed == UiPointerButton.Primary)
                {
                    target = core.PressDips(x, y);
                    if (core.HasPress)
                    {
                        pressPointerId = pointerId;
                        Capture(pointerId);
                    }
                }
                else
                {
                    target = core.HitTestDips(x, y);
                }

                Dispatch(Input(UiInputKind.PointerDown, x, y, target?.Path, modifiers) with
                {
                    Button = pressed,
                    PointerKind = kind,
                    PointerId = pointerId
                });
                break;
            }

            case 2:
            {
                pointerX = x;
                pointerY = y;
                UiPointerButton released = Button(button);
                if (released != UiPointerButton.Primary)
                {
                    Dispatch(Input(UiInputKind.PointerUp, x, y, core.HitTestDips(x, y)?.Path, modifiers) with
                    {
                        Button = released,
                        PointerKind = kind,
                        PointerId = pointerId
                    });
                    break;
                }

                PointerRelease release = core.ReleaseDips(x, y);
                pressPointerId = null;
                // The browser ends capture itself after a release; that loss is normal, not a cancellation.
                releasedPointerId = pointerId;
                appCapture = false;
                capturedPointerId = null;
                Dispatch(Input(UiInputKind.PointerUp, x, y, release.Released?.Path, modifiers) with
                {
                    PointerKind = kind,
                    PointerId = pointerId
                });
                if (release.Activated is { } activated)
                {
                    scene!.InvokeActivate(activated);
                    RequestFrame();
                    SynchronizeAnimation(NowSeconds);
                }

                break;
            }

            case 3:
                pointerInside = false;
                Dispatch(Input(UiInputKind.PointerLeft, -1, -1, null, modifiers) with { PointerKind = kind, PointerId = pointerId });
                UpdateCursor();
                break;

            case 4:
                pressPointerId = null;
                if (Options.MultiTouch && kind == UiPointerKind.Touch && !core.HasPress && !appCapture)
                {
                    // A finger that held nothing still tells the app it's gone.
                    Dispatch(Input(UiInputKind.PointerCaptureLost, -1, -1, null, modifiers) with
                    {
                        PointerKind = kind,
                        PointerId = pointerId
                    });
                    break;
                }

                CancelPointer();
                break;
        }
    });

    // A pinch's first event names the element under the midpoint; the rest of the gesture keeps that path.
    internal void HandlePinch(int phase, float x, float y, float scale, int modifiers) => Guard(() =>
    {
        if (phase == 0)
        {
            pinchPath = core.HitTestDips(x, y)?.Path;
        }

        Dispatch(Input(UiInputKind.Pinch, x, y, pinchPath, modifiers) with
        {
            PointerKind = UiPointerKind.Touch,
            IsRepeat = phase != 0,
            Scale = phase == 0 || !float.IsFinite(scale) || scale <= 0 ? 1f : scale
        });
    });

    internal void HandleLostPointerCapture(int pointerId) => Guard(() =>
    {
        if (pointerId == releasedPointerId)
        {
            releasedPointerId = null;
            return;
        }

        if (pointerId == capturedPointerId && (core.HasPress || appCapture))
        {
            CancelPointer();
        }
    });

    internal bool HandleWheel(float x, float y, double deltaX, double deltaY, int deltaMode, int modifiers) =>
        GuardResult(() =>
        {
            // The DOM reports scrolling in pixels, lines or pages; turn it into Windows wheel units (120 per notch)
            // so existing scroll code and TextEditor.Scroll work unchanged. Browsers scroll about 100 pixels or
            // 3 lines per notch.
            double unitsPerDelta = deltaMode switch { 1 => 40, 2 => 120, _ => 1.2 };
            string? path = core.HitTestDips(x, y)?.Path;
            bool handled = false;
            int vertical = (int)Math.Round(-deltaY * unitsPerDelta);
            if (vertical != 0)
            {
                handled |= Dispatch(Input(UiInputKind.PointerWheel, x, y, path, modifiers) with
                {
                    WheelDelta = vertical
                });
            }

            int horizontal = (int)Math.Round(deltaX * unitsPerDelta);
            if (horizontal != 0)
            {
                handled |= Dispatch(Input(UiInputKind.PointerWheel, x, y, path, modifiers) with
                {
                    WheelDelta = horizontal,
                    HorizontalWheel = true
                });
            }

            return handled;
        });

    internal bool HandleKey(bool down, string code, bool repeat, int modifiers) => GuardResult(() =>
    {
        if (BrowserKeys.FromCode(code) is not { } key)
        {
            return false;
        }

        return Dispatch(Input(down ? UiInputKind.KeyDown : UiInputKind.KeyUp, -1, -1, null, modifiers) with
        {
            Key = key,
            IsRepeat = repeat
        });
    });

    internal bool HandleText(string value) => GuardResult(() =>
        value.Length > 0 && Dispatch(Input(UiInputKind.Text, -1, -1, null, 0) with { Text = value }));

    internal void HandleFocus(bool hasFocus) => Guard(() =>
    {
        focused = hasFocus;
        if (!hasFocus)
        {
            core.CancelPress();
            appCapture = false;
            ReleaseCapture();
            Dispatch(Input(UiInputKind.FocusLost, -1, -1, null, 0));
        }

        SynchronizeCaret();
    });

    internal void HandleCaretTick() => Guard(() =>
    {
        if (caretRunning)
        {
            Dispatch(Input(UiInputKind.CaretBlink, -1, -1, null, 0), restartCaret: false);
        }
    });

    internal void UploadImage(int imageId, int width, int height, Span<byte> rgba)
    {
        if (mounted)
        {
            page.UploadImage(id, imageId, width, height, rgba);
        }
    }

    internal void ReleaseImage(int imageId)
    {
        if (mounted)
        {
            page.ReleaseImage(id, imageId);
        }
    }

    /// <summary>
    /// Releases transient layout path caches and trims oversized description buffers. Safe to call when hidden or idle.
    /// </summary>
    public void TrimCaches()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        core.TrimLayoutCaches();
        describeBuilder.TrimExcess();
    }

    private void Render()
    {
        if (!mounted || cssWidth <= 0 || cssHeight <= 0)
        {
            return;
        }

        ElementFrame frame;
        describeBuilder.BeginHostPass(new UiViewport(cssWidth, cssHeight, (float)devicePixelRatio) { BottomInset = keyboardInset }, appearance);
        try
        {
            scene!.InvokeDescribe(describeBuilder, text);
            frame = core.Arrange(describeBuilder, cssWidth, cssHeight, 96, present);
        }
        finally
        {
            describeBuilder.EndHostPass();
        }

        DirtyRegionResult dirty = core.DirtyRegion(redrawAll, cssWidth, cssHeight, 96);
        if (dirty.Kind == DirtyRegionKind.Unchanged)
        {
            UpdateCursor();
            return;
        }

        images.BeginFrame();
        encoder.Encode(frame.Commands);
        bool full = dirty.Kind == DirtyRegionKind.FullSurface;
        PixelDirtyRect rect = dirty.Rect;
        page.Draw(id, encoder.OpsBuffer, encoder.StringsArray(), full, rect.Left, rect.Top, rect.Width,
            rect.Height, clearColor);
        images.EndFrame();
        core.MarkRendered();
        redrawAll = false;
        UpdateCursor();
    }

    private bool Dispatch(UiInputEvent input, bool restartCaret = true)
    {
        bool changed = scene!.InvokeInput(input);
        if (changed)
        {
            RequestFrame();
        }

        SynchronizeAnimation(input.TimeSeconds);
        SynchronizeCaret(restartCaret && input.Kind is UiInputKind.PointerDown or UiInputKind.PointerUp or
            UiInputKind.KeyDown or UiInputKind.Text or UiInputKind.PointerWheel);
        return changed;
    }

    private UiInputEvent Input(UiInputKind kind, float x, float y, string? path, int modifiers) =>
        new(kind, core.Frame, path, null, x, y, NowSeconds,
            Shift: (modifiers & 1) != 0,
            Control: (modifiers & 2) != 0,
            Alt: (modifiers & 4) != 0,
            Meta: (modifiers & 8) != 0);

    private void CancelPointer()
    {
        bool hadCapture = core.HasPress || appCapture;
        core.CancelPress();
        appCapture = false;
        ReleaseCapture();
        if (hadCapture)
        {
            Dispatch(Input(UiInputKind.PointerCaptureLost, -1, -1, null, 0));
        }
    }

    private void Capture(int pointerId)
    {
        capturedPointerId = pointerId;
        page.SetPointerCapture(id, pointerId, true);
    }

    private void ReleaseCapture()
    {
        if (capturedPointerId is { } pointerId && mounted)
        {
            capturedPointerId = null;
            releasedPointerId = pointerId;
            page.SetPointerCapture(id, pointerId, false);
        }
    }

    private void RequestFrame()
    {
        if (mounted && !frameRequested)
        {
            frameRequested = true;
            page.RequestFrame(id);
        }
    }

    private void SynchronizeAnimation(double now)
    {
        if (!mounted || scene is null)
        {
            return;
        }

        bool shouldRun = scene.InvokeHasActiveAnimations();
        if (shouldRun && !animating)
        {
            lastAnimationSeconds = now;
        }

        animating = shouldRun;
        if (animating)
        {
            RequestFrame();
        }
    }

    private void SynchronizeCaret(bool restart = false)
    {
        if (!mounted || scene is null)
        {
            return;
        }

        bool editorFocused = scene.InvokeIsTextEditorFocused();
        if (editorFocused != textInput)
        {
            // Keys and text go through a hidden text field while an editor is focused, so input methods, on-screen
            // keyboards and paste work; the canvas takes keys otherwise.
            textInput = editorFocused;
            page.SetTextInput(id, editorFocused);
        }

        bool shouldRun = focused && editorFocused;
        if (shouldRun && (!caretRunning || restart))
        {
            page.SetCaretTimer(id, Math.Max(50, Options.CaretBlinkMilliseconds));
            caretRunning = true;
        }
        else if (!shouldRun && caretRunning)
        {
            page.SetCaretTimer(id, 0);
            caretRunning = false;
        }
    }

    private void UpdateCursor()
    {
        if (!mounted)
        {
            return;
        }

        UiCursor next = cursorOverride ?? core.ResolveCursorDips(pointerInside, pointerX, pointerY);
        if (next != appliedCursor)
        {
            appliedCursor = next;
            page.SetCursor(id, next);
        }
    }

    internal static string CssCursor(UiCursor cursor) => cursor switch
    {
        UiCursor.Pointer => "pointer",
        UiCursor.Text => "text",
        UiCursor.Crosshair => "crosshair",
        UiCursor.Move => "move",
        UiCursor.NotAllowed => "not-allowed",
        UiCursor.Wait => "wait",
        UiCursor.Progress => "progress",
        UiCursor.Help => "help",
        UiCursor.ResizeHorizontal => "ew-resize",
        UiCursor.ResizeVertical => "ns-resize",
        UiCursor.ResizeNwSe => "nwse-resize",
        UiCursor.ResizeNeSw => "nesw-resize",
        UiCursor.None => "none",
        _ => "default"
    };

    private static UiPointerButton Button(int domButton) => domButton switch
    {
        1 => UiPointerButton.Middle,
        2 => UiPointerButton.Secondary,
        _ => UiPointerButton.Primary
    };

    private double Seconds(double milliseconds) => Math.Max(0, (milliseconds - startMilliseconds) / 1000);

    private void Guard(Action action)
    {
        if (!mounted)
        {
            return;
        }

        try
        {
            action();
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    private bool GuardResult(Func<bool> action)
    {
        if (!mounted)
        {
            return false;
        }

        try
        {
            return action();
        }
        catch (Exception exception)
        {
            Fault(exception);
            return false;
        }
    }

    private void Fault(Exception exception)
    {
        Console.Error.WriteLine($"ScratchGround: the browser host on '{Options.CanvasId}' stopped: {exception}");
        stopped.TrySetException(exception);
        try
        {
            Unmount();
        }
        catch (Exception unmountFailure)
        {
            Console.Error.WriteLine($"ScratchGround: unmounting after the failure also failed: {unmountFailure}");
        }
    }
}

/// <summary>The browser clipboard for <see cref="TextEditor"/>: copy and cut write through the async Clipboard API;
/// paste arrives as text input (see <see cref="BrowserUiHost.Clipboard"/>).</summary>
internal sealed class BrowserTextClipboard(BrowserUiHost host) : ITextClipboard
{
    public string? ReadText() => null;

    public bool TryWriteText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return host.Page.WriteClipboard(text);
    }
}
