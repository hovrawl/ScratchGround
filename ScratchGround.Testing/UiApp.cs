using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>
/// A running app and the means to use it: find elements, act on them, wait, and read what is on screen. The same steps
/// work wherever the app runs. <see cref="HeadlessApp"/> runs it with no window or browser.
/// </summary>
/// <remarks>
/// <para>
/// Await every step. When one completes, the app has handled the input and drawn the frame that follows, and
/// <see cref="Frame"/> and the elements read from that frame.
/// </para>
/// <para>
/// A step that can't be done fails with a <see cref="UiTestException"/> that lists the steps before it and the elements on
/// screen. When <see cref="UiReports.Folder"/> is set, it also writes them to a page there.
/// </para>
/// </remarks>
public abstract class UiApp : IAsyncDisposable
{
    internal const double FrameSeconds = 1 / 60d;

    // Two taps closer together than this read as a double tap (Windows' default double-click time).
    private const double DoubleTapSeconds = 0.5;

    private readonly List<UiStep> steps = [];
    private double lastTap = double.NegativeInfinity;

    private protected UiApp()
    {
    }

    /// <summary>The frame on screen after the last step.</summary>
    /// <remarks>Read from a live app, its elements carry their place, text, action, clipping and padding, and there are no
    /// draw commands.</remarks>
    public abstract ElementFrame Frame { get; }

    /// <summary>Seconds on the app's clock since it started.</summary>
    public abstract double Now { get; }

    /// <summary>Whether the app is animating or has a frame waiting.</summary>
    public abstract bool IsBusy { get; }

    /// <summary>Finds an element by its id.</summary>
    /// <param name="id">The id it was opened with. When several elements share it, narrow it down from their container:
    /// <c>app.Get("list").Get("remove")</c>.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement Get(string id) => UiElement.ById(this, null, id);

