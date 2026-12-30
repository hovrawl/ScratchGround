using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>
/// An element to look for in a <see cref="UiApp"/>. It is looked up in the frame on screen each time it is used, so
/// it stays right as the app redraws, and it can be made before the element appears.
/// </summary>
public sealed class UiElement
{
    private readonly UiApp app;
    private readonly UiElement? within;
    private readonly string description;
    private readonly Func<ArrangedElement, bool> matches;
    private readonly int? position;

    internal UiElement(UiApp app, UiElement? within, string description,
        Func<ArrangedElement, bool> matches, int? position = null)
    {
        this.app = app;
        this.within = within;
        this.description = description;
        this.matches = matches;
        this.position = position;
    }

    /// <summary>How many elements on screen match.</summary>
    public int Count => Matches().Count;

    /// <summary>Whether the app has described it, in view or not.</summary>
    public bool Exists => Count > 0;

    /// <summary>Whether any of it shows: it exists and isn't wholly clipped away or off the canvas. Something may still
    /// cover it.</summary>
    public bool IsVisible => Matches() is [{ } only] && UiTree.Visible(app.Frame, only) is not null;

    /// <summary>The element as it is on screen now, with all its options.</summary>
    /// <exception cref="UiTestException">There is none, or more than one.</exception>
    public ArrangedElement Element => Find();

    /// <summary>Where it is, in logical units (DIPs).</summary>
    /// <exception cref="UiTestException">There is none, or more than one.</exception>
    public DrawRect Bounds => Find().Bounds;

    /// <summary>The text it shows: its own label or editor text, and that of everything in it, joined by spaces.</summary>
    /// <exception cref="UiTestException">There is none, or more than one.</exception>
    public string Text
    {
        get
        {
            string path = Find().Path;
            return string.Join(' ', app.Frame.Elements.Where(element => UiTree.IsSelfOrInside(element.Path, path))
                .Select(UiTree.TextOf).Where(text => !string.IsNullOrEmpty(text)));
        }
    }

    /// <summary>Finds an element inside this one by its id.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement Get(string id) => ById(app, this, id);

    /// <summary>Finds an element inside this one by the text it shows.</summary>
    /// <param name="text">The text.</param>
    /// <param name="exact">Whether it must be the whole text.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement GetByText(string text, bool exact = true) => ByText(app, this, text, exact);

    /// <summary>Finds an interactive element inside this one by its action.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement GetByAction(string action) => ByAction(app, this, action);

    /// <summary>Finds an element inside this one by what it is and what it is called.</summary>
    /// <param name="role">What it is.</param>
    /// <param name="name">What it is called; null for any.</param>
    /// <returns>The element, looked up again each time it is used.</returns>
    public UiElement GetByRole(UiRole role, string? name = null) => ByRole(app, this, role, name);

    /// <summary>What it is, what it is called, and its state and value, given by the app or worked out from its text and
    /// action. Null when there is nothing to say of it.</summary>
    /// <exception cref="UiTestException">There is none, or more than one.</exception>
    public ElementSemantics? Semantics => ScratchGround.Semantics.Of(app.Frame, Find());

    /// <summary>One of several that match, in paint order.</summary>
    /// <param name="index">Which, from 0.</param>
    /// <returns>That one, looked up again each time it is used.</returns>
    public UiElement Nth(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        return new UiElement(app, within, $"{description} (number {index})", matches, index);
    }

    /// <summary>Taps or clicks it, at its middle or, if something covers that, another part of it.</summary>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="button">Which button.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    /// <exception cref="UiTestException">It isn't there, is out of view or covered, or neither it nor anything it is
    /// in is interactive.</exception>
    public Task TapAsync(UiPointerKind kind = UiPointerKind.Mouse, UiPointerButton button = UiPointerButton.Primary,
        UiModifiers modifiers = UiModifiers.None) => app.StepAsync($"tap {description}", () =>
    {
        (float x, float y) = Reach();
        return app.TapPointAsync(x, y, kind, button, modifiers, again: false);
    });

