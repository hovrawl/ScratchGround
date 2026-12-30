# Testing an app

A test starts an app, uses it as a person would and checks what is on screen. The steps are the same wherever the app
runs:

| | Where the app runs | Use it for |
| --- | --- | --- |
| `HeadlessApp` (`ScratchGround.Testing`) | In the test, with no window or browser, on a clock the test moves | Most tests: they take milliseconds and never wait |
| `BrowserApp` (`ScratchGround.Testing.Browser`) | A real browser, through Playwright | Looks, exact text fit, and that the published app works |
| `WindowsApp` (`ScratchGround.Testing.Windows`) | A Windows app's own window, on Windows | The same for Windows apps |

None depends on a test framework; the examples here use xunit.

## A headless test

```csharp
await using var app = HeadlessApp.Start(() => new DemoCanvas("app", "a test"), new HeadlessOptions(390, 844));

await app.Get("name").TapAsync(UiPointerKind.Touch);
await app.PressKeyAsync(UiKey.A, UiModifiers.Control);
await app.TypeAsync("Hello");

Assert.Equal("Hello", app.Get("name").Text);
await app.AssertNoOverflowAsync();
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

Use a real browser or Windows for looks, exact text fit, on-screen keyboards and page loading.

A scene that isn't a `BrowserUiCanvas`, such as one shared with a Windows app, needs a few lines that pass each hook on.
`DesignerTouchTests` in `ScratchGround.Testing.Tests` does this for the Designer.

## Finding elements

| Call | Finds |
| --- | --- |
| `app.Get("save")` | The element opened with that id |
| `app.Get("list").Get("remove")` | An id inside another element, for ids that repeat |
| `app.GetByText("Save")` | The element showing that text. Tapping it taps the button it is in |
| `app.GetByAction("pick:3")` | The interactive element with that action |
| `app.GetByRole(UiRole.Button, "Save")` | What it is and what it is called, as a screen reader would say it |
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

## In a real browser

A canvas tells the browser nothing about what is on it, so the app has to: reference `ScratchGround.Automation` in debug
and test builds, and attach it once the canvas has mounted.

```csharp
await canvas.MountAsync();
#if DEBUG
await UiAutomation.AttachAsync(canvas);
#endif
```

It lets anything on the page read the app, so it must not ship: a Release build that references it fails with SGAUTO01
unless it is built with `-p:UiAutomation=true`.

Publish the app, then give a test its folder. No server is needed.

```csharp
await using var app = await BrowserApp.StartAsync(
    new BrowserOptions("artifacts/app/wwwroot", "app") { Width = 390, Height = 844, PixelRatio = 2 });

await app.Get("increment").TapAsync(UiPointerKind.Touch);
await app.AssertPictureAsync("counted");
```

- Input goes through the browser, as a person's does. Fingers and pens need Chromium.
- Time is real: `AdvanceAsync` waits, and a drag takes as long as it says.
- What a test reads is each element's place, text, action, clipping and padding. Colours and draw commands stay in the
  app; pictures are for looks.
- `app.Page` is Playwright's page, for anything else.

Install the browser once: `pwsh bin/Debug/net11.0/playwright.ps1 install chromium`.

## In a Windows window

```csharp
await using var app = await WindowsApp.StartAsync(() => new NotesWindow(), new WindowsOptions { Width = 900, Height = 600 });

await app.Get("new-note").TapAsync();
await app.TypeAsync("Buy milk");
await app.AssertPictureAsync("new-note");
```

The app runs in the test's process, on a thread of its own, and needs no changes.

- The window is real and shows on the desktop. It takes no notice of your own mouse, keyboard and focus while a test has
  it, and sees the light or dark choice the test gives it.
- Input arrives as the messages Windows sends, and a key types what the keyboard's layout says. The host takes a mouse, so
  fingers and pens aren't offered.
- The processor draws rather than the graphics card, so pictures don't depend on the card.
- Time is real, as in a browser.
- A file dialog belongs to Windows and can't be answered from a test, so don't open one.

## Pictures

`AssertPictureAsync("counted")` compares the app with `Pictures/chromium-linux/counted.png` beside the test. It keeps
trying for two seconds, so a blinking caret or a late frame doesn't fail it. `PictureOptions` says how much may differ.

Fonts and edges differ between systems, so each has its own folder (`windows` for windows), and pictures have to be made on the machine image
that compares them. In this repository that is GitHub's: put `[pictures]` in a commit's message on a `testing/` branch
and the `pictures` job commits new ones for what changed. Look at them before merging. On your own machine, run the tests
with `SCRATCHGROUND_UPDATE_PICTURES=1`.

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

Set `SCRATCHGROUND_REPORTS` to a folder and each failure also leaves a page there: the steps with a picture of each, the
elements on screen, and for a picture that didn't match, both pictures and what differs. CI uploads them as
`browser-reports`.

## Running them

`ScratchGround.Testing.Tests` needs no Windows:

```text
dotnet test ScratchGround.Testing.Tests
```

`ScratchGround.Testing.Browser.Tests` runs the web demo and the web Designer in Chromium; its README says how to publish
them first. `ScratchGround.Testing.Windows.Tests` runs the desktop Designer in its window. `.github/workflows/tests.yml`
runs them all, and `ScratchGround.Tests`, for every pull request.
