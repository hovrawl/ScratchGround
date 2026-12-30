using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace ScratchGround.Testing;

/// <summary>
/// An app running with no window and no browser, and the means to use it: find elements, act on them, move time and
/// read what is on screen.
/// </summary>
/// <remarks>
/// <para>
/// It runs the app's own <see cref="BrowserUiCanvas"/> on the real browser host, so presses, drags, capture, focus,
/// caret blinks and frames happen in the order they do in a browser. Only the page is a stand-in: nothing is drawn,
/// and text is measured roughly (0.55 of its size per character), the same on every machine. Check exact text fit and
/// looks in a real browser or on Windows.
/// </para>
/// <para>
/// The clock moves only when the test moves it: with <see cref="AdvanceAsync"/>, <see cref="SettleAsync"/> and
/// <see cref="WaitForAsync"/>, and by the time a gesture itself takes. After every step the app has handled the input
/// and drawn the frame that follows. The app is made and runs on a thread of its own, and only during a step, so a test
/// can read its state in between. App code that awaits something continues at a later step.
/// </para>
/// <para>
/// Await every step. They finish at once here, but the same steps are meant to run against a live app too.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var app = HeadlessApp.Start(() => new CounterCanvas(), new HeadlessOptions(390, 844));
/// await app.Get("increment").TapAsync();
/// Assert.Equal("Clicked 1 time", app.Get("count").Text);
/// app.AssertNoOverflow();
/// </code>
/// </example>
public sealed class HeadlessApp : IDisposable, IAsyncDisposable
{
    private const double FrameSeconds = 1 / 60d;

    // Two taps closer together than this read as a double tap (Windows' default double-click time).
    private const double DoubleTapSeconds = 0.5;

    private readonly BrowserUiCanvas canvas;
    private readonly BrowserUiHost host;
    private readonly HeadlessPage page;
    private readonly HeadlessContext context;
    private readonly List<string> steps = [];
    private double lastTap = double.NegativeInfinity;
    private bool disposed;

    private HeadlessApp(BrowserUiCanvas canvas, HeadlessOptions options, HeadlessContext context)
    {
        this.canvas = canvas;
        this.context = context;
        host = canvas.CanvasHost;
        page = new HeadlessPage(options);
        host.Page = page;
    }

