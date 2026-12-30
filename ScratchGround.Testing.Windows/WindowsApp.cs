using System.Diagnostics;

namespace ScratchGround.Testing;

/// <summary>A Windows app running in its own window, on a thread of its own.</summary>
/// <remarks>
/// <para>
/// The window is real and shows on the desktop, with its own message loop, DirectWrite text and Direct2D drawing. Input
/// arrives as the messages Windows sends for a mouse and keyboard; those of the person at the computer are left out, so
/// they can go on working. Drawing is done by the processor rather than the graphics card, so pictures don't depend on
/// the card.
/// </para>
/// <para>
/// Time here is real: <see cref="UiApp.AdvanceAsync"/> waits. A file dialog belongs to Windows, so no step can answer one:
/// don't open one from a test.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var app = await WindowsApp.StartAsync(() => new NotesWindow());
/// await app.Get("new-note").TapAsync();
/// await app.AssertPictureAsync("new-note");
/// </code>
/// </example>
public sealed class WindowsApp : UiApp
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<WindowsUiHost> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WindowsUiHost? host;
    private ElementFrame? frame, arranged;
    private bool busy, disposed;

    private WindowsApp(Func<WindowsUiWindow> createWindow, WindowsOptions options)
    {
        var thread = new Thread(() =>
        {
            try
            {
                using WindowsUiWindow window = createWindow();
                WindowsUiHost created = window.WindowHost;
                created.WatchArranged(drawn => arranged = drawn);
                created.StartAutomation(options.ColorScheme).ContinueWith(_ => started.TrySetResult(created), TaskScheduler.Default);
                window.Run();
                ended.TrySetResult();
            }
            catch (Exception exception)
            {
                ended.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "ScratchGround Windows app"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    /// <summary>Opens an app's window and waits for its first frame.</summary>
    /// <param name="createWindow">Makes the window. It is called on the app's own thread. The test disposes the
    /// window.</param>
    /// <param name="options">The window's size and colour scheme; the app's own size when null.</param>
    /// <returns>The running app. Dispose it at the end of the test.</returns>
    /// <exception cref="UiTestException">The app threw while starting.</exception>
    public static async Task<WindowsApp> StartAsync(Func<WindowsUiWindow> createWindow, WindowsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(createWindow);
        options ??= new WindowsOptions();
        var app = new WindowsApp(createWindow, options);
        try
        {
            await app.StepAsync("start", async () =>
            {
                await app.UnlessEndedAsync(app.started.Task);
                app.host = await app.started.Task;
                if (options.Width is not null || options.Height is not null)
                {
                    await app.CatchUpAsync();
                    await app.SetSizeAsync(options.Width ?? app.Frame.Viewport.Width, options.Height ?? app.Frame.Viewport.Height);
                }
            });
            return app;
        }
        catch
        {
            await app.DisposeAsync();
            throw;
        }
    }

    /// <inheritdoc/>
    public override ElementFrame Frame => frame ?? throw new InvalidOperationException("The app has not drawn a frame.");

    /// <inheritdoc/>
    public override double Now => clock.Elapsed.TotalSeconds;

    /// <inheritdoc/>
    public override bool IsBusy => busy;

    /// <summary>Closes the window and waits for the app to end.</summary>
    /// <returns>A task that completes when it has ended.</returns>
    public override async ValueTask DisposeAsync()
    {
        if (!disposed)
        {
            disposed = true;
            host?.PostClose();
            // An app that threw has already failed the step it threw in.
            await ended.Task.WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    internal override ElementFrame? FrameOrNull => frame;

    internal override string PictureSet => "windows";

    internal override Task PointerAsync(PointerStep step)
    {
        if (step.Kind != UiPointerKind.Mouse || step.Action == PointerAction.Cancel)
        {
            throw new NotSupportedException(
                "ScratchGround's Windows host takes a mouse: Windows turns fingers and pens into one before it sees them.");
        }

        return OnThreadAsync(at => at.AutomateMouse(Pixels(step.X), Pixels(step.Y), step.Button,
            step.Action switch { PointerAction.Down => true, PointerAction.Up => false, _ => null },
            step.Modifiers.HasFlag(UiModifiers.Shift), step.Modifiers.HasFlag(UiModifiers.Control), step.Modifiers.HasFlag(UiModifiers.Alt)));
    }

    internal override Task WheelAsync(float x, float y, int delta, bool horizontal, UiModifiers modifiers) =>
        OnThreadAsync(at => at.AutomateWheel(Pixels(x), Pixels(y), delta, horizontal, modifiers.HasFlag(UiModifiers.Shift),
            modifiers.HasFlag(UiModifiers.Control), modifiers.HasFlag(UiModifiers.Alt)));

    internal override Task KeyAsync(UiKey key, bool down, bool repeat, UiModifiers modifiers) =>
        OnThreadAsync(at => at.AutomateKey(key, down, repeat, modifiers.HasFlag(UiModifiers.Shift),
            modifiers.HasFlag(UiModifiers.Control), modifiers.HasFlag(UiModifiers.Alt)));

    internal override async Task TypeCharacterAsync(string character)
    {
        (UiKey? key, bool shift) = KeyFor(character);
        if (key is null)
        {
            await OnThreadAsync(at => at.AutomateText(character));
            return;
        }

        UiModifiers modifiers = shift ? UiModifiers.Shift : UiModifiers.None;
        await KeyAsync(key.Value, down: true, repeat: false, modifiers);
        await KeyAsync(key.Value, down: false, repeat: false, modifiers);
    }

    internal override Task SetSizeAsync(float width, float height) => OnThreadAsync(at =>
    {
        ScreenPixelRect now = at.Bounds;
        at.SetBounds(new ScreenPixelRect(now.X, now.Y, Pixels(width), Pixels(height)), at.Dpi);
    });

    internal override Task ChangeColorSchemeAsync(UiColorScheme scheme) => OnThreadAsync(at => at.AutomateAppearance(scheme));

    internal override Task PassAsync(double seconds) =>
        seconds <= 0 ? Task.CompletedTask : UnlessEndedAsync(Task.Delay(TimeSpan.FromSeconds(seconds)));

    internal override async Task CatchUpAsync()
    {
        // Each look waits behind the messages already posted, a requested frame's among them. An animating app always wants
        // another frame, so it gets two: one for the input, and one more in case that frame asked for a second.
        bool animating = false, pending = true;
        for (int looks = 0; pending && looks < (animating ? 2 : 20); looks++)
        {
            await OnThreadAsync(at =>
            {
                frame = at.PresentedFrame;
                (animating, pending) = (at.IsAnimating, at.IsFramePending);
            });
        }

        busy = animating || pending;
    }

    internal override async Task<ElementFrame> ArrangedAsync()
    {
        ElementFrame? read = null;
        await OnThreadAsync(_ => read = arranged);
        return read ?? Frame;
    }

    internal override async Task<byte[]?> TakePictureAsync()
    {
        byte[]? png = null;
        await OnThreadAsync(at =>
        {
            byte[] rgba = at.AutomatedPicture(out int width, out int height);
            png = new Png(width, height, rgba).Encode();
        });
        return png;
    }

    private int Pixels(float dips) => (int)MathF.Round(dips * host!.Dpi / 96f);

    private Task OnThreadAsync(Action<WindowsUiHost> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        return UnlessEndedAsync(host!.AutomateAsync(() => action(host)));
    }

    // A window that has closed never answers, so watch for its end too.
    private async Task UnlessEndedAsync(Task work)
    {
        if (await Task.WhenAny(work, ended.Task) == work)
        {
            await work;
            return;
        }

        throw ended.Task.Exception?.InnerException is { } thrown
            ? Failure($"The app threw and stopped: {thrown.Message}", thrown)
            : Failure("The app closed its window.");
    }
}
