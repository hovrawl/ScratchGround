# Animation and presentation

This page covers how to animate: the host's animation loop, the transition and easing types, moving elements with
`ElementPresentation`, and animating the whole window surface with DirectComposition. The Dock example app
(`Fixtures/ScratchGround.Dock`, mainly `DockMotion.cs` and `DockVisibility.cs`) uses all of it.

The library gives you the maths and the frame clock. What moves, when, and for how long is your app's choice.

## The idea: a resting layout and a presented frame

Layout always produces the **resting** frame: where everything would be with no animation. To animate, you return
a **presented** frame from `PresentFrame` with some elements moved or resized. Drawing and hit-testing both use the
presented frame, so clicks land on what the user sees. Your descriptions never contain in-between positions.

You can also animate by describing different values each frame (a colour, a Fixed width). That works too, but it
lays out again every frame and moves neighbours with it, which is often what you want for a size change and not
for a slide.

## The animation loop

The host only redraws when something asks. To animate, tell it you need frames:

```csharp
private readonly ScalarTransition panelOpen = new(0f, 0.25, Easing.OutCubic);
private double lastTimeSeconds;

protected override bool HasActiveAnimations() => panelOpen.IsRunning;

protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
{
    lastTimeSeconds = elapsedSeconds;
    panelOpen.Advance(elapsedSeconds);
}

// In Describe, use panelOpen.Value, for example to size the panel or pick its colour.

protected override void OnActivate(ArrangedElement element)
{
    if (element.Options.Interaction?.Action == "toggle-panel")
    {
        panelOpen.Retarget(panelOpen.Target > 0 ? 0f : 1f, lastTimeSeconds);
    }
}

protected override bool OnInput(WindowsUiInputEvent input)
{
    lastTimeSeconds = input.TimeSeconds; // same clock as AdvanceAnimations
    return false;
}
```

- While `HasActiveAnimations()` returns true, the host calls `AdvanceAnimations` and redraws once per compositor
  frame (paced by the DWM compositor clock, or a 16 ms timer when that isn't available). It checks again after
  every input, hotkey and animation frame.
- Return false as soon as everything settles, so the window stops redrawing and uses no CPU.
- `elapsedSeconds` is the time since `Run` started. `deltaSeconds` is the time since the previous animation frame;
  after an idle period it starts again from when animation resumed, so idle time is not counted.
- `WindowsUiInputEvent.TimeSeconds` and the `nowSeconds` passed to hotkey and surface hooks are on the same clock.
  The Dock keeps the latest one in a `lastTimeSeconds` field and uses it when an activation starts an animation.

## ScalarTransition

A `ScalarTransition` animates one number. Keep one per animated value, across frames.

| Member | Use |
| --- | --- |
| `new ScalarTransition(initialValue, durationSeconds, easing)` | Starts at rest on `initialValue`. |
| `Retarget(target, nowSeconds)` | Heads for a new value from wherever it is now, with no jump. Retargeting to the current target does nothing. |
| `Advance(nowSeconds)` | Samples the value; returns true while it is still running. |
| `Snap(value)` | Jumps straight to a value (use it when animations are turned off). |
| `Value`, `Target`, `IsRunning` | The current value, the destination and whether it is moving. |

> **Warning:** Times must not go backwards while a transition runs: `Advance` or `Retarget` with an earlier time
> than the last sample throws `ArgumentOutOfRangeException`. Use the host's clock everywhere (`elapsedSeconds`,
> `input.TimeSeconds`), never your own `Stopwatch` mixed with it. Values and times must be finite.

## BoundsTransition

`BoundsTransition` animates a `DrawRect` (x, y, width and height share one duration and easing). It has the same
`Retarget`, `Advance`, `Snap`, `Value`, `Target` and `IsRunning` members. `Value` never has a negative width or
height. Pair it with `ElementPresentation.MapSubtreeToBounds` to move an element smoothly to where layout puts it.

## Easing and keyframe curves

An easing is any `Func<float, float>` that maps progress from 0 to 1 onto eased progress. `Easing` has
`OutCubic` (a good default for arriving), `InCubic` (for leaving), `OutBack` (overshoots, then settles),
`OutBounce`, and the helpers `Clamp01` and `Lerp`.

`ScalarKeyframeCurve` is a stateless curve through several values, each segment with its own easing. Sample it
with progress you compute, for example a transition's value. The Dock's selection "pop" dips to 95% and
overshoots to 102% before settling:

```csharp
private readonly ScalarKeyframeCurve selectionCurve = new(1,
[
    new ScalarKeyframe(0.5f, 0.95f, Easing.OutCubic),
    new ScalarKeyframe(0.75f, 1.02f, Easing.OutCubic),
    new ScalarKeyframe(1, 1, Easing.OutCubic)
]);

float scale = selectionCurve.Evaluate(selection.Value); // selection is a ScalarTransition from 0 to 1
```