    /// <summary>Taps or clicks it twice, a tenth of a second apart.</summary>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    /// <exception cref="UiTestException">It can't be tapped; see <see cref="TapAsync"/>.</exception>
    public Task DoubleTapAsync(UiPointerKind kind = UiPointerKind.Mouse) => app.StepAsync($"double tap {description}", async () =>
    {
        (float x, float y) = Reach();
        await app.TapPointAsync(x, y, kind, UiPointerButton.Primary, UiModifiers.None, again: false);
        await app.PassAsync(0.1);
        await app.TapPointAsync(x, y, kind, UiPointerButton.Primary, UiModifiers.None, again: true);
    });

    /// <summary>Moves the mouse over it.</summary>
    /// <returns>A task that completes when the app has handled it.</returns>
    /// <exception cref="UiTestException">It can't be reached; see <see cref="TapAsync"/>.</exception>
    public Task HoverAsync() => app.StepAsync($"hover {description}", () =>
    {
        (float x, float y) = Reach();
        return app.PointerAsync(new PointerStep(PointerAction.Move, x, y, UiPointerKind.Mouse, 1));
    });

    /// <summary>Drags it by a distance, from its middle, taking a quarter of a second or as long as asked.</summary>
    /// <param name="deltaX">How far right.</param>
    /// <param name="deltaY">How far down.</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="seconds">How long it takes on the app's clock; a quick one can end in a fling.</param>
    /// <param name="button">Which button.</param>
    /// <returns>A task that completes when the pointer is released.</returns>
    /// <exception cref="UiTestException">It isn't there or is out of view, or another element covers it.</exception>
    public Task DragByAsync(float deltaX, float deltaY, UiPointerKind kind = UiPointerKind.Mouse, double seconds = 0.25,
        UiPointerButton button = UiPointerButton.Primary) =>
        app.StepAsync($"drag {description} by {UiApp.Point(deltaX, deltaY)}", () =>
        {
            (float x, float y) = Reach(anywhere: true);
            return app.DragPointsAsync(x, y, x + deltaX, y + deltaY, kind, seconds, button);
        });

    /// <summary>Drags it onto another element's middle.</summary>
    /// <param name="target">Where to drop it.</param>
    /// <param name="kind">Mouse, finger or pen.</param>
    /// <param name="seconds">How long it takes on the app's clock.</param>
    /// <returns>A task that completes when the pointer is released.</returns>
    /// <exception cref="UiTestException">Either isn't there or is out of view, or another element covers this
    /// one.</exception>
    public Task DragToAsync(UiElement target, UiPointerKind kind = UiPointerKind.Mouse, double seconds = 0.25)
    {
        ArgumentNullException.ThrowIfNull(target);
        return app.StepAsync($"drag {description} to {target.description}", () =>
        {
            (float x, float y) = Reach(anywhere: true);
            DrawRect end = target.Seen(target.Find());
            return app.DragPointsAsync(x, y, end.X + end.Width / 2, end.Y + end.Height / 2, kind, seconds, UiPointerButton.Primary);
        });
    }

    /// <summary>Pinches or spreads two fingers about its middle.</summary>
    /// <param name="scale">How much further apart the fingers end: 2 for twice, 0.5 for half.</param>
    /// <returns>A task that completes when both fingers have lifted.</returns>
    /// <exception cref="UiTestException">It isn't there or is out of view.</exception>
    public Task PinchAsync(float scale)
    {
        DrawRect seen = Seen(Find());
        return app.PinchAtAsync(seen.X + seen.Width / 2, seen.Y + seen.Height / 2, scale);
    }

