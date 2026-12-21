# How ScratchGround.Ui works

This page explains the path every frame takes, from your app state to pixels and back to input, and which parts
are yours and which are the library's. Read it once before you write your first window; the other pages assume it.

## The frame pipeline

Every frame goes through the same five steps. The library runs them for you inside `WindowsUiWindow`; your code
plugs in at the steps marked "app".

| Step | Who | What happens | Types |
| --- | --- | --- | --- |
| 1. Describe | app | You build the whole UI from your state with a new `UiBuilder` and return `ui.Complete()`. | `UiBuilder`, `ElementOptions`, `ElementDescription` |
| 2. Layout | library | The frame's layout stage (`UiLayout.Arrange` outside a host) builds the layout tree, measures text, sizes and places every element in the layout pass, and paints each element's options into drawing commands. | `ElementFrame`, `ArrangedElement`, `DrawCommand` |
| 3. Present | app (optional) | `PresentFrame` gets the arranged frame and returns the frame to show: unchanged, moved for animation, or with extra commands. | `ElementPresentation`, `ElementFrame` |
| 4. Draw | library | The host draws the presented frame's commands with Direct2D and DirectWrite onto a DirectComposition surface, redrawing only the area that changed. | `WindowsUiHost` |
| 5. Input | library, then app | Input is hit-tested against the presented frame and delivered to `OnInput`; a click on an interactive element also calls `OnActivate`. | `WindowsUiInputEvent`, `ElementFrame.HitTest` |

In code, a window only needs step 1. The rest are optional overrides:

```csharp
internal sealed class CounterWindow : WindowsUiWindow
{
    private int count;

    public CounterWindow(WindowsUiHostOptions options) : base(options)
    {
    }

    // 1. Describe: build the UI into the host's reusable builder, every frame.
    protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        using (ui.OpenElement("add", new ElementOptions
               {
                   Layout = new ElementLayout(Padding: 12),
                   Background = new ElementBackground(new DrawColor(0.2f, 0.4f, 0.8f), 6),
                   Interaction = new ElementInteraction("add", Radius: 6)
               }))
        {
            using (ui.OpenElement("label", new ElementOptions
                   {
                       Text = new ElementText($"Clicked {count} times", new TextStyle("Segoe UI", 14),
                           new DrawColor(1, 1, 1))
                   }))
            {
            }
        }
    }

    // 5. Input: change state; the host redraws afterwards.
    protected override void OnActivate(ArrangedElement element)
    {
        if (element.Options.Interaction?.Action == "add")
        {
            count++;
        }
    }
}
```

## When a frame is built

The host builds a new frame (steps 1 to 4) only when something asks for one:

- the first frame, before `OnStarted` runs;
- after `OnActivate`;
- after `OnInput` or `OnGlobalHotKeyPressed` returns `true`;
- on every compositor frame while `HasActiveAnimations` returns `true`;
- after `Host.Invalidate()` or `Host.PostInvalidate()`;
- after `Host.SetBounds(...)`.