Keyframe progress must increase, sit above 0 and end at exactly 1, or the constructor throws.

## Moving elements with ElementPresentation

`ElementPresentation` returns moved copies of a frame. It moves both the elements and their drawing commands, so
hit-testing follows what is drawn.

- `TranslateSubtree(frame, elementPath, offsetX, offsetY)` moves an element and all its descendants.
- `MapSubtreeToBounds(frame, elementPath, targetBounds)` moves and scales an element and its descendants so the
  element lands exactly on `targetBounds`. Corner radii and line widths scale too; **text keeps its font size**, so
  scaling down can cut it off.

Both take the element's `ArrangedElement.Path`. This is the Dock's reflow, cut down to one element: when a tile's
resting bounds change, a `BoundsTransition` carries it from the old place to the new one.

```csharp
private static readonly ElementAddress Tile = ElementAddress.Root("dock").Child("tiles").Child("notes");
private BoundsTransition? reflow;
private double lastTimeSeconds; // updated from input and AdvanceAnimations, as above
private DrawRect? lastResting;

protected override ElementFrame PresentFrame(ElementFrame arranged)
{
    if (arranged.FindElement(Tile) is not { } tile)
    {
        return arranged;
    }

    if (lastResting is { } previous && previous != tile.Bounds && previous.Width > 0 && previous.Height > 0)
    {
        DrawRect start = reflow?.Value ?? previous;
        reflow = new BoundsTransition(start, 0.3, Easing.OutCubic);
        reflow.Retarget(tile.Bounds, lastTimeSeconds);
    }

    lastResting = tile.Bounds;
    return reflow is { IsRunning: true }
        ? ElementPresentation.MapSubtreeToBounds(arranged, tile.Path, reflow.Value)
        : arranged;
}

protected override bool HasActiveAnimations() => reflow?.IsRunning == true;

protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
{
    lastTimeSeconds = elapsedSeconds;
    reflow?.Advance(elapsedSeconds);
}
```

`ElementPresentation` and `FramePresentation` move an element's transform with it: the point it turns around
follows the element, and the turn itself stays the same. To animate a rotation or a skew, describe the element's
`Transform` from a `ScalarTransition`'s value each frame (see [describing UI](describing-ui.md#transforms)).

To animate an element leaving, keep describing it until its exit animation ends, and present it shrinking or
fading away; the Dock's `DockMotion.IsVisible` and `TrimRemovedItems` do this.

## Batching transforms and custom drawing with FramePresentation

When animating more than one subtree (for example a reflowing grid or dock) or combining transforms with custom
drawing commands, avoid calling `ElementPresentation.TranslateSubtree` or `MapSubtreeToBounds` in a loop (flagged by
`SGUI008`), because each call allocates a copy of the whole frame. Instead, keep a reusable `FramePresentation` field
on your window or scene (or build a `SubtreeTransform` span for `ElementPresentation.Apply`):

```csharp
private readonly FramePresentation presentation = new();

protected override ElementFrame PresentFrame(ElementFrame arranged)
{
    presentation.Begin(arranged);
    foreach (var (path, bounds) in animatedTiles)
    {
        presentation.MapSubtreeToBounds(path, bounds);
    }

    // Optional custom drawing commands merged in one pass with aligned CommandSources:
    // - DrawBeforeElement(path, cmd): behind an element (e.g. a card drop shadow)
    // - DrawAfterElement(path, cmd): over an element and its subtree (e.g. selection badge or vector art)
    // - DrawInFlow(path, cmd): in normal flow order, underneath floating menus and tooltips
    // - DrawOnTop(path, cmd): after all commands, including floating overlays
    return presentation.Build();
}
```

When nothing is queued, `Build()` returns `arranged` unchanged without allocating. `Fixtures/ScratchGround.Dock/DockMotion.cs`
uses `FramePresentation` to batch tile reflow, add/remove collapse, and press/selection scaling in a single pass.

> **Warning:** `ElementPresentation` needs a frame whose `CommandSources` line up with its `Commands`, as layout
> makes them. `FramePresentation` keeps them aligned automatically; if you append commands manually in `PresentFrame`,
> add matching `DrawCommandSource` entries too, or apply `ElementPresentation` first and add commands last; otherwise it
> throws `InvalidOperationException`. A path that isn't in the frame throws `ArgumentException`, and `MapSubtreeToBounds`
> throws for an element with zero width or
> height, so check that the element is there and has a size.

## Animating the whole window surface

Surface animations move, scale and fade the whole window as one image on the DirectComposition compositor. They
run without redrawing or re-laying out, so they stay smooth even while the UI thread is busy. The Dock uses them to
summon and dismiss its window with a global hotkey (`DockVisibility.cs`).

