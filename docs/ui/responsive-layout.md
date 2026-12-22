# Responsive layout

This page is about screens that change size: a window made narrow or short, or a canvas on a phone held upright. It
explains why layouts get cut off when the space shrinks, how to find what doesn't fit, and the rules that keep a
scene fitting today. Read [describing UI](describing-ui.md) first for sizes, clipping and scrolling.

## Why content gets cut off

Every element has a minimum size, and layout never makes a Grow element smaller than its minimum:

- A `Fixed` size is its own minimum.
- A container's minimum is its children's minimums added up along its direction, the largest of them across it, plus
  its padding and gaps.
- A label's width has no minimum: it shrinks to an ellipsis, or wraps when `Wrap` is set.
- A container that clips an axis takes none of its children's minimums on that axis.

So minimums travel upwards. One row of Fixed children, with its gaps and padding, sets a floor for **every** ancestor.
When the window is narrower than that floor, the whole page is laid out wider than the window and cut off at its edge,
not just the row that didn't fit. Heights work the same way, and nothing scrolls unless you make it.

For example, a page with padding 28 holding a row of a `Fixed(96)` image, a gap of 16 and a `Fixed(220)` panel can't be
narrower than 388. On a 320-wide phone the page is laid out 388 wide, and everything in it, wrapped text included, is cut
off on the right.

## Finding what doesn't fit

`ElementFrame.FindOverflow()` lists the content that doesn't fit its container in an arranged frame, per container and
axis. A root element is checked against the viewport.

```csharp
using var layout = new UiLayout(measurer);
ElementFrame frame = layout.Arrange(roots, 390, 844);
foreach (LayoutOverflow finding in frame.FindOverflow())
{
    Console.WriteLine($"{finding.Grade}: {finding.Elements[0].Path} is {finding.Amount} past " +
                      $"{finding.Container?.Path ?? "the viewport"} ({finding.Axis})");
}
```

Each finding is graded by what its container does on that axis:

| Container on that axis | Grade | Meaning |
| --- | --- | --- |
| Doesn't clip | `Overflow` | The content is drawn past the container's edge |
| Clips, and doesn't scroll | `Warning` | The content is cut off. An area that doesn't scroll is assumed not to be meant to overflow |
| Clips and scrolls | not reported | The content is reached by scrolling |

An axis scrolls when its clip says so: `ScrollArea.Clip()` sets `ElementClip.ScrollsY`, and a clip you build yourself
with an offset sets `ScrollsX` or `ScrollsY` itself. The flags change no layout or drawing.

Floating elements are checked against the viewport only. A label shrunk to an ellipsis isn't reported, because the label
got smaller and nothing overflowed. Run the finder on the arranged frame, not the presented one: a presentation may move
elements out on purpose.

`FindOverflow` is a check for tests and tools, not a build rule: whether something fits depends on the viewport and on
measured text, which only exist once layout has run. The Designer's **Sizes** panel runs it on the artboard (see
[the Designer](../designer.md#sizes-and-overflow)).

### In your app's tests

Layout needs no window, so a test can lay a scene out at the sizes you care about on any OS and fail when something
doesn't fit. Write the scene's description as a static method over your app's state, call it from your window's or
canvas's `Describe`, and call it from the test too:

```csharp
// In the app
public static class LibraryScene
{
    public static void Describe(UiBuilder ui, LibraryState state) { /* ... */ }
}

// In the window or canvas
protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => LibraryScene.Describe(ui, state);

// In a test
[Theory]
[InlineData(320, 640)]
[InlineData(1280, 800)]
public void LibraryFits(float width, float height)
{
    UiBuilder ui = new();
    LibraryScene.Describe(ui, new LibraryState());
    using var layout = new UiLayout(new ApproximateMeasurer());
    Assert.Empty(layout.Arrange(ui.Complete(), width, height).FindOverflow());
}
```

The measurer decides text widths, so use one that wraps by width (the test project's `ApproximateTextMeasurer` is an
example) and check that things fit rather than exact pixels. `ScratchGround.Web.Scenes` is written this way: `DemoScene`
describes the browser demo from `DemoState`, and `DemoSceneResponsiveTests` checks it at five sizes.

## Rules that keep a scene fitting

- **Let the page scroll.** Make the outermost column a vertical `ScrollArea` viewport, so a short screen scrolls instead
  of cutting off the bottom. Use `Clip(horizontal: false)` on it, so a page that is too wide shows up as overflow rather
  than being hidden.
- **Use `Fixed` only for things that have one size,** like icons and swatches. Give panels and content `Grow` or
  `Fit`, so they can shrink.
- **Keep padding and gaps small where space is tight.** They are part of every minimum above them.
- **Give sizes limits.** `ElementSize.Grow with { Min = 280, Max = 640 }` keeps a panel readable on a phone and stops
  it stretching across a desktop; `ElementSize.Percent(0.5f)` takes half the room whatever the screen.
- **Let a row give way.** `Shrink = true` on a Fit or Grow child lets it go below its content (clip or ellipsize what's
  inside), and wrapped text in a row takes the width the row leaves it.
- **Change the arrangement when there isn't room.** `Describe` runs again on every resize, so read the size and
  choose: a row side by side when it fits, a column when it doesn't. The browser host gives `Host.Width` and
  `Host.Height` in logical units; the Windows host gives `Host.Bounds` in pixels and `Host.Dpi`. Keep ids the same in
  both arrangements, and state such as editors and scroll offsets carries over.
- **Clip a row only if it really scrolls.** Clipping stops a row's floor travelling up, but the cut-off content is then
  a warning unless the row scrolls and says so with `ScrollsX`.

The browser demo uses all of these: its page scrolls, its padding is 20, and its art row stacks into a column when the
page is narrower than the image and the shapes side by side.

| 320 × 640 | 320 × 640, scrolled | 844 × 390 |
| --- | --- | --- |
| ![320 by 640](../research/responsive/after-320x640.png) | ![320 by 640 scrolled](../research/responsive/after-320x640-scrolled.png) | ![844 by 390](../research/responsive/after-844x390.png) |

## What's coming

Since 0.3.0 layout has minimum and maximum sizes, percentages, `Shrink`, child alignment, padding per side and aspect
ratio, and wrapped text works under any ancestor (see [Describing UI](describing-ui.md#layout)). A host frame also skips
drawing what can't show: commands wholly outside the window or their clip are dropped from the presented frame, and
line breaking lives in the core library, so wrapped text can break at the same places on Windows and in the browser
(see [Text and editing](text-and-editing.md#where-rows-break)). Next come a viewport in `Describe` shared by every
host, opt-in size classes, and touch scrolling. See [the research note](../research/responsive-layout.md) for the plan.