    /// <summary>Finds an element by its address: the ids from the root down.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement Get(ElementAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        string path = address.ToElementPath();
        return new UiElement(this, null, $"the element at {UiTree.Name(path)}", element => element.Path == path);
    }

    /// <summary>Finds an element by the text it shows.</summary>
    /// <param name="text">The text.</param>
    /// <param name="exact">Whether it must be the whole text; false also finds text that contains it.</param>
    /// <returns>The element holding the text, looked up again each time it is used. Tapping it taps the button it is
    /// in.</returns>
    public UiElement GetByText(string text, bool exact = true) => UiElement.ByText(this, null, text, exact);

    /// <summary>Finds an interactive element by its action.</summary>
    /// <param name="action">The <see cref="ElementInteraction.Action"/> it was described with.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement GetByAction(string action) => UiElement.ByAction(this, null, action);

    /// <summary>Finds an element by what it is and what it is called, as a screen reader would.</summary>
    /// <param name="role">What it is. An element with an action is a <see cref="UiRole.Button"/> unless the app says
    /// otherwise; see <see cref="ElementSemantics"/>.</param>
    /// <param name="name">What it is called: the name the app gives it, or the text in it. Null for any.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement GetByRole(UiRole role, string? name = null) => UiElement.ByRole(this, null, role, name);

    /// <summary>Lets time pass for the app: on its own clock when headless, and in real time in a live app.</summary>
    /// <param name="seconds">How long, in seconds.</param>
    /// <returns>A task that completes when it is done.</returns>
    public Task AdvanceAsync(double seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        return StepAsync($"advance {seconds:0.###} s", () => PassAsync(seconds));
    }

    /// <summary>Lets time pass until nothing is animating or waiting to be drawn.</summary>
    /// <param name="limitSeconds">How long to give it on the app's clock.</param>
    /// <returns>A task that completes when the app is still.</returns>
    /// <exception cref="UiTestException">It was still moving at the limit. An app that never rests, such as a game, needs
    /// <see cref="AdvanceAsync"/> or <see cref="WaitForAsync"/> instead.</exception>
    public Task SettleAsync(double limitSeconds = 5) => StepAsync("settle", async () =>
    {
        await CatchUpAsync();
        double until = Now + limitSeconds;
        while (IsBusy)
        {
            if (Now >= until)
            {
                throw Failure($"The app was still moving after {limitSeconds:0.###} s.");
            }

            await PassAsync(FrameSeconds);
            await CatchUpAsync();
        }
    });

    /// <summary>Waits until something is true, letting the app run and leaving real time for work it started, such as a
    /// request.</summary>
    /// <param name="condition">What to wait for.</param>
    /// <param name="timeout">How long to wait in real time; 5 seconds by default.</param>
    /// <param name="what">What is awaited, for the failure message. The compiler fills it in.</param>
    /// <returns>A task that completes when the condition is true.</returns>
    /// <exception cref="UiTestException">The time ran out.</exception>
    public Task WaitForAsync(Func<bool> condition, TimeSpan? timeout = null,
        [CallerArgumentExpression(nameof(condition))] string? what = null)
    {
        ArgumentNullException.ThrowIfNull(condition);
        TimeSpan limit = timeout ?? TimeSpan.FromSeconds(5);
        return StepAsync($"wait for {what}", async () =>
        {
            var clock = Stopwatch.StartNew();
            await CatchUpAsync();
            while (!condition())
            {
                if (clock.Elapsed >= limit)
                {
                    throw Failure($"Waited {limit.TotalSeconds:0.###} s for {what}.");
                }

                await Task.Delay(2);
                await PassAsync(FrameSeconds);
                await CatchUpAsync();
            }
        });
    }

    /// <summary>Types text as from a keyboard: letters, digits and spaces with their keys, a line break as Enter, a tab as
    /// Tab, and what a keyboard has no key for as the text alone.</summary>
    /// <param name="text">The text.</param>
    /// <returns>A task that completes when it is typed.</returns>
    public Task TypeAsync(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return StepAsync($"type \"{text}\"", async () =>
        {
            TextElementEnumerator characters = StringInfo.GetTextElementEnumerator(text.ReplaceLineEndings("\n"));
            while (characters.MoveNext())
            {
                await TypeCharacterAsync(characters.GetTextElement());
            }
        });
    }

    /// <summary>Presses and releases a key. As on a keyboard, a letter, digit or space also types itself unless Ctrl, Alt or
    /// Meta is held.</summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">Modifier keys held with it.</param>
    /// <param name="holdSeconds">How long to hold it. A key held longer than half a second repeats.</param>
    /// <returns>A task that completes when it is released.</returns>
    public Task PressKeyAsync(UiKey key, UiModifiers modifiers = UiModifiers.None, double holdSeconds = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(holdSeconds);
        return StepAsync($"press {(modifiers == UiModifiers.None ? "" : $"{modifiers}+")}{key}", async () =>
        {
            await KeyAsync(key, down: true, repeat: false, modifiers);
            double held = Math.Min(holdSeconds, 0.5);
            await PassAsync(held);
            for (; held < holdSeconds; held += 1 / 30d)
            {
                await KeyAsync(key, down: true, repeat: true, modifiers);
                await PassAsync(1 / 30d);
            }

            await KeyAsync(key, down: false, repeat: false, modifiers);
        });
    }

    /// <summary>Taps or clicks a point, whatever is there. To tap an element, use <see cref="UiElement.TapAsync"/>, which
    /// checks that it can be reached.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when it is done.</returns>
    public Task TapAtAsync(float x, float y, UiPointerKind kind = UiPointerKind.Mouse,
        UiPointerButton button = UiPointerButton.Primary, UiModifiers modifiers = UiModifiers.None) =>
        StepAsync($"tap {Point(x, y)}", () => TapPointAsync(x, y, kind, button, modifiers, again: false));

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
        StepAsync($"drag {Point(fromX, fromY)} to {Point(toX, toY)}",
            () => DragPointsAsync(fromX, fromY, toX, toY, kind, seconds, button));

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
        return StepAsync($"pinch {Point(x, y)} by {scale:0.###}", async () =>
        {
            // Both fingers must land on the app. After that they are captured, and may leave it.
            float room = Math.Max(2, Math.Min(x, Frame.Viewport.Width - x) * 1.8f);
            float start = Math.Min(scale < 1 ? 80 / scale : 80, room);
            const int First = 101, Second = 102, Moves = 15;
            await FingerAsync(PointerAction.Down, x - start / 2, First);
            await FingerAsync(PointerAction.Down, x + start / 2, Second);
            for (int move = 1; move <= Moves; move++)
            {
                float half = start * (1 + (scale - 1) * move / Moves) / 2;
                await PassAsync(FrameSeconds);
                await FingerAsync(PointerAction.Move, x - half, First);
                await FingerAsync(PointerAction.Move, x + half, Second);
            }

            float end = start * scale / 2;
            await FingerAsync(PointerAction.Up, x - end, First);
            await FingerAsync(PointerAction.Up, x + end, Second);

            Task FingerAsync(PointerAction action, float at, int finger) =>
                PointerAsync(new PointerStep(action, at, y, UiPointerKind.Touch, finger));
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
    public Task WheelAtAsync(float x, float y, int delta, bool horizontal = false, UiModifiers modifiers = UiModifiers.None) =>
        StepAsync($"wheel {delta} at {Point(x, y)}", () => WheelAsync(x, y, delta, horizontal, modifiers));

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
        UiPointerButton button = UiPointerButton.Primary, UiModifiers modifiers = UiModifiers.None) =>
        StepAsync($"{kind} {pointerId} down at {Point(x, y)}",
            () => PointerAsync(new PointerStep(PointerAction.Down, x, y, kind, pointerId, button, modifiers)));

    /// <summary>Moves a pointer in one go. With no button down a mouse hovers.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerMoveAsync(float x, float y, UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1,
        UiModifiers modifiers = UiModifiers.None) =>
        StepAsync($"{kind} {pointerId} to {Point(x, y)}",
            () => PointerAsync(new PointerStep(PointerAction.Move, x, y, kind, pointerId, UiPointerButton.Primary, modifiers)));

    /// <summary>Lifts a pointer.</summary>
    /// <param name="x">The horizontal position in logical units (DIPs).</param>
    /// <param name="y">The vertical position in logical units (DIPs).</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerUpAsync(float x, float y, UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1,
        UiPointerButton button = UiPointerButton.Primary, UiModifiers modifiers = UiModifiers.None) =>
        StepAsync($"{kind} {pointerId} up at {Point(x, y)}",
            () => PointerAsync(new PointerStep(PointerAction.Up, x, y, kind, pointerId, button, modifiers)));

    /// <summary>Takes a finger or pen away without a release, as the system does when it claims the gesture.</summary>
    /// <param name="kind">Finger or pen.</param>
    /// <param name="pointerId">Which pointer.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    public Task PointerCancelAsync(UiPointerKind kind = UiPointerKind.Touch, int pointerId = 1) =>
        StepAsync($"{kind} {pointerId} cancelled",
            () => PointerAsync(new PointerStep(PointerAction.Cancel, -1, -1, kind, pointerId)));

    /// <summary>Changes the app's size, as resizing the window or turning a phone does.</summary>
    /// <param name="width">The new width in logical units (DIPs).</param>
    /// <param name="height">The new height in logical units (DIPs).</param>
    /// <returns>A task that completes when the app has drawn at the new size.</returns>
    public Task ResizeAsync(float width, float height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        return StepAsync($"resize to {width:0.#}x{height:0.#}", () => SetSizeAsync(width, height));
    }

    /// <summary>Changes the system's light or dark choice, as the app sees it.</summary>
    /// <param name="scheme">The new choice.</param>
    /// <returns>A task that completes when the app has drawn with it.</returns>
    public Task SetColorSchemeAsync(UiColorScheme scheme) =>
        StepAsync($"{scheme} colour scheme", () => ChangeColorSchemeAsync(scheme));

    /// <summary>The elements on screen that have an id, text or an action, one a line and indented under each other, as
    /// <c>id [action] "text" role "name" (states) x,y widthxheight</c>. The role part is there for
    /// an editor and where the app gives one.</summary>
    /// <returns>The tree as text.</returns>
    public string Tree() => UiTree.Write(Frame);

    /// <summary>Lists content that doesn't fit where it was laid out, before the app moves anything for show. See
    /// <see cref="ElementFrame.FindOverflow"/>.</summary>
    /// <returns>The findings; empty when everything fits.</returns>
    public async Task<IReadOnlyList<LayoutOverflow>> FindOverflowAsync() => (await ArrangedAsync()).FindOverflow();

    /// <summary>Fails when content doesn't fit where it was laid out; see <see cref="FindOverflowAsync"/>.</summary>
    /// <returns>A task that completes when everything fits.</returns>
    /// <exception cref="UiTestException">Something overflows. The message lists it.</exception>
    public async Task AssertNoOverflowAsync()
    {
        IReadOnlyList<LayoutOverflow> findings = await FindOverflowAsync();
        if (findings.Count > 0)
        {
            throw Failure(string.Join('\n', findings.Select(Describe).Prepend("Content doesn't fit.")));
        }

    }

    internal static string Describe(LayoutOverflow finding) => string.Create(CultureInfo.InvariantCulture,
        $"{string.Join(", ", finding.Elements.Select(element => UiTree.Name(element.Path)))} " +
        $"{(finding.Grade == LayoutOverflowGrade.Warning ? "is cut off by" : "goes past")} " +
        $"{(finding.Container is { } container ? UiTree.Name(container.Path) : "the viewport")} " +
        $"by {finding.Amount:0.##}, {(finding.Axis == LayoutAxis.Horizontal ? "sideways" : "up or down")}.");

    /// <summary>A picture of the app as its host drew it.</summary>
    /// <returns>A PNG.</returns>
    /// <exception cref="NotSupportedException">The app is headless, so nothing is drawn.</exception>
    public async Task<byte[]> PictureAsync() => await TakePictureAsync() ??
        throw new NotSupportedException("A headless app draws nothing. Take pictures of it in a browser or on Windows.");

    /// <summary>
    /// Fails unless the app looks as it does in the picture kept beside the test, in
    /// <c>Pictures/&lt;where it runs&gt;/&lt;name&gt;.png</c>. It waits a moment for a match, so a blinking caret or a late
    /// frame doesn't matter.
    /// </summary>
    /// <remarks>To accept a new or changed picture, run the test with <c>SCRATCHGROUND_UPDATE_PICTURES=1</c> and look at
    /// what changed before committing it. Fonts and edges differ between systems, so make pictures on the machine image
    /// that compares them.</remarks>
    /// <param name="name">The picture's name.</param>
    /// <param name="options">How much may differ; <see cref="PictureOptions.Default"/> when null.</param>
    /// <param name="testFile">The test's file. The compiler fills it in.</param>
    /// <returns>A task that completes when the picture matches.</returns>
    /// <exception cref="UiTestException">It looks different, or there is no picture yet.</exception>
    /// <exception cref="NotSupportedException">The app is headless, so nothing is drawn.</exception>
    public Task AssertPictureAsync(string name, PictureOptions? options = null, [CallerFilePath] string testFile = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return StepAsync($"compare with the picture {name}", async () =>
        {
            string file = Path.Combine(Path.GetDirectoryName(testFile)!, "Pictures", PictureSet, name + ".png");
            options ??= PictureOptions.Default;
            byte[] actual = await PictureAsync();
            if (Environment.GetEnvironmentVariable("SCRATCHGROUND_UPDATE_PICTURES") == "1")
            {
                // One that still matches is left alone, so a commit shows only what changed.
                actual = await StillPictureAsync(actual);
                if (!File.Exists(file) || !PictureDifference.Between(await File.ReadAllBytesAsync(file), actual, options).Matches)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllBytesAsync(file, actual);
                }

                return;
            }

            if (!File.Exists(file))
            {
                throw Failure($"There is no picture {name} for {PictureSet} yet. To keep this one, run the test with " +
                              $"SCRATCHGROUND_UPDATE_PICTURES=1 (it goes in {file}).", picture: new PictureFailure(PictureSet, name, null, actual, null));
            }

            byte[] expected = await File.ReadAllBytesAsync(file);
            var clock = Stopwatch.StartNew();
            PictureDifference difference = PictureDifference.Between(expected, actual, options);
            while (!difference.Matches && clock.Elapsed < TimeSpan.FromSeconds(2))
            {
                await PassAsync(0.1);
                await CatchUpAsync();
                actual = await PictureAsync();
                difference = PictureDifference.Between(expected, actual, options);
            }

            if (!difference.Matches)
            {
                throw Failure($"The app doesn't look like the picture {name}: {difference.Summary}.",
                    picture: new PictureFailure(PictureSet, name, expected, actual, difference.Image));
            }
        });
    }

    // Waits up to two seconds for two pictures in a row to be the same, so a late frame isn't kept.
    private async Task<byte[]> StillPictureAsync(byte[] picture)
    {
        for (int tries = 0; tries < 20; tries++)
        {
            await PassAsync(0.1);
            await CatchUpAsync();
            byte[] next = await PictureAsync();
            if (next.AsSpan().SequenceEqual(picture))
            {
                return next;
            }

            picture = next;
        }

        return picture;
    }

    /// <summary>Stops the app.</summary>
    /// <returns>A task that completes when it has stopped.</returns>
    public abstract ValueTask DisposeAsync();

    // What each place an app runs has to supply. Internal, so only ScratchGround's own packages add places.

    /// <summary>Hands the app's host one piece of input. An app that takes all its input this way needs none of the
    /// next six.</summary>
    internal virtual Task InputAsync(AutomatedInput input) => throw new NotSupportedException();

    internal virtual Task PointerAsync(PointerStep step) => InputAsync(step.ToInput());

    internal virtual Task WheelAsync(float x, float y, int delta, bool horizontal, UiModifiers modifiers) =>
        InputAsync(new AutomatedInput(AutomatedInputKind.Wheel) { X = x, Y = y, WheelDelta = delta, IsHorizontal = horizontal }
            .Holding(modifiers));

    internal virtual Task KeyAsync(UiKey key, bool down, bool repeat, UiModifiers modifiers) =>
        InputAsync(new AutomatedInput(down ? AutomatedInputKind.KeyDown : AutomatedInputKind.KeyUp) { Key = key, IsRepeat = repeat }
            .Holding(modifiers));

    internal virtual async Task TypeCharacterAsync(string character)
    {
        (UiKey? key, bool shift) = KeyFor(character);
        if (key is null)
        {
            await InputAsync(new AutomatedInput(AutomatedInputKind.Text) { Text = character });
            return;
        }

        UiModifiers modifiers = shift ? UiModifiers.Shift : UiModifiers.None;
        await KeyAsync(key.Value, down: true, repeat: false, modifiers);
        await KeyAsync(key.Value, down: false, repeat: false, modifiers);
    }

    internal virtual Task SetSizeAsync(float width, float height) =>
        InputAsync(new AutomatedInput(AutomatedInputKind.Resize) { X = width, Y = height });

    internal virtual Task ChangeColorSchemeAsync(UiColorScheme scheme) =>
        InputAsync(new AutomatedInput(AutomatedInputKind.ColorScheme) { ColorScheme = scheme });

    /// <summary>Lets time pass.</summary>
    internal abstract Task PassAsync(double seconds);

    /// <summary>Waits until the app has drawn what the last input changed, and reads the frame. Throws if the app
    /// has stopped.</summary>
    internal abstract Task CatchUpAsync();

    internal abstract Task<ElementFrame> ArrangedAsync();

    /// <summary>A PNG of the app, or null where nothing is drawn.</summary>
    internal abstract Task<byte[]?> TakePictureAsync();

    /// <summary>The folder its pictures are kept in, such as <c>chromium-linux</c>.</summary>
    internal abstract string PictureSet { get; }

    /// <summary>Does one thing the test asked for, names it for failure messages, and lets the app catch up.</summary>
    internal async Task StepAsync(string name, Func<Task> action)
    {
        var step = new UiStep(name);
        steps.Add(step);
        try
        {
            await action();
            await CatchUpAsync();
            step.Frame = Frame;
            if (UiReports.Folder is not null)
            {
                step.Picture = await TakePictureAsync();
            }
        }
        catch (Exception exception) when (exception is not (UiTestException or NotSupportedException or ArgumentException or ObjectDisposedException))
        {
            throw Failure($"The step failed: {exception.Message}", exception);
        }
    }

    internal async Task TapPointAsync(float x, float y, UiPointerKind kind, UiPointerButton button, UiModifiers modifiers,
        bool again)
    {
        // Two separate taps in a test are two taps, not a double tap, so leave a person's pause between them.
        double since = Now - lastTap;
        if (!again && since <= DoubleTapSeconds)
        {
            await PassAsync(DoubleTapSeconds - since + FrameSeconds);
        }

        if (kind != UiPointerKind.Touch)
        {
            await PointerAsync(new PointerStep(PointerAction.Move, x, y, kind, 1, button, modifiers));
        }

        await PointerAsync(new PointerStep(PointerAction.Down, x, y, kind, 1, button, modifiers));
        await PassAsync(0.05);
        await PointerAsync(new PointerStep(PointerAction.Up, x, y, kind, 1, button, modifiers));
        lastTap = Now;
    }

    internal async Task DragPointsAsync(float fromX, float fromY, float toX, float toY, UiPointerKind kind, double seconds,
        UiPointerButton button)
    {
        if (kind != UiPointerKind.Touch)
        {
            await PointerAsync(new PointerStep(PointerAction.Move, fromX, fromY, kind, 1, button));
        }

        await PointerAsync(new PointerStep(PointerAction.Down, fromX, fromY, kind, 1, button));
        int moves = Math.Max(2, (int)Math.Round(seconds / FrameSeconds));
        for (int move = 1; move <= moves; move++)
        {
            await PassAsync(seconds / moves);
            await PointerAsync(new PointerStep(PointerAction.Move, fromX + (toX - fromX) * move / moves,
                fromY + (toY - fromY) * move / moves, kind, 1, button));
        }

        await PointerAsync(new PointerStep(PointerAction.Up, toX, toY, kind, 1, button));
    }

    /// <summary>The frame if there is one yet.</summary>
    internal virtual ElementFrame? FrameOrNull => Frame;

    /// <summary>A failure with the last steps and the elements on screen, and a report when one is wanted.</summary>
    internal UiTestException Failure(string message, Exception? inner = null, PictureFailure? picture = null)
    {
        const int Shown = 12;
        var text = new StringBuilder(message).Append("\n\nSteps:\n");
        if (steps.Count > Shown)
        {
            text.Append("  (").Append(steps.Count - Shown).Append(" earlier)\n");
        }

        foreach (UiStep step in steps.TakeLast(Shown))
        {
            text.Append("  ").Append(step.Name).Append('\n');
        }

        ElementFrame? frame = FrameOrNull;
        if (frame is not null)
        {
            text.Append("\nOn screen:\n").Append(UiTree.Write(frame));
        }

        if (UiReports.Write(message, steps, frame, picture) is { } report)
        {
            text.Append("\n\nReport: ").Append(report);
        }

        return new UiTestException(message, text.ToString(), inner);
    }

    /// <summary>The key a character is on, where every keyboard with Latin letters agrees.</summary>
    internal static (UiKey? Key, bool Shift) KeyFor(string character) => character switch
    {
        "\n" => (UiKey.Enter, false),
        "\t" => (UiKey.Tab, false),
        " " => (UiKey.Space, false),
        [>= 'a' and <= 'z'] => (UiKey.A + (character[0] - 'a'), false),
        [>= 'A' and <= 'Z'] => (UiKey.A + (character[0] - 'A'), true),
        [>= '0' and <= '9'] => (UiKey.D0 + (character[0] - '0'), false),
        _ => (null, false)
    };

    internal static string Point(float x, float y) => string.Create(CultureInfo.InvariantCulture, $"{x:0.#},{y:0.#}");
}