Turn them on with four overrides:

| Override | Purpose |
| --- | --- |
| `HasSurfacePresentation => true` | Enables the other three. Read once when `Run` starts. |
| `PresentSurface()` | The surface at rest: a `WindowsUiSurfacePresentation`. Read after every input, hotkey and frame. |
| `RequestSurfaceAnimation(nowSeconds)` | Return a `WindowsUiSurfaceAnimation` to start one, or null. Return each animation once. |
| `CompleteSurfaceAnimation(nowSeconds)` | The animation finished; settle your state so `PresentSurface` returns its end. |

A `WindowsUiSurfacePresentation(offsetXDips, offsetYDips, scale, opacity, isVisible, acceptsInput)` describes the
surface: offsets in logical units, scale about the centre (there is also an overload with separate `scaleX` and
`scaleY`), opacity from 0 to 1, whether the window is shown, and whether it takes input.
`WindowsUiSurfacePresentation.VisibleRest` is the normal state.

A `WindowsUiSurfaceAnimation` goes from a start presentation to an end one with five `WindowsUiAnimationTrack`s
(offset X, offset Y, scale X, scale Y, opacity). A track is a list of `WindowsUiAnimationKeyframe(TimeSeconds,
Value)` joined by straight lines; for easing, sample your curve into many keyframes. This fades the window out over
0.2 seconds:

```csharp
private WindowsUiSurfacePresentation rest = WindowsUiSurfacePresentation.VisibleRest;
private WindowsUiSurfaceAnimation? pending;

protected override bool HasSurfacePresentation => true;
protected override WindowsUiSurfacePresentation PresentSurface() => rest;
protected override WindowsUiSurfaceAnimation? RequestSurfaceAnimation(double nowSeconds)
{
    WindowsUiSurfaceAnimation? next = pending;
    pending = null; // hand each animation over once; returning it again restarts it
    return next;
}

protected override void CompleteSurfaceAnimation(double nowSeconds) =>
    rest = new WindowsUiSurfacePresentation(0, 0, 1, 0, isVisible: false, acceptsInput: false);

private void FadeOut(double nowSeconds)
{
    const double duration = 0.2;
    var start = new WindowsUiSurfacePresentation(0, 0, 1, 1, isVisible: true, acceptsInput: false);
    var end = new WindowsUiSurfacePresentation(0, 0, 1, 0, isVisible: false, acceptsInput: false);
    pending = new WindowsUiSurfaceAnimation(nowSeconds, start, end,
        Track(duration, _ => 0), Track(duration, _ => 0),
        Track(duration, _ => 1), Track(duration, _ => 1),
        Track(duration, progress => 1 - Easing.OutCubic(progress)));
}

private static WindowsUiAnimationTrack Track(double duration, Func<float, float> valueAt, int steps = 48)
{
    var keyframes = new WindowsUiAnimationKeyframe[steps + 1];
    for (int i = 0; i <= steps; i++)
    {
        // Use the exact duration for the last time, so every track has the same duration.
        double time = i == steps ? duration : duration * i / steps;
        keyframes[i] = new WindowsUiAnimationKeyframe(time, valueAt((float)i / steps));
    }

    return new WindowsUiAnimationTrack(keyframes);
}
```

Things to know:

- **Input is off while an animation plays**, and also whenever the resting presentation has `acceptsInput: false`.
  Input still hit-tests against the unmoved layout, so keep `acceptsInput` false whenever the surface is away from
  rest.
- **Interrupting:** a new animation replaces one that is playing, and the replaced one gets no
  `CompleteSurfaceAnimation`. Start the new one from `current.Evaluate(nowSeconds)` so it doesn't jump; the Dock's
  `Recover` and `ReturnToHidden` do this.
- **Room to move:** the surface is clipped at the window's edge. Set `presentationPaddingDips` in
  `WindowsUiHostOptions` to give slides and scale-ups room: the host then draws into a second, click-through window
  that is larger by that much on every side. The Dock uses 192.
- If `PresentSurface` changes for a reason other than input (a timer, a background result), call
  `Host.Invalidate()` so it is read again.

> **Warning:** The constructors check their arguments. Every track must have exactly the same duration, and each
> track's first and last values must equal the matching values of the start and end presentations, or
> `WindowsUiSurfaceAnimation` throws `ArgumentException`. Set the first and last keyframes from exact values, as
> above. A track needs at least two keyframes, starting at time 0, with strictly increasing times. A presentation
> with `acceptsInput: true` and `isVisible: false` throws.

## Turning animation off

Animation choreography is yours, so is a setting to reduce it. Keep the same state and call `Snap(target)` instead
of `Retarget`; the Dock's `DockMotion.SetAnimationsEnabled` does this.

See [the Windows host](windows-host.md) for the window options and [pitfalls](pitfalls.md) for what else throws.
