# Describing UI

This page covers `UiBuilder` and every field of `ElementOptions`: how elements size and lay out, what they draw,
how they take input, float, clip and scroll. Read [concepts](concepts.md) first for how descriptions fit into a
frame.

## Building a description

Make a new `UiBuilder` for each description, open elements with `OpenElement(id, options)` inside `using` blocks,
and finish with `Complete()`. Elements opened inside a scope become its children, in order.

```csharp
var ui = new UiBuilder();
using (ui.OpenElement("panel", new ElementOptions
       {
           Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8) { Width = ElementSize.Grow }
       }))
{
    using (ui.OpenElement("title", new ElementOptions { Text = new ElementText("Settings", body, ink) }))
    {
    }
}

IReadOnlyList<ElementDescription> roots = ui.Complete();
```

- Always dispose the scope with `using` (rule SGUI006). An unclosed scope makes `Complete` throw, and scopes closed
  out of order throw `InvalidOperationException`.
- Sibling ids must be unique (rule SGUI004); `OpenElement` throws `ArgumentException` on a duplicate or on an empty
  id. `null` makes an anonymous element.
- A builder is single-use: calling `OpenElement` or `Complete` after `Complete` throws.

## ElementOptions at a glance

Every field is optional and they combine freely, with two limits: an element with `Text` can't have children
(SGUI002), and an element with `Interaction` needs a named id (SGUI003).

