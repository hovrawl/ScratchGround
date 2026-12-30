namespace ScratchGround.Testing;

/// <summary>An app running with no window and no browser, on a clock the test moves.</summary>
/// <remarks>
/// <para>
/// It runs the app's own <see cref="BrowserUiCanvas"/> on the real browser host, so presses, drags, capture, focus,
/// caret blinks and frames happen in the order they do in a browser. Only the page is a stand-in: nothing is drawn,
/// and text is measured roughly (0.55 of its size per character), the same on every machine. Check exact text fit and
/// looks in a real browser or on Windows.
/// </para>
/// <para>
/// The clock moves only when the test moves it: with <see cref="UiApp.AdvanceAsync"/>, <see cref="UiApp.SettleAsync"/> and
/// <see cref="UiApp.WaitForAsync"/>, and by the time a gesture itself takes. The app is made and runs on a thread of its
/// own, and only during a step, so a test can read its state in between. App code that awaits something continues at a
/// later step.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var app = HeadlessApp.Start(() => new CounterCanvas(), new HeadlessOptions(390, 844));
/// await app.Get("increment").TapAsync();
/// Assert.Equal("Clicked 1 time", app.Get("count").Text);
/// await app.AssertNoOverflowAsync();
/// </code>
/// </example>
public sealed class HeadlessApp : UiApp
{
    private readonly BrowserUiCanvas canvas;
    private readonly BrowserUiHost host;
    private readonly HeadlessPage page;
    private readonly HeadlessContext context;
    private ElementFrame? arranged;
    private bool disposed;

    private HeadlessApp(BrowserUiCanvas canvas, HeadlessOptions options, HeadlessContext context)
    {
        this.canvas = canvas;
        this.context = context;
        host = canvas.CanvasHost;
        page = new HeadlessPage(options);
        host.Page = page;
        host.WatchArranged(canvas, frame => arranged = frame);
    }

    /// <summary>Starts an app on a screen and draws its first frame.</summary>
    /// <param name="createCanvas">Makes the app's canvas. It is called on the app's own thread. The headless app disposes
    /// the canvas.</param>
    /// <param name="options">The screen; 1280 by 800 by default.</param>
    /// <returns>The running app. Dispose it at the end of the test.</returns>
    /// <exception cref="UiTestException">The app threw while starting.</exception>
    public static HeadlessApp Start(Func<BrowserUiCanvas> createCanvas, HeadlessOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(createCanvas);
        options ??= new HeadlessOptions();
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Height, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.PixelRatio);
        var context = new HeadlessContext();
        HeadlessApp? app = null;
        try
        {
            context.Run(() => app = new HeadlessApp(createCanvas(), options, context));
            // Nothing here waits, so the step is done when it returns.
            app!.StepAsync($"start at {options.Width:0.#}x{options.Height:0.#}", () => app.On(() => app.canvas.MountAsync()
                .GetAwaiter().GetResult())).GetAwaiter().GetResult();
            return app;
        }
        catch
        {
            if (app is null)
            {
                context.Dispose();
            }
            else
            {
                app.Stop();
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public override ElementFrame Frame =>
        host.PresentedFrame ?? throw new InvalidOperationException("The app has not drawn a frame.");

    /// <inheritdoc/>
    public override double Now => page.Milliseconds / 1000;

    /// <inheritdoc/>
    public override bool IsBusy => host.IsAnimating || page.FrameRequested || context.HasWork;

    /// <summary>Whether the app is asking for animation frames.</summary>
    public bool IsAnimating => host.IsAnimating;

    /// <summary>How many frames changed what is on screen. A frame that comes out the same isn't counted, so an app
    /// that has nothing to do leaves this alone.</summary>
    public int FramesDrawn => page.FramesDrawn;

    /// <summary>The cursor the app shows where the pointer is.</summary>
    public UiCursor Cursor => page.Cursor;

    /// <summary>What the app last copied, or null.</summary>
    public string? ClipboardText => page.Clipboard;

    /// <summary>Whether the app has a text editor focused, so a phone would show its keyboard.</summary>
    public bool IsTakingText => page.TextInput;

    /// <summary>Pastes text, as Ctrl+V does in a browser: the shortcut, then the text in one piece.</summary>
    /// <param name="text">The text on the clipboard.</param>
    /// <returns>A task that completes when it is pasted.</returns>
    public Task PasteAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return StepAsync($"paste \"{text}\"", () => On(() =>
        {
            page.GainFocus();
            page.Key(UiKey.V, down: true, repeat: false, UiModifiers.Control);
            page.Text(text.ReplaceLineEndings("\n"));
            page.Key(UiKey.V, down: false, repeat: false, UiModifiers.Control);
        }));
    }

    /// <summary>Takes keyboard focus away from the app, as switching to another window does.</summary>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task LoseFocusAsync() => StepAsync("lose focus", () => On(page.LoseFocus));

    /// <summary>Shows a phone's keyboard over the bottom of the canvas, or hides it with 0.</summary>
    /// <param name="height">How much it covers, in logical units (DIPs).</param>
    /// <returns>A task that completes when the app has drawn around it.</returns>
    public Task SetKeyboardHeightAsync(float height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        return StepAsync($"keyboard {height:0.#} high",
            () => On(() => page.Resize(page.Width, page.Height, page.PixelRatio, height)));
    }

    /// <summary>Unmounts and disposes the canvas.</summary>
    /// <returns>A completed task.</returns>
    public override ValueTask DisposeAsync()
    {
        Stop();
        return ValueTask.CompletedTask;
    }

    /// <summary>Does something with the app on its own thread.</summary>
    internal void Use(Action<IUiAutomationHost> action) => context.Run(() => action(canvas));

    internal override ElementFrame? FrameOrNull => host.PresentedFrame;

    // Never asked for: nothing is drawn.
    internal override string PictureSet => "headless";

    internal override Task PointerAsync(PointerStep step) => On(() =>
    {
        switch (step.Action)
        {
            case PointerAction.Move:
                page.PointerMove(step.X, step.Y, step.Kind, step.Id, step.Modifiers);
                break;
            case PointerAction.Down:
                page.PointerDown(step.X, step.Y, step.Kind, step.Id, step.Button, step.Modifiers);
                break;
            case PointerAction.Up:
                page.PointerUp(step.X, step.Y, step.Kind, step.Id, step.Button, step.Modifiers);
                break;
            default:
                page.PointerCancel(step.Kind, step.Id);
                break;
        }
    });

    internal override Task WheelAsync(float x, float y, int delta, bool horizontal, UiModifiers modifiers) =>
        On(() => page.Wheel(x, y, horizontal ? 0 : delta, horizontal ? delta : 0, modifiers));

    internal override Task KeyAsync(UiKey key, bool down, bool repeat, UiModifiers modifiers) => On(() =>
    {
        page.GainFocus();
        page.Key(key, down, repeat, modifiers);
        if (down && (modifiers & ~UiModifiers.Shift) == 0 && TextFor(key, modifiers == UiModifiers.Shift) is { } text)
        {
            page.Text(text);
        }
    });

    internal override Task TypeCharacterAsync(string character) => On(() =>
    {
        page.GainFocus();
        (UiKey? key, bool shift) = KeyFor(character);
        UiModifiers modifiers = shift ? UiModifiers.Shift : UiModifiers.None;
        if (key is { } down)
        {
            page.Key(down, down: true, repeat: false, modifiers);
        }

        if (character is not ("\n" or "\t"))
        {
            page.Text(character);
        }

        if (key is { } up)
        {
            page.Key(up, down: false, repeat: false, modifiers);
        }
    });

    internal override Task SetSizeAsync(float width, float height) =>
        On(() => page.Resize(width, height, page.PixelRatio, page.KeyboardInset));

    internal override Task ChangeColorSchemeAsync(UiColorScheme scheme) => On(() => page.SetColorScheme(scheme));

    internal override Task PassAsync(double seconds)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        context.Run(() =>
        {
            // Whole frames, then what is left over.
            for (double left = seconds; left > 1e-9;)
            {
                double step = Math.Min(left, FrameSeconds);
                left -= step;
                page.Elapse(step * 1000);
                if (page.FrameRequested)
                {
                    page.RunFrame();
                }

                context.Drain();
                ThrowIfStopped();
            }
        });
        return Task.CompletedTask;
    }