    /// <summary>Turns the wheel over its middle.</summary>
    /// <param name="delta">How far, 120 a notch: positive scrolls up, or right when <paramref name="horizontal"/> is
    /// true.</param>
    /// <param name="horizontal">Whether it scrolls sideways.</param>
    /// <param name="modifiers">Modifier keys held during it.</param>
    /// <returns>A task that completes when the app has handled it.</returns>
    /// <exception cref="UiTestException">It isn't there or is out of view.</exception>
    public Task WheelAsync(int delta, bool horizontal = false, UiModifiers modifiers = UiModifiers.None)
    {
        DrawRect seen = Seen(Find());
        return app.WheelAtAsync(seen.X + seen.Width / 2, seen.Y + seen.Height / 2, delta, horizontal, modifiers);
    }

    /// <summary>Turns the wheel over the areas it is clipped by until its middle is in view, as a person would look for
    /// it. Does nothing when it already is.</summary>
    /// <returns>A task that completes when it is in view.</returns>
    /// <exception cref="UiTestException">It isn't there, or the app didn't scroll to it.</exception>
    public Task ScrollIntoViewAsync() => app.StepAsync($"scroll to {description}", async () =>
    {
        // Near an edge first: over the middle, an inner list or editor may take the wheel for itself.
        float[] across = [0.02f, 0.98f, 0.5f];
        const int Turns = 300;
        for (int turn = 0, place = 0; turn < Turns && place < across.Length; turn++)
        {
            ArrangedElement element = Find();
            float middleX = element.Bounds.X + element.Bounds.Width / 2, middleY = element.Bounds.Y + element.Bounds.Height / 2;

            DrawRect screen = app.Frame.Viewport;
            List<ArrangedElement> clips = element.ClipAncestors.Select(path => app.Frame.FindElement(path)).OfType<ArrangedElement>().ToList();
            bool above = clips.Select(clip => clip.Bounds).Append(screen).Any(area => middleY < area.Y);
            bool below = clips.Select(clip => clip.Bounds).Append(screen).Any(area => middleY >= area.Bottom);
            bool left = clips.Select(clip => clip.Bounds).Append(screen).Any(area => middleX < area.X);
            bool right = clips.Select(clip => clip.Bounds).Append(screen).Any(area => middleX >= area.Right);
            if (!above && !below && !left && !right)
            {
                return;
            }

            // Up and down first, then sideways. Of several areas that scroll that way, the outermost one hiding it goes
            // first, so an inner one is itself in view before it is scrolled.
            bool vertical = above || below;
            List<ArrangedElement> scrollers = clips.Where(clip =>
                clip.Options.Clip is { } options && (vertical ? options.ScrollsY : options.ScrollsX)).ToList();
            DrawRect hides = (scrollers.Find(area => vertical
                    ? middleY < area.Bounds.Y || middleY >= area.Bounds.Bottom
                    : middleX < area.Bounds.X || middleX >= area.Bounds.Right) ?? scrollers.LastOrDefault() ?? clips.LastOrDefault())
                ?.Bounds ?? screen;

            float x = Math.Clamp(hides.X + hides.Width * across[place], 0, screen.Width - 1);
            float y = Math.Clamp(hides.Y + hides.Height / 2, 0, screen.Height - 1);
            await app.WheelAsync(x, y, vertical ? above ? 60 : -60 : left ? -60 : 60, horizontal: !vertical, UiModifiers.None);
            await app.PassAsync(UiApp.FrameSeconds);
            await app.CatchUpAsync();
            if (Find().Bounds == element.Bounds && !app.IsBusy)
            {
                place++;
            }
        }

        throw app.Failure($"Scrolling didn't bring {description} into view.");
    });

    /// <summary>The elements in it, as <see cref="UiApp.Tree"/> lists them.</summary>
    /// <returns>The tree as text.</returns>
    /// <exception cref="UiTestException">There is none, or more than one.</exception>
    public string Tree() => UiTree.Write(app.Frame, Find().Path);

    /// <summary>What it was looked up by.</summary>
    /// <returns>The description.</returns>
    public override string ToString() => description;

    internal static UiElement ById(UiApp app, UiElement? within, string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        return new UiElement(app, within, Describe($"'{id}'", within), element => element.Id == id);
    }