| Field | Type | Affects size? | Purpose |
| --- | --- | --- | --- |
| `Layout` | `ElementLayout` | yes | Direction, padding, gap, width and height |
| `Background` | `ElementBackground` | no | Solid fill with rounded corners |
| `Border` | `ElementBorder` | no | Border drawn inside the bounds, over the children |
| `Text` | `ElementText` | yes (Fit) | A label; see [text and editing](text-and-editing.md) |
| `Image` | `ElementImage` | no | A `PixelImage` stretched to the bounds |
| `SharedTexture` | `ElementSharedTexture` | no | A GPU texture from another process |
| `EditableText` | `TextEditorSnapshot` | no | A `TextEditor` field |
| `Interaction` | `ElementInteraction` | no | Makes the element a hit-test target |
| `Semantics` | `ElementSemantics` | no | What the element is and is called; see [roles and names](#roles-and-names) |
| `Cursor` | `UiCursor?` | no | Cursor shown over the element |
| `Floating` | `ElementFloating` | lifts it out of flow | Popups, overlays, tooltips |
| `Clip` | `ElementClip` | lets it shrink | Cuts children off at the bounds; scrolls them |
| `Transform` | `ElementTransform` | no | Rotates, skews, scales or moves it and its children when drawn |
| `PaintAspects` | `IReadOnlyList<IElementPaintAspect>` | no | Your own paint data for a custom renderer |

## Layout

`ElementLayout(Direction, Padding, Gap)` with `Width` and `Height` set in an object initializer:

```csharp
Layout = new ElementLayout(ElementDirection.Row, Padding: 8, Gap: 4)
{
    Width = ElementSize.Grow,
    Height = ElementSize.Fixed(40)
}
```

- **Direction**: `Column` (the default) stacks children top to bottom; `Row` places them left to right.
- **Padding**: space inside all four edges. `Sides = new ElementPadding(Left, Top, Right, Bottom)` sets each side on
  its own and replaces `Padding` (`ElementPadding.All` and `ElementPadding.Symmetric` are shortcuts).
- **Gap**: space between neighbouring children.
- **Width / Height**: an `ElementSize`:
  - `ElementSize.Fit` (the default) wraps the content: children plus gaps and padding, or the measured text.
  - `ElementSize.Grow` takes the room the parent has left. Along the parent's direction, Grow siblings share the
    space the other children don't use; across it, the element fills the parent's content area.
  - `ElementSize.Fixed(value)` is exactly that many logical units.
  - `ElementSize.Percent(fraction)` is a share (0 to 1) of the parent's content area: the parent less its padding
    and, along its direction, the gaps between its children.
- **Limits**: Fit, Grow and Percent take `Min` and `Max` with `with`, 0 meaning none:
  `ElementSize.Grow with { Min = 120, Max = 480 }`. `Shrink = true` lets a Fit or Grow element go below its content,
  down to `Min`, when the parent is short of room (the content keeps its size, so clip or ellipsize it).
- **AlignX / AlignY**: where children sit when they don't fill the element: `ElementAlign.Start` (the default),
  `Center` or `End`. Along the direction the whole run of children moves; across it each child is placed on its own.
- **AspectRatio**: width divided by height to keep, so `2` is twice as wide as tall. The width is settled first and
  the height follows it. 0, the default, keeps none.

> **Warning:** Padding, gap and each of `Sides` must be whole numbers from 0 to 65535 (rules SGUI005 and SGUI012).
> Layout does not round them: `Padding: 7.5f` or a computed value like `scale * 6` throws
> `ArgumentOutOfRangeException`. Round computed values yourself. Fixed sizes, `Min` and `Max` must be finite and 0 or
> more, a `Max` other than 0 not below `Min`, a Percent from 0 to 1 and an aspect ratio finite and 0 or more (rules
> SGUI007 and SGUI012).

To centre something or push it to the end, align the children:

```csharp
using (ui.OpenElement("toolbar", new ElementOptions
       {
           Layout = new ElementLayout(ElementDirection.Row, Padding: 8, Gap: 8)
           {
               Width = ElementSize.Grow,
               AlignY = ElementAlign.Center
           }
       }))
{
    using (ui.OpenElement("title", new ElementOptions
           {
               Layout = new() { Width = ElementSize.Grow },
               Text = new ElementText("Library", body, ink)
           })) { }
    using (ui.OpenElement("close", CloseButtonOptions())) { }
}
```

A Grow child takes the free space, so a title that grows pushes the button to the end; `AlignX = ElementAlign.End`
does the same for a row of Fit children. Alignment places children, not the text inside a label.

## Background and border

`ElementBackground(Color, Radius)` fills the bounds. `ElementBorder(Color, Width, Radius)` draws a border just
inside the bounds, after the children so it sits on top of them. Both are paint-only: a border takes no space, so
add padding at least as wide as the border if children shouldn't sit under it. A border is not cut by the
element's own `Clip`. Border width and radius must be finite and 0 or more (SGUI007). `DrawColor(R, G, B, A)` takes
channels from 0 to 1.

## Text, images and editable text

- `Text = new ElementText(content, style, color)` makes a label. Text elements must be leaves (SGUI002): to put a
  label in a styled box, nest it inside a container. See [text and editing](text-and-editing.md).
- `Image = new ElementImage(pixelImage)` and `SharedTexture = new ElementSharedTexture(frame)` stretch to the
  element's bounds and have no size of their own, so give the element a Fixed or Grow size. A Fit size gives only
  its padding, which usually means nothing shows. See
  [drawing and custom aspects](drawing-and-custom-aspects.md#images).
- `EditableText = editor.Snapshot(caretVisible)` draws a `TextEditor`. It is paint-only too, so give it a Fixed or
  Grow size, and an `Interaction` so pointer events name it.

## Interaction and actions

`Interaction` makes an element a target for hit-testing. Only interactive elements are hit: a click on a label
inside a button reaches the button. When interactive elements overlap, the last one painted (the innermost, or a
floating one) wins.

```csharp
Interaction = new ElementInteraction("open", Radius: 6)            // action name and hit-area radius
Interaction = new ElementInteraction("open", 6, Payload: book.Id)  // with data the app matches on
Interaction = new ElementInteraction(UiAction.For(new OpenBook(book.Id)), radius: 6)
```

`UiAction.For(command)` uses the command's type name as the action and the command as the payload, so the
handler can pattern-match on it:

```csharp
internal sealed record OpenBook(string Id);

protected override void OnActivate(ArrangedElement element)
{
    switch (element.Options.Interaction?.Command)
    {
        case { Payload: OpenBook open }:
            library.Open(open.Id);
            break;
        case { Name: "close" }:
            Host.Close();
            break;
    }
}
```

> **Warning:** An interactive element needs a named id and a non-empty action (rule SGUI003); otherwise layout
> throws `ArgumentException`. The interaction radius must be finite and 0 or more (SGUI007).

Interaction only makes the element a target. Hover, pressed and focus looks are yours: keep the state in the app
(see [concepts](concepts.md#ids-paths-and-addresses)) and describe the element differently. Keyboard activation
(Enter, Space) is not built in.

## Roles and names

`Semantics` says what an element is and what to call it, for tests and assistants. Screen readers don't read it yet. It
changes nothing on screen.

Most elements need none: one with an `Interaction` is a button named by the text in it, one with `EditableText` a text box,
one with `Text` text. Give it where that is wrong or not enough:

```csharp
Semantics = new ElementSemantics(UiRole.Button, "Close window")                                    // a button with only an icon
Semantics = new ElementSemantics(UiRole.Tab, States: active ? UiStates.Selected : UiStates.None)  // named by its label
```

The [Kit's](../kit.md) buttons, pills, menus, palette and dialogs give theirs. A Kit button without a label has no name, so set
its `Name`.

## Cursor

`Cursor = UiCursor.Pointer` shows that cursor while the pointer is over the element. The topmost element under the
pointer that sets a cursor wins; `null` leaves it to whatever lies beneath. Without an `Interaction`, the area is
rounded by the background's radius. `Host.SetCursorOverride(...)` beats every element, for example during a drag
that leaves the element.

## Floating elements

`Floating` lifts an element and its children out of the parent's flow. It takes no space there, is placed with its
`ElementPoint` on the attached box's `ParentPoint` plus the offset, and is painted and hit-tested after everything
else (higher `ZIndex` on top).

```csharp
// A menu under its button: the menu's top-left on the button's bottom-left, 4 units lower.
using (ui.OpenElement("menu", new ElementOptions
       {
           Layout = new ElementLayout(Padding: 6, Gap: 2) { Width = ElementSize.Fixed(200) },
           Background = new ElementBackground(menuColor, 8),
           Floating = new ElementFloating(FloatingAttach.Parent, ElementAnchor.LeftTop, ElementAnchor.LeftBottom,
               OffsetY: 4, ZIndex: 10)
       }))
{
    // menu items
}
```

- `AttachTo: FloatingAttach.Root` places it against the whole viewport instead of its parent.
- While `CapturesPointer` is true (the default), a point inside it never reaches what lies beneath, even where the
  floating element itself is not interactive.
- A floating element is not cut by its ancestors' clips.
- A Grow size on a floating element sizes it to the box it is attached to.

## Clipping and scrolling

`Clip = new ElementClip()` cuts the element's children off at its bounds on both axes. Along a clipped axis the
element may be laid out smaller than its children need, so long content can't push its parents past their room.
Children cut off this way are not hit-tested outside the clip. `OffsetX` and `OffsetY` scroll the children by that
many logical units; an offset on an axis that is not clipped is ignored.

Your app owns the scroll offset. `ScrollModel` holds the arithmetic (offset, range, keep-in-view, thumb size), and
`ScrollArea` adds measuring the content from an arranged frame, and wheel, thumb and touch handling, for one region
that scrolls up and down (or, with `ScrollAxis.Horizontal`, left and right):

```csharp
private readonly ScrollArea results = new(ElementAddress.Root("panel").Child("results"));

// In Describe: the viewport clips and scrolls. Its rows need Fit or Fixed heights; a Grow row leaves nothing to scroll.
using (ui.OpenElement("results", new ElementOptions
       {
           Layout = new ElementLayout(Gap: 4) { Width = ElementSize.Grow, Height = ElementSize.Grow },
           Clip = results.Clip()
       }))
{
    // rows
}

// After layout: keep the offset in range. The content size is read from the frame, so it lags one frame.
protected override ElementFrame PresentFrame(ElementFrame arrangedFrame)
{
    if (results.Measure(arrangedFrame))
    {
        Host.Invalidate(); // the offset moved; draw again with it
    }

    return arrangedFrame;
}

// On a wheel event over the viewport:
protected override bool OnInput(WindowsUiInputEvent input)
{
    if (input.Kind == WindowsUiInputKind.PointerWheel && !input.HorizontalWheel &&
        input.PresentedFrame?.FindElement(results.Viewport)?.Bounds is { } box)
    {
        LogicalPoint p = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);
        if (p.X >= box.X && p.X < box.Right && p.Y >= box.Y && p.Y < box.Bottom)
        {
            return results.Wheel(input.WheelDelta);
        }
    }

    return false;
}
```

`ScrollArea.Clip()` also sets `ElementClip.ScrollsY`, which marks the axis as one that scrolls. It changes no layout
or drawing; it tells `ElementFrame.FindOverflow()` that content past the edge is meant to be scrolled to. A clip you
build yourself with an offset sets `ScrollsX` or `ScrollsY` itself; see [responsive layout](responsive-layout.md).

`ScrollArea` draws no scrollbar. `results.ThumbBounds(frame, width: 6)` says where a thumb goes; draw it yourself,
for example as a floating child of the viewport or as a command added in `PresentFrame`, and drive drags with
`BeginThumbDrag`, `DragThumbTo` and `EndThumbDrag`. `EnsureVisible(frame, element)` scrolls a row into view.
`Wheel(input)` takes a whole wheel event and scrolls only for a wheel in the area's own direction (sideways, or Shift
and the wheel, for a horizontal area), so an event it leaves can go to an outer area.

### Sideways strips

`new ScrollArea(address, ScrollAxis.Horizontal)` scrolls left and right: `Clip()` sets `OffsetX` and `ScrollsX`,
`Measure` reads widths, and `ThumbBounds` puts the thumb along the bottom edge. Give the strip `Width = ElementSize.Grow`
and its items Fit or Fixed widths. Inside a page that scrolls up and down, give the page `Clip(horizontal: false)`: a
page that also clips sideways lets a Grow strip widen to its whole content (as Clay does for scroll containers), and
then the strip has nothing to scroll.

### Touch: drag and fling

On a touch screen (the browser host on a phone or tablet), a finger drags the content and a quick release flings it.
Pass every input event to `HandleTouch` before your own handling, and move flings on from your animation hook:

```csharp
protected override bool OnInput(UiInputEvent input)
{
    // A sideways strip first, then the page: each takes only drags along its own axis.
    if (strip.HandleTouch(input) || page.HandleTouch(input))
    {
        return true; // a drag moved or ended; nothing else should see it
    }

    // ... the app's own handling; a tap still arrives as a press and a release
}

protected override bool HasActiveAnimations() => page.IsFlinging || strip.IsFlinging;

protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
{
    page.Advance(elapsedSeconds);
    strip.Advance(elapsedSeconds);
}
```

A press becomes a drag once the finger moves 10 DIPs, and from then on the host drops the press, so letting go never
clicks the button the drag started on. `HandleTouch` returns false for the press itself, so a tap still focuses an
editor or presses a button. Mouse input is ignored; wheels and thumbs stay as they were. `StopFling()` stops a fling
where it is, for example before the app scrolls the area itself.

> **Warning:** Clip and floating offsets must be finite (SGUI007). A `NaN` offset from a division by zero throws
> during layout.

## Transforms

`Transform` draws an element and everything inside it through a 2D transform, like a CSS `transform`: rotated, skewed,
scaled or moved around an origin in its bounds. It is paint-only: layout places the element as if it had none, its
neighbours don't move, and `ArrangedElement.Bounds` stay the resting bounds. Hit-testing maps the pointer back through
the transform, so a tap lands on what the user sees, and a clip turns with its element.

```csharp
using (ui.OpenElement("card", new ElementOptions
       {
           Layout = new ElementLayout(Padding: 12) { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(168) },
           Background = new ElementBackground(Paper, Radius: 8),
           Interaction = new ElementInteraction("inspect"),
           // Lean 6 degrees, about the bottom middle, and squash to 70% height.
           Transform = ElementTransform.Rotate(-6).Then(ElementTransform.Scale(1, 0.7f)).At(0.5f, 1)
       }))
{
    ui.Text("name", "Ember Sage", Body);
}
```

- `ElementTransform.Rotate(degrees)` (clockwise on screen), `Scale(x, y)`, `Skew(xDegrees, yDegrees)` (as CSS `skew`)
  and `Translate(x, y)` make one step about the centre; `Then` applies the next step after it; `At(originX, originY)`
  moves the origin, as fractions of the width and height (0, 0 is the top-left corner). `new ElementTransform(matrix)`
  takes any `Matrix3x2` (row vectors, as `System.Numerics` and Direct2D use).
- Transforms nest: a child's transform applies inside its parent's.
- Floating children attached to their parent are drawn through their ancestors' transforms, so a menu on a tilted
  card tilts with it. A floating element attached to the viewport (`FloatingAttach.Root`) stays flat.
- `frame.TryMapToLayout(element, x, y, out lx, out ly)` turns a pointer position into the element's layout
  coordinates (for a drag offset or a caret), `frame.MapToFrame(element, point)` goes the other way, and
  `frame.WorldTransform(element)` is the whole matrix.
- Text is drawn through the transform too: turned or squashed, not re-laid out.
- A frame redraws the whole surface when something inside a transform changes, instead of only the area that
  changed, so keep transforms to the parts that need them.

> **Warning:** Angles, factors, distances and origins must be finite (SGUI007); `ElementTransform` throws
> `ArgumentOutOfRangeException` when made from a `NaN` or infinity. A scale of 0 flattens the element: it draws
> nothing and can't be hit.

## Paint aspects

`PaintAspects` carries your own immutable paint data, for example a progress ring's value. The default renderer
ignores it; a subclass of `ElementAspectRenderer` draws it, passed to the host as the options' `AspectRenderer` or to a
`UiLayout` you create.
See [drawing and custom aspects](drawing-and-custom-aspects.md).

## Composing with helper methods

There are no widget classes. Write plain methods that open elements, and call them as often as you like; ids only
need to be unique among siblings, so the same helper can be used in every row:

```csharp
private static void Button(UiBuilder ui, string id, string label, UiAction action, bool hovered)
{
    using (ui.OpenElement(id, new ElementOptions
           {
               Layout = new ElementLayout(Padding: 8),
               Background = new ElementBackground(hovered ? Accent : Surface, 6),
               Interaction = new ElementInteraction(action, radius: 6),
               Cursor = UiCursor.Pointer
           }))
    {
        using (ui.OpenElement("label", new ElementOptions { Text = new ElementText(label, Body, Ink) }))
        {
        }
    }
}
```

Give each row of a list its own named id (for example the item's key), not its index, so app state stays with
the right row when the list changes. Then you can find a row after layout, for example to place a popup beside it:
`frame.FindElement(ElementAddress.Root("panel").Child("results").Child(book.Id))?.Bounds` (null when it isn't in the
frame; see [concepts](concepts.md#ids-paths-and-addresses)).

## How many elements a description can hold

There is no limit on elements per description: the layout engine grows as needed. Every element still costs layout
time on each redraw, so for long lists describe only the rows that are visible.

If you want a runaway description caught early, set a limit with `WindowsUiHostOptions.LayoutCapacity` (or the
`UiLayout` constructor): `Compact` (127), `Standard` (511), `Large` (1023) or `ExtraLarge` (2047). Every
element counts, anonymous ones included. The default is `Unlimited`.

```csharp
new WindowsUiHostOptions("Library", bounds) { LayoutCapacity = LayoutCapacity.Standard }
```

> **Warning:** With a limit set, a description with more elements throws `ArgumentException`, which closes the
> window. Nesting deeper than 64 levels always throws.

See [pitfalls](pitfalls.md) for the full list of descriptions that throw.