/// <summary>Modifier keys held during input.</summary>
[Flags]
public enum UiModifiers
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Shift.</summary>
    Shift = 1,

    /// <summary>Ctrl.</summary>
    Control = 2,

    /// <summary>Alt, or Option on a Mac keyboard.</summary>
    Alt = 4,

    /// <summary>The Windows key, or Command on a Mac keyboard.</summary>
    Meta = 8
}

internal enum PointerAction
{
    Move,
    Down,
    Up,
    Cancel
}

internal readonly record struct PointerStep(PointerAction Action, float X, float Y, UiPointerKind Kind, int Id,
    UiPointerButton Button = UiPointerButton.Primary, UiModifiers Modifiers = UiModifiers.None)
{
    internal AutomatedInput ToInput() => new AutomatedInput(Action switch
    {
        PointerAction.Down => AutomatedInputKind.PointerDown,
        PointerAction.Up => AutomatedInputKind.PointerUp,
        PointerAction.Cancel => AutomatedInputKind.PointerCancel,
        _ => AutomatedInputKind.PointerMove
    }) { X = X, Y = Y, Pointer = Kind, PointerId = Id, Button = Button }.Holding(Modifiers);
}

internal static class AutomatedInputModifiers
{
    internal static AutomatedInput Holding(this AutomatedInput input, UiModifiers modifiers) => input with
    {
        Shift = modifiers.HasFlag(UiModifiers.Shift),
        Control = modifiers.HasFlag(UiModifiers.Control),
        Alt = modifiers.HasFlag(UiModifiers.Alt),
        Meta = modifiers.HasFlag(UiModifiers.Meta)
    };
}

/// <summary>One step of a test, for its report.</summary>
internal sealed class UiStep(string name)
{
    internal string Name { get; } = name;
    internal ElementFrame? Frame { get; set; }
    internal byte[]? Picture { get; set; }
}