    internal override Task CatchUpAsync() => On(static () => { });

    internal override Task<ElementFrame> ArrangedAsync() => Task.FromResult(arranged ?? Frame);

    internal override Task<byte[]?> TakePictureAsync() => Task.FromResult<byte[]?>(null);

    // Does something on the app's thread, then draws the frames that are waiting at the clock's current time. An animating
    // app always wants another, so it gets two: one for the input, and one more in case that frame asked for a second
    // layout.
    private Task On(Action action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        context.Run(() =>
        {
            action();
            context.Drain();
            for (int frames = 0; page.FrameRequested && frames < (host.IsAnimating ? 2 : 20); frames++)
            {
                page.RunFrame();
                context.Drain();
            }

            ThrowIfStopped();
        });
        return Task.CompletedTask;
    }

    // The host catches what a hook throws and stops, so a page keeps working. A test wants to hear about it.
    private void ThrowIfStopped()
    {
        if (host.Stopped.Exception?.InnerException is { } thrown)
        {
            throw Failure($"The app threw and stopped: {thrown.Message}", thrown);
        }
    }

    private void Stop()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            context.Run(canvas.Dispose);
        }
        finally
        {
            context.Dispose();
        }
    }

    private static (UiKey? Key, bool Shift) KeyFor(string character) => character switch
    {
        "\n" => (UiKey.Enter, false),
        "\t" => (UiKey.Tab, false),
        " " => (UiKey.Space, false),
        [>= 'a' and <= 'z'] => (UiKey.A + (character[0] - 'a'), false),
        [>= 'A' and <= 'Z'] => (UiKey.A + (character[0] - 'A'), true),
        [>= '0' and <= '9'] => (UiKey.D0 + (character[0] - '0'), false),
        _ => (null, false)
    };

    private static string? TextFor(UiKey key, bool shift) => key switch
    {
        UiKey.Space => " ",
        >= UiKey.A and <= UiKey.Z => ((char)((shift ? 'A' : 'a') + (key - UiKey.A))).ToString(),
        // Shift and a digit type a sign that depends on the keyboard's layout, so leave it to TypeAsync.
        >= UiKey.D0 and <= UiKey.D9 when !shift => ((char)('0' + (key - UiKey.D0))).ToString(),
        _ => null
    };
}
