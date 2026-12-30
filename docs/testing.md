# Testing an app

`ScratchGround.Testing` runs an app in an ordinary test, with no window and no browser. A test starts the app's canvas,
uses it as a person would, moves time by hand and checks what is on screen. It has no test framework dependency; the
examples here use xunit.

```csharp
await using var app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"), new HeadlessOptions(390, 844));

await app.Get("name").TapAsync(UiPointerKind.Touch);
await app.PressKeyAsync(UiKey.A, HeadlessModifiers.Control);
await app.TypeAsync("Hello");

Assert.Equal("Hello", app.Get("name").Text);
app.AssertNoOverflow();
```

## What runs, and what doesn't

The app's own `BrowserUiCanvas` runs on the real browser host. Hit testing, presses, drags, pointer capture, focus,
caret blinks and frame requests are the host's code, in the order a browser causes them. Only the page is replaced:

| | In a headless test |
| --- | --- |
| Layout, presentation, hit testing, draw commands | Real |
| Input order, capture, pinch, focus, caret, animation frames | Real host, on a stand-in for the page that sends what `scratchground.js` sends |
| Text widths | Approximate: 0.55 of the size per character, 1.35 of the size per line, on every machine |
| Drawing | None. There is no picture to compare |
| Clipboard | Kept in `app.ClipboardText` |

Use a real browser, or Windows, for looks, exact text fit, on-screen keyboards and page loading.

A scene that isn't a `BrowserUiCanvas`, such as one shared with a Windows app, needs a few lines that pass each hook on.
`DesignerTouchTests` in `ScratchGround.Testing.Tests` does this for the Designer.

## Finding elements

| Call | Finds |
| --- | --- |
| `app.Get("save")` | The element opened with that id |
| `app.Get("list").Get("remove")` | An id inside another element, for ids that repeat |
| `app.GetByText("Save")` | The element showing that text. Tapping it taps the button it is in |
| `app.GetByAction("pick:3")` | The interactive element with that action |
| `app.Get("remove").Nth(1)` | One of several, in paint order |

An element is looked up again each time it is used, so it can be kept across redraws. When nothing matches, or more than
one does, the step fails and says so.

`TapAsync` first checks that a press would land there. It fails if the element is out of view, or names what covers it.
`ScrollIntoViewAsync` turns the wheel until the element is in view. `TapAtAsync` presses a point without any check.

## Time

The clock moves only when the test moves it.

- `AdvanceAsync(0.5)` runs half a second of frames.
- `SettleAsync()` runs until nothing is animating or waiting to be drawn, and fails after 5 seconds of the app's time.
  An app that never rests, such as a game, uses the other two.
- `WaitForAsync(() => app.Get("status").Text == "Saved")` waits for work the app started, such as a request. It gives it
  up to 5 real seconds.

Gestures take time too: a drag takes a quarter of a second, so its speed is right for a fling, and two separate taps are
far enough apart not to be a double tap. `DoubleTapAsync` is for that.

Each app has a thread of its own, because a layout belongs to the thread that made it. It runs only during a step, so a
test can read the app's state between steps. Pass `Start` a function that makes the canvas rather than a canvas.

## When a test fails

The exception ends with the last steps and the elements on screen:

```text
'save' can't be reached: root/layer covers it.

Steps:
  start at 1280x800
  tap 'save'

On screen:
root 0,0 1280x800
  save [save] 20,51.6 55.2x41.6
    label "Save" 30,61.6 35.2x21.6
  layer [layer] 0,0 400x400
```

`app.Tree()` gives the same list at any time. An exception thrown by the app fails the step that caused it, with the
app's exception inside.

## Running them

`ScratchGround.Testing.Tests` needs no Windows:

```text
dotnet test ScratchGround.Testing.Tests
```

`.github/workflows/tests.yml` runs it on Linux, and the whole suite on Windows, for every pull request.