    /// <summary>Starts an app on a screen and draws its first frame.</summary>
    /// <param name="createCanvas">Makes the app's canvas. It is called on the app's own thread. The headless app disposes
    /// the canvas.</param>
    /// <param name="options">The screen; 1280 by 800 by default.</param>
    /// <returns>The running app. Dispose it at the end of the test.</returns>
    /// <exception cref="HeadlessAppException">The app threw while starting.</exception>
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
            app!.Step($"start at {options.Width:0.#}x{options.Height:0.#}",
                () => app.canvas.MountAsync().GetAwaiter().GetResult());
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
                app.Dispose();
            }

            throw;
        }
    }

    /// <summary>The frame on screen.</summary>
    public ElementFrame Frame =>
        host.PresentedFrame ?? throw new InvalidOperationException("The app has not drawn a frame.");

    /// <summary>Seconds on the app's clock since it started.</summary>
    public double Now => page.Milliseconds / 1000;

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

    /// <summary>Finds an element by its id.</summary>
    /// <param name="id">The id it was opened with. When several elements share it, narrow it down from their container:
    /// <c>app.Get("list").Get("remove")</c>.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public HeadlessElement Get(string id) => HeadlessElement.ById(this, null, id);

    /// <summary>Finds an element by its address: the ids from the root down.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public HeadlessElement Get(ElementAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = address.ToElementPath();
        return new HeadlessElement(this, null, $"the element at {UiTree.Name(path)}", element => element.Path == path);
    }

    /// <summary>Finds an element by the text it shows.</summary>
    /// <param name="text">The text.</param>
    /// <param name="exact">Whether it must be the whole text; false also finds text that contains it.</param>
    /// <returns>The element holding the text, looked up again each time it is used. Tapping it taps the button it is
    /// in.</returns>
    public HeadlessElement GetByText(string text, bool exact = true) => HeadlessElement.ByText(this, null, text, exact);

    /// <summary>Finds an interactive element by its action.</summary>
    /// <param name="action">The <see cref="ElementInteraction.Action"/> it was described with.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public HeadlessElement GetByAction(string action) => HeadlessElement.ByAction(this, null, action);

    /// <summary>Moves the clock on, running the frames and caret blinks that fall in that time.</summary>
    /// <param name="seconds">How far, in seconds.</param>
    /// <returns>A task that completes when it is done.</returns>
    public Task AdvanceAsync(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        return Step($"advance {seconds:0.###} s", () => Elapse(seconds));
    }

    /// <summary>Moves the clock on until nothing is animating or waiting to be drawn.</summary>
    /// <param name="limitSeconds">How long to give it on the app's clock.</param>
    /// <returns>A task that completes when the app is still.</returns>
    /// <exception cref="HeadlessAppException">It was still moving at the limit. An app that never rests, such as a game,
    /// needs <see cref="AdvanceAsync"/> or <see cref="WaitForAsync"/> instead.</exception>
    public Task SettleAsync(double limitSeconds = 5) => Step("settle", () =>
    {
        for (double waited = 0; host.IsAnimating || page.FrameRequested || context.HasWork; waited += FrameSeconds)
        {
            if (waited >= limitSeconds)
            {
                throw Failure($"The app was still {(host.IsAnimating ? "animating" : "redrawing")} after {limitSeconds:0.###} s.");
            }

            Elapse(FrameSeconds);
        }
    });

    /// <summary>Waits until something is true, moving the app's clock a frame at a time and leaving real time for work
    /// the app started, such as a request.</summary>
    /// <param name="condition">What to wait for.</param>
    /// <param name="timeout">How long to wait in real time; 5 seconds by default.</param>
    /// <param name="what">What is awaited, for the failure message. The compiler fills it in.</param>
    /// <returns>A task that completes when the condition is true.</returns>
    /// <exception cref="HeadlessAppException">The time ran out.</exception>
    public async Task WaitForAsync(Func<bool> condition, TimeSpan? timeout = null,
        [CallerArgumentExpression(nameof(condition))] string? what = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        TimeSpan limit = timeout ?? TimeSpan.FromSeconds(5);
        var clock = Stopwatch.StartNew();
        await Step($"wait for {what}", static () => { });
        while (!condition())
        {
            if (clock.Elapsed >= limit)
            {
                throw Failure($"Waited {limit.TotalSeconds:0.###} s for {what}.");
            }

            await Task.Delay(2);
            Perform(() => Elapse(FrameSeconds));
        }
    }

    /// <summary>Types text as from a keyboard: each letter, digit and space with its key, a line break as Enter, a tab as
    /// Tab, and anything else as the text alone, as a phone or an input method sends it.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes when it is typed.</returns>
    public Task TypeAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Step($"type \"{text}\"", () =>
        {
            page.GainFocus();
            TextElementEnumerator characters = StringInfo.GetTextElementEnumerator(text.ReplaceLineEndings("\n"));
            while (characters.MoveNext())
            {
                string character = characters.GetTextElement();
                (UiKey? key, bool shift) = KeyFor(character);
                HeadlessModifiers modifiers = shift ? HeadlessModifiers.Shift : HeadlessModifiers.None;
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

                Flush();
            }
        });
    }

    /// <summary>Pastes text, as Ctrl+V does in a browser: the shortcut, then the text in one piece.</summary>
    /// <param name="text">The text on the clipboard.</param>
    /// <returns>A task that completes when it is pasted.</returns>
    public Task PasteAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Step($"paste \"{text}\"", () =>
        {
            page.GainFocus();
            page.Key(UiKey.V, down: true, repeat: false, HeadlessModifiers.Control);
            page.Text(text.ReplaceLineEndings("\n"));
            page.Key(UiKey.V, down: false, repeat: false, HeadlessModifiers.Control);
        });
    }

    /// <summary>Presses and releases a key. It types nothing; use <see cref="TypeAsync"/> for text.</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Modifier keys held with it.</param>
    /// <param name="holdSeconds">How long to hold it. A key held longer than half a second repeats.</param>
    /// <returns>A task that completes when it is released.</returns>
    public Task PressKeyAsync(UiKey key, HeadlessModifiers modifiers = HeadlessModifiers.None, double holdSeconds = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(holdSeconds);
        return Step($"press {(modifiers == HeadlessModifiers.None ? "" : $"{modifiers}+")}{key}", () =>
        {
            page.GainFocus();
            page.Key(key, down: true, repeat: false, modifiers);
            Flush();
            double held = Math.Min(holdSeconds, 0.5);
            Elapse(held);
            for (; held < holdSeconds; held += 1 / 30d)
            {
                page.Key(key, down: true, repeat: true, modifiers);
                Elapse(1 / 30d);
            }

            page.Key(key, down: false, repeat: false, modifiers);
        });
    }

    /// <summary>Taps or clicks a point, whatever is there. To tap an element, use
    /// <see cref="HeadlessElement.TapAsync"/>, which checks that it can be reached.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when it is done.</returns>
    public Task TapAtAsync(float x, float y, UiPointerKind kind = UiPointerKind.Mouse,
        UiPointerButton button = UiPointerButton.Primary, HeadlessModifiers modifiers = HeadlessModifiers.None) =>
        Step($"tap {Point(x, y)}", () => Tap(x, y, kind, button, modifiers, again: false));

    /// <summary>Drags from one point to another, taking a quarter of a second or as long as asked.</summary>
    /// <param name="fromX">Where it starts, horizontally.</param>
    /// <param name="fromY">Where it starts, vertically.</param>
    /// <param name="toX">Where it ends, horizontally.</param>
    /// <param name="toY">Where it ends, vertically.</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="seconds">How long it takes on the app's clock; a quick one can end in a fling.</param>
    /// <param name="button">Which button.</param>
    /// <returns>A task that completes when the pointer is released.</returns>
    public Task DragAsync(float fromX, float fromY, float toX, float toY, UiPointerKind kind = UiPointerKind.Mouse,
        double seconds = 0.25, UiPointerButton button = UiPointerButton.Primary) =>
        Step($"drag {Point(fromX, fromY)} to {Point(toX, toY)}", () => Drag(fromX, fromY, toX, toY, kind, seconds, button));

    /// <summary>Puts two fingers down either side of a point and spreads or pinches them, taking a quarter of a second.
    /// </summary>
    /// <param name="x">The point midway between them, horizontally.</param>
    /// <param name="y">The point midway between them, vertically.</param>
    /// <param name="scale">How much further apart they end: 2 spreads them to twice the distance, 0.5 brings them to
    /// half.</param>
    /// <returns>A task that completes when both have lifted.</returns>
    public Task PinchAtAsync(float x, float y, float scale)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scale);
        return Step($"pinch {Point(x, y)} by {scale:0.###}", () =>
        {
            // Both fingers must land on the canvas. After that they are captured, and may leave it.
            float room = Math.Max(2, Math.Min(x, page.Width - x) * 1.8f);
            float start = Math.Min(scale < 1 ? 80 / scale : 80, room);
            const int First = 101, Second = 102, Moves = 15;
            page.PointerDown(x - start / 2, y, UiPointerKind.Touch, First, UiPointerButton.Primary, HeadlessModifiers.None);
            page.PointerDown(x + start / 2, y, UiPointerKind.Touch, Second, UiPointerButton.Primary, HeadlessModifiers.None);
            Flush();
            for (int move = 1; move <= Moves; move++)
            {
                float half = start * (1 + (scale - 1) * move / Moves) / 2;
                Elapse(FrameSeconds);
                page.PointerMove(x - half, y, UiPointerKind.Touch, First, HeadlessModifiers.None);
                page.PointerMove(x + half, y, UiPointerKind.Touch, Second, HeadlessModifiers.None);
                Flush();
            }

            float end = start * scale / 2;
            page.PointerUp(x - end, y, UiPointerKind.Touch, First, UiPointerButton.Primary, HeadlessModifiers.None);
            page.PointerUp(x + end, y, UiPointerKind.Touch, Second, UiPointerButton.Primary, HeadlessModifiers.None);
        });
    }

    /// <summary>Turns the wheel over a point.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="delta">How far, 120 a notch: positive is away from the user, which scrolls up, or right when
    /// <paramref name="horizontal"/> is true.</param>
    /// <param name="horizontal">Whether it scrolls sideways.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when it is done.</returns>
    public Task WheelAtAsync(float x, float y, int delta, bool horizontal = false,
        HeadlessModifiers modifiers = HeadlessModifiers.None) =>
        Step($"wheel {delta} at {Point(x, y)}", () => page.Wheel(x, y, horizontal ? 0 : delta, horizontal ? delta : 0, modifiers));

    /// <summary>Puts a pointer down and leaves it there, for gestures the other methods don't cover, such as two hands at
    /// once.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer; give each finger its own.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerDownAsync(float x, float y, UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1,
        UiPointerButton button = UiPointerButton.Primary, HeadlessModifiers modifiers = HeadlessModifiers.None) =>
        Step($"{kind} {pointerId} down at {Point(x, y)}", () => page.PointerDown(x, y, kind, pointerId, button, modifiers));

    /// <summary>Moves a pointer in one go. With no button down a mouse hovers.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerMoveAsync(float x, float y, UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1,
        HeadlessModifiers modifiers = HeadlessModifiers.None) =>
        Step($"{kind} {pointerId} to {Point(x, y)}", () => page.PointerMove(x, y, kind, pointerId, modifiers));

    /// <summary>Lifts a pointer.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerUpAsync(float x, float y, UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1,
        UiPointerButton button = UiPointerButton.Primary, HeadlessModifiers modifiers = HeadlessModifiers.None) =>
        Step($"{kind} {pointerId} up at {Point(x, y)}", () => page.PointerUp(x, y, kind, pointerId, button, modifiers));

    /// <summary>Takes a pointer away without a release, as a browser does when the system claims the gesture.</summary>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerCancelAsync(UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1) =>
        Step($"{kind} {pointerId} cancelled", () => page.PointerCancel(kind, pointerId));

    /// <summary>Takes keyboard focus away from the app, as switching to another window does.</summary>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task LoseFocusAsync() => Step("lose focus", page.LoseFocus);

    /// <summary>Changes the canvas's size, as resizing the window or turning a phone does.</summary>
    /// <param name="width">The new width in logical units (DIPs).</param>
    /// <param name="height">The new height in logical units (DIPs).</param>
    /// <param name="pixelRatio">The new pixels per logical unit, or null to keep it.</param>
    /// <returns>A task that completes when the app has drawn at the new size.</returns>
    public Task ResizeAsync(float width, float height, float? pixelRatio = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        return Step($"resize to {width:0.#}x{height:0.#}",
            () => page.Resize(width, height, pixelRatio ?? page.PixelRatio, page.KeyboardInset));
    }

    /// <summary>Shows a phone's keyboard over the bottom of the canvas, or hides it with 0.</summary>
    /// <param name="height">How much it covers, in logical units (DIPs).</param>
    /// <returns>A task that completes when the app has drawn around it.</returns>
    public Task SetKeyboardHeightAsync(float height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        return Step($"keyboard {height:0.#} high", () => page.Resize(page.Width, page.Height, page.PixelRatio, height));
    }

    /// <summary>Changes the system's light or dark choice.</summary>
    /// <param name="scheme">The new choice.</param>
    /// <returns>A task that completes when the app has drawn with it.</returns>
    public Task SetColorSchemeAsync(UiColorScheme scheme) => Step($"{scheme} colour scheme", () => page.SetColorScheme(scheme));

    /// <summary>The elements on screen that have a name, text or an action, one a line and indented under each other, as
    /// <c>name [action] "text" x,y widthxheight</c>.</summary>
    /// <returns>The tree as text.</returns>
    public string Tree() => UiTree.Write(Frame);

    /// <summary>Lists content that doesn't fit where it was laid out, before the app moves anything for show. See
    /// <see cref="ElementFrame.FindOverflow"/>.</summary>
    /// <returns>The findings; empty when everything fits. Text widths here are rough, so a close fit is worth checking
    /// on a real host.</returns>
    public IReadOnlyList<LayoutOverflow> FindOverflow() => (page.Arranged ?? Frame).FindOverflow();

    /// <summary>Fails when content doesn't fit where it was laid out; see <see cref="FindOverflow"/>.</summary>
    /// <exception cref="HeadlessAppException">Something overflows. The message lists it.</exception>
    public void AssertNoOverflow()
    {
        IReadOnlyList<LayoutOverflow> findings = FindOverflow();
        if (findings.Count > 0)
        {
            throw Failure(string.Join('\n', findings.Select(finding =>
                $"{string.Join(", ", finding.Elements.Select(element => UiTree.Name(element.Path)))} " +
                $"{(finding.Grade == LayoutOverflowGrade.Warning ? "is cut off by" : "goes past")} " +
                $"{(finding.Container is { } container ? UiTree.Name(container.Path) : "the viewport")} " +
                string.Create(CultureInfo.InvariantCulture, $"by {finding.Amount:0.##}, {(finding.Axis == LayoutAxis.Horizontal ? "sideways" : "up or down")}.")).Prepend("Content doesn't fit.")));
        }
    }

    /// <summary>Unmounts and disposes the canvas.</summary>
    public void Dispose()
    {
        if (!disposed)
        {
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
    }

    /// <summary>Unmounts and disposes the canvas.</summary>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }

    internal HeadlessPage Page => page;

    /// <summary>Does one thing the test asked for, names it for failure messages, and lets the app catch up.</summary>
    internal Task Step(string name, Action action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        steps.Add(name);
        Perform(action);
        return Task.CompletedTask;
    }

    internal void Tap(float x, float y, UiPointerKind kind, UiPointerButton button, HeadlessModifiers modifiers, bool again)
    {
        // Two separate taps in a test are two taps, not a double tap, so leave a person's pause between them.
        double since = Now - lastTap;
        if (!again && since <= DoubleTapSeconds)
        {
            Elapse(DoubleTapSeconds - since + FrameSeconds);
        }

        if (kind != UiPointerKind.Touch)
        {
            page.PointerMove(x, y, kind, 1, modifiers);
            Flush();
        }

        page.PointerDown(x, y, kind, 1, button, modifiers);
        Flush();
        Elapse(0.05);
        page.PointerUp(x, y, kind, 1, button, modifiers);
        lastTap = Now;
    }

    internal void Drag(float fromX, float fromY, float toX, float toY, UiPointerKind kind, double seconds,
        UiPointerButton button)
    {
        if (kind != UiPointerKind.Touch)
        {
            page.PointerMove(fromX, fromY, kind, 1, HeadlessModifiers.None);
            Flush();
        }

        page.PointerDown(fromX, fromY, kind, 1, button, HeadlessModifiers.None);
        Flush();
        int moves = Math.Max(2, (int)Math.Round(seconds / FrameSeconds));
        for (int move = 1; move <= moves; move++)
        {
            Elapse(seconds / moves);
            page.PointerMove(fromX + (toX - fromX) * move / moves, fromY + (toY - fromY) * move / moves, kind, 1,
                HeadlessModifiers.None);
            Flush();
        }

        page.PointerUp(toX, toY, kind, 1, button, HeadlessModifiers.None);
    }

    /// <summary>A failure with the last steps and the elements on screen.</summary>
    internal HeadlessAppException Failure(string message, Exception? inner = null)
    {
        const int Shown = 12;
        var text = new StringBuilder(message).Append("\n\nSteps:\n");
        if (steps.Count > Shown)
        {
            text.Append("  (").Append(steps.Count - Shown).Append(" earlier)\n");
        }

        foreach (string step in steps.TakeLast(Shown))
        {
            text.Append("  ").Append(step).Append('\n');
        }

        if (host.PresentedFrame is { } frame)
        {
            text.Append("\nOn screen:\n").Append(UiTree.Write(frame));
        }

        return new HeadlessAppException(text.ToString(), inner);
    }

    internal static string Point(float x, float y) => string.Create(CultureInfo.InvariantCulture, $"{x:0.#},{y:0.#}");

    /// <summary>Draws the frames that are waiting, at the clock's current time. An animating app always wants another, so
    /// it gets two: one for the input, and one more in case that frame asked for a second layout.</summary>
    internal void Flush()
    {
        context.Drain();
        for (int frames = 0; page.FrameRequested && frames < (host.IsAnimating ? 2 : 20); frames++)
        {
            page.RunFrame();
            context.Drain();
        }

        ThrowIfStopped();
    }

    internal void Elapse(double seconds)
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
    }

    private void Perform(Action action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        try
        {
            context.Run(() =>
            {
                action();
                Flush();
            });
        }
        catch (HeadlessAppException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw Failure($"The app threw: {exception.Message}", exception);
        }
    }

    // The host catches what a hook throws and stops, so a page keeps working. A test wants to hear about it.
    private void ThrowIfStopped()
    {
        if (host.Stopped.Exception?.InnerException is { } thrown)
        {
            throw Failure($"The app threw and stopped: {thrown.Message}", thrown);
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
}