    internal static UiElement ByText(UiApp app, UiElement? within, string text, bool exact)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        return new UiElement(app, within, Describe($"the text \"{text}\"", within), element =>
            UiTree.TextOf(element) is { } shown && (exact ? shown == text : shown.Contains(text, StringComparison.Ordinal)));
    }

    internal static UiElement ByAction(UiApp app, UiElement? within, string action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new UiElement(app, within, Describe($"the action [{action}]", within),
            element => element.Options.Interaction?.Action == action);
    }

    internal static UiElement ByRole(UiApp app, UiElement? within, UiRole role, string? name) =>
        new(app, within, Describe($"the {UiTree.Role(role)}{(name is null ? "" : $" \"{name}\"")}", within),
            element => ScratchGround.Semantics.Of(app.Frame, element) is { } semantics && semantics.Role == role &&
                       (name is null || semantics.Name == name));

    private static string Describe(string what, UiElement? within) =>
        within is null ? what : $"{what} in {within.description}";

    private List<ArrangedElement> Matches()
    {
        string? container = null;
        if (within is not null)
        {
            if (within.Matches() is not [{ } only])
            {
                return [];
            }

            container = only.Path;
        }

        List<ArrangedElement> found = app.Frame.Elements.Where(element =>
            (container is null || (element.Path != container && UiTree.IsSelfOrInside(element.Path, container))) &&
            matches(element)).ToList();
        return position is not { } index ? found : index < found.Count ? [found[index]] : [];
    }

    private ArrangedElement Find()
    {
        // Name the outermost thing that is missing, not what was looked for inside it.
        within?.Find();
        List<ArrangedElement> found = Matches();
        return found switch
        {
            [{ } only] => only,
            [] => throw app.Failure($"There is no element for {description}."),
            _ => throw app.Failure($"{found.Count} elements match {description}: " +
                                   $"{string.Join(", ", found.Take(6).Select(element => UiTree.Name(element.Path)))}" +
                                   $"{(found.Count > 6 ? ", ..." : "")}. Look inside its container, or use Nth.")
        };
    }

    private DrawRect Seen(ArrangedElement element) => UiTree.Visible(app.Frame, element) ??
        throw app.Failure($"{description} is out of view, at {UiApp.Point(element.Bounds.X, element.Bounds.Y)}. " +
                          "Scroll to it first (ScrollIntoViewAsync).");

    /// <summary>A point where a press lands on this element, or on the interactive element it is part of.</summary>
    /// <param name="anywhere">Whether an element that isn't interactive will do, for dragging a surface the app hit tests
    /// itself.</param>
    private (float X, float Y) Reach(bool anywhere = false)
    {
        ArrangedElement element = Find();
        ElementFrame frame = app.Frame;
        DrawRect seen = Seen(element);
        string? target = null;
        for (string? path = element.Path; path is not null && target is null; path = UiTree.Parent(path))
        {
            target = frame.FindElement(path)?.Options.Interaction is null ? null : path;
        }

        if (target is null && !anywhere)
        {
            throw app.Failure($"{description} isn't interactive, and nothing it is in is either. " +
                              "To press the point anyway, use TapAtAsync.");
        }

        // The middle first, then points nearer the edges, for when something small sits over the middle.
        string? cover = null;
        foreach ((float across, float down) in new[]
                 {
                     (0.5f, 0.5f), (0.25f, 0.5f), (0.75f, 0.5f), (0.5f, 0.25f), (0.5f, 0.75f),
                     (0.1f, 0.5f), (0.9f, 0.5f), (0.5f, 0.1f), (0.5f, 0.9f)
                 })
        {
            float x = seen.X + seen.Width * across, y = seen.Y + seen.Height * down;
            string? hit = frame.HitTest(x, y)?.Path;
            if (hit == target)
            {
                return (x, y);
            }

            cover ??= hit is null ? "a layer that takes the pointer" : UiTree.Name(hit);
        }

        throw app.Failure($"{description} can't be reached: {cover} covers it.");
    }
}