Nothing redraws on a timer by itself. If your state changes for another reason, such as a background download
finishing, ask for a frame with `Host.PostInvalidate()` (see [the Windows host](windows-host.md#invalidation)).

## What the library owns and what your app owns

The library handles the minimum it can and leaves the rest to you. It also hides Windows behaviour that apps
should not have to deal with, such as the control character Windows types after a Ctrl shortcut.

| The library owns | Your app owns |
| --- | --- |
| The borderless Win32 window, message loop, Direct2D/DirectWrite/DirectComposition resources and device-loss recovery | Your data and all UI state: hover, pressed, selected, scroll offsets, which panel is open |
| Layout, text measurement and drawing | Which elements to describe, and how they look |
| Hit-testing and pointer capture during a click | Focus, what keys mean, keyboard activation, tab order |
| Delivering input, caret-blink ticks and animation frames | Widgets: there is no button or list class; write plain helper methods |
| Animation maths (`ScalarTransition`, `BoundsTransition`, easing) | Animation choreography: what moves, when and for how long |
| Monitor queries and pixel/DIP conversion | Window placement, moving, resizing, minimising and closing |
| Text editing mechanics (`TextEditor`) | Which editor has focus and which events reach it |

## Descriptions are rebuilt every frame

A description is not a widget tree that lives between frames. `Describe` runs again for every frame and builds a
fresh `UiBuilder` from your state. This has three consequences:

- **Keep state in your app.** Hover, focus, scroll offsets and text editors live in fields on your window or scene,
  keyed by element ids. The description only reads them.
- **Don't change state in `Describe`.** Change it in `OnInput`, `OnActivate`, `AdvanceAnimations` or
  `OnGlobalHotKeyPressed`, and let the next `Describe` show it.
- **Keep `Describe` quick.** It runs on the UI thread every frame, including every animation frame. Do slow work
  (file reads, decoding, network) on a background thread and hand the result over.

## Ids, paths and addresses

Every element has three kinds of identity:

- **Id** (`ElementDescription.Id`, `ArrangedElement.Id`): the string you pass to `OpenElement`. It only has to be
  unique among its siblings (rule SGUI004), so a helper method can use `"label"` in every row. Pass `null` for an
  anonymous element that only groups or spaces other elements.
- **Path** (`ArrangedElement.Path`): unique in the whole frame, built from the ids of the element and its
  ancestors (or their positions, for anonymous ones). Treat it as an opaque key. Input events name elements by
  path in `WindowsUiInputEvent.ElementPath`.
- **Address** (`ElementAddress`): the route of named ids from a root element down, built with
  `ElementAddress.Root("panel").Child("results")`. Use it to find an element in a frame with
  `frame.FindElement(address)`. Every element on the route needs a named id.

To ask "is the pointer over my save button?", find the element by address in the presented frame and compare
paths:

```csharp
private static readonly ElementAddress SaveButton = ElementAddress.Root("root").Child("toolbar").Child("save");
private bool saveHovered;

protected override bool OnInput(WindowsUiInputEvent input)
{
    if (input.Kind is WindowsUiInputKind.PointerMoved or WindowsUiInputKind.PointerLeft)
    {
        string? savePath = input.PresentedFrame?.FindElement(SaveButton)?.Path;
        bool hovered = savePath is not null && input.ElementPath == savePath;
        if (hovered != saveHovered)
        {
            saveHovered = hovered;
            return true; // redraw with the hover colour
        }
    }

    return false;
}
```

> **Warning:** Anonymous elements get positional paths, so their paths change when siblings are added or removed.
> Never key app state on an anonymous element; give it a named id.

## Logical units and physical pixels

Layout, drawing commands, frames and animation all use **logical units (DIPs)**: one logical unit is one physical
pixel at 96 DPI (100% scaling), and 1.5 physical pixels at 144 DPI. Window geometry and pointer positions use
**physical pixels**, because that is what Windows reports.

| Uses physical pixels | Uses logical units (DIPs) |
| --- | --- |
| `WindowsUiHostOptions.Bounds`, `Host.Bounds`, `Host.SetBounds` | `ElementLayout` sizes, padding and gap |
| Monitor `Bounds` and `WorkArea` | `ArrangedElement.Bounds`, `ElementFrame.Viewport` |
| `WindowsUiInputEvent.ClientX` and `ClientY` | Every `DrawCommand` |
| `PixelImage` width and height | `ElementFrame.HitTest`, `ResolveCursor` |

Convert with `WindowsUiGeometry`: `ToPixels(widthDips, heightDips, dpi)` for a window size and
`ClientPixelsToDips(x, y, dpi)` for a pointer position. `ElementFrame.HitTestPixels(x, y, dpi)` hit-tests client
pixels directly. Always use the DPI that came with the event (`WindowsUiInputEvent.Dpi`) or `Host.Dpi`.

## One UI thread

Everything happens on the thread that constructed the window: construction, `Run`, every hook, and `Dispose`.
Mark `Main` with `[STAThread]` and run the window there. Most host members throw `InvalidOperationException` on any
other thread. From a background thread you may only call `Host.PostInvalidate()` and `Host.PostClose()` (and read
`Host.Bounds`, `Host.Dpi` and the static monitor queries). A `UiLayout` you create yourself is tied to its
creating thread in the same way.

## When something is wrong

Layout checks every description and throws instead of drawing something wrong. An exception in `Describe` or any
hook closes the window and is rethrown from `Run`. Most of these mistakes are caught earlier by the build rules
SGUI001 to SGUI007 that ship in the package (see [analyzers](../analyzers.md)), and
[pitfalls](pitfalls.md) lists the rest.

## Next

- [Describing UI](describing-ui.md): every option on an element.
- [Text and editing](text-and-editing.md): labels, wrapping, styled runs and editable fields.
- [Animation and presentation](animation-and-presentation.md): moving elements and the whole window.
- [The Windows host](windows-host.md): window options, input, threading and DPI.
- [Drawing and custom aspects](drawing-and-custom-aspects.md): drawing commands and your own drawing.
