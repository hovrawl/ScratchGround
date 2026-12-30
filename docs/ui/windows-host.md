# The Windows host

This page covers the window itself: `WindowsUiWindow` and its hooks, `WindowsUiHostOptions`, input events,
pointer capture and cursors, global hotkeys, monitors and placement, DPI, file dialogs and drops, redrawing from
background threads, errors, and Native AOT. Read [getting started](../getting-started.md) first to install the
package and run a first window.

## Project setup

An app is a `WinExe` targeting `net11.0-windows` with a PerMonitorV2 DPI manifest:

```xml
<PropertyGroup>
  <OutputType>WinExe</OutputType>
  <TargetFramework>net11.0-windows</TargetFramework>
  <ApplicationManifest>app.manifest</ApplicationManifest>
</PropertyGroup>
```

Copy `Fixtures/ScratchGround.Dock/app.manifest` into your project and change the `assemblyIdentity` name. The part that
matters is:

```xml
<application xmlns="urn:schemas-microsoft-com:asm.v3">
  <windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2,PerMonitor</dpiAwareness>
  </windowsSettings>
</application>
```

> **Warning:** Without the manifest Windows reports 96 DPI on every monitor and stretches the window as a bitmap,
> so text and edges look blurry on any display scaled above 100%. Nothing fails; it just looks wrong.

## Lifecycle

```csharp
internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new MainWindow();
        return window.Run();
    }
}
```

1. **Constructor**: `base(options)` creates the host on the calling thread, the UI thread. No native window exists
   yet, and none of your overrides are called.
2. **`Run()`** creates the window, registers `options.HotKey` if set, calls `Describe` and draws the first frame,
   calls `OnStarted`, then runs the message loop. It blocks until the window closes and returns 0.
3. **Close**: `Host.Close()`, `Host.PostClose()` or Alt+F4. `Run` returns.
4. **`Dispose()`** calls `DisposeApplicationResources` and then releases the host.

A window can run only once. Construct it, run it and dispose it on the same thread.

## Hooks

| Override | When it runs | Return |
| --- | --- | --- |
| `Describe(UiBuilder ui, ITextLayoutMeasurer layout)` | Every frame (see [concepts](concepts.md#when-a-frame-is-built)) | Writes root elements into the host-owned `UiBuilder` |
| `OnStarted()` | Once, after the first frame, before the message loop | |
| `OnActivate(ArrangedElement element)` | Primary press and release on the same interactive element; after `OnInput` sees the `PointerUp` | (always redraws) |
| `OnInput(WindowsUiInputEvent input)` | Every input event | true to redraw |
| `IsTextEditorFocused()` | After each input event | true to get `CaretBlink` events |
| `HasActiveAnimations()` | After each input, hotkey and animation frame | true to get animation frames |
| `AdvanceAnimations(double elapsedSeconds, double deltaSeconds)` | Each animation frame, before `Describe` | |
| `PresentFrame(ElementFrame arrangedFrame)` | Every frame, after layout | The frame to draw and hit-test |
| `HasSurfacePresentation`, `PresentSurface`, `RequestSurfaceAnimation`, `CompleteSurfaceAnimation` | See [animation](animation-and-presentation.md#animating-the-whole-window-surface) | |
| `OnGlobalHotKeyPressed(double nowSeconds)` | The global hotkey, even while hidden or unfocused | true to redraw |
| `DisposeApplicationResources()` | Once, from `Dispose`, before the host is released | |

Every hook runs on the UI thread and blocks the message loop while it runs. Keep them quick.

## WindowsUiHostOptions

```csharp
WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
PixelSize size = WindowsUiGeometry.ToPixels(960, 640, monitor.Dpi);
var options = new WindowsUiHostOptions("Library", WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size),
    topmost: false, acceptsFileDrops: true);
```

| Parameter | Default | Meaning |
| --- | --- | --- |
| `title` | required | Shown in the taskbar, Alt+Tab and Task Manager. Not drawn: the window has no title bar. |
| `bounds` | required | Initial position and size in physical pixels. |
| `topmost` | **true** | Stays above normal windows. Pass `false` for an ordinary app window. |
| `hotKey` | null | A global hotkey registered when `Run` starts. |
| `presentationPaddingDips` | 0 | Room around the window for surface animations to draw into. |
| `showInTaskbar` | true | false makes a tool window with no taskbar button and no Alt+Tab entry. |
| `noActivate` | false | The window doesn't take the foreground when shown or clicked, like an on-screen keyboard. It gets no key input unless `Host.Activate()` brings it forward. |
| `acceptsFileDrops` | false | Files dropped from Explorer arrive as `FilesDropped`. |
| `LayoutCapacity` (init) | `Unlimited` | An optional limit on elements per description (127, 511, 1023 or 2047); none by default. |
| `Fonts` (init) | none | Fonts the app ships, as the bytes of .ttf or .otf files. See [Fonts the app ships](text-and-editing.md#fonts-the-app-ships). |

> **Warning:** `topmost` is on by default. An ordinary document window that stays above everything else is usually
> not what you want; pass `topmost: false`.

## Input

`OnInput` receives a `WindowsUiInputEvent` for every input. Fields that don't apply to a kind keep their defaults.

| Kind | Carries |
| --- | --- |
| `PointerMoved` | Position; `ElementPath` of the interactive element under the pointer |
| `PointerLeft` | Nothing; position is -1, -1 |
| `PointerDown`, `PointerUp` | Position, `ElementPath`, `Button` (`Primary`, `Secondary`, `Middle`) |
| `PointerCaptureLost` | Nothing: another window took capture; end any drag |
| `KeyDown`, `KeyUp` | `Key`, `IsRepeat`, `Shift`, `Control`, `Alt` |
| `Character` | `Character`: one UTF-16 code unit of typed text |
| `PointerWheel` | Position, `ElementPath`, `WheelDelta` (120 per notch, positive is up or right), `HorizontalWheel` |
| `CaretBlink` | Nothing; about every 530 ms while `IsTextEditorFocused()` is true |
| `FocusLost` | Nothing: clear held-key and drag state |
| `FilesDropped` | `Paths`, position, `ElementPath` |

Every event also has `PresentedFrame` (the frame on screen, for your own hit-testing), `Dpi` and `TimeSeconds`
(seconds since `Run` started, the same clock as animation). Positions are client pixels; convert with
`WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi)`.

To run a scene written against the core's `UiInputEvent` (one shared with the browser host), convert with
`input.ToUiInputEvent()`: positions become DIPs, a typed character becomes one-character text, and keys map by name.
It returns null for Windows-only kinds such as `FilesDropped`, which you handle from the Windows event itself.

`ElementPath` only ever names an **interactive** element (one with `Interaction`). To react to the pointer over
something, give it an interaction, or test its bounds yourself.

### Keys and characters

- Every key with a `WindowsUiKey` value arrives as `KeyDown`/`KeyUp`, letters included. Keys without one (media
  keys, IME keys) are not delivered.
- Typed text arrives separately as `Character`, after the keyboard layout and dead keys. Take text from
  `Character`, and use `Key` for shortcuts.
- Enter, Tab, Backspace and Escape arrive as `KeyDown` and then also as control characters (`'\r'`, `'\t'`, `'\b'`,
  `'\u001b'`). Ignore characters below U+0020 when you handle those keys as keys, or they act twice.
- **Ctrl shortcuts** are the key only: the host drops the control character Windows types after a Ctrl shortcut
  (Ctrl without Alt). Ctrl+Alt (AltGr) text is delivered, so check `Alt` before treating Ctrl+key as a shortcut.
- Alt combinations and F10 reach you and then go on to Windows, so Alt+F4 still closes the window.
- Keyboard activation of interactive elements (Enter, Space) and focus movement (Tab) are not built in. Your app
  owns focus. A Ctrl+S shortcut is `input is { Kind: WindowsUiInputKind.KeyDown, Control: true, Alt: false, Key:
  WindowsUiKey.S }`.

## Pointer capture, dragging and cursors

A primary press on an interactive element captures the pointer until the button is released, so `PointerMoved`
keeps arriving even outside the window. For other drags, call `Host.CapturePointer()` and later
`Host.ReleasePointerCapture()`; the capture outlives the button release until you release it. If Windows takes
capture away, `PointerCaptureLost` arrives instead, and losing focus sends `FocusLost`.

The window has no frame, so moving it is up to you. Make a title-bar element interactive and move the window by
how far the pointer has moved from where it grabbed:

```csharp
private bool draggingWindow;
private int grabX, grabY;

protected override bool OnInput(WindowsUiInputEvent input)
{
    switch (input.Kind)
    {
        case WindowsUiInputKind.PointerDown when input.Button == WindowsUiPointerButton.Primary &&
                                                input.ElementPath is { } path &&
                                                input.PresentedFrame?.FindElement(path)?.Id == "title-bar":
            draggingWindow = true;
            (grabX, grabY) = (input.ClientX, input.ClientY);
            Host.SetCursorOverride(UiCursor.Move);
            return false;

        case WindowsUiInputKind.PointerMoved when draggingWindow:
            int dx = input.ClientX - grabX, dy = input.ClientY - grabY;
            if (dx != 0 || dy != 0)
            {
                ScreenPixelRect b = Host.Bounds;
                Host.SetBounds(b with { X = b.X + dx, Y = b.Y + dy }, Host.Dpi);
            }

            return false;

        case WindowsUiInputKind.PointerUp or WindowsUiInputKind.PointerCaptureLost or WindowsUiInputKind.FocusLost
            when draggingWindow:
            draggingWindow = false;
            Host.SetCursorOverride(null);
            return false;
    }

    return false;
}
```

The title bar's click also reaches `OnActivate` when the press and release land on it; ignore its action there.
ScratchGround.Apps' `ScratchGround.Visualiser` moves and maximises its window this way.

Cursors come from `ElementOptions.Cursor` on the element under the pointer. `Host.SetCursorOverride(cursor)` beats
every element until you pass `null`.

## Global hotkeys

A global hotkey reaches the window even when another app has focus or the window is hidden. Register one from
`OnStarted` (or set `WindowsUiHostOptions.HotKey`) and handle it in `OnGlobalHotKeyPressed`:

```csharp
protected override void OnStarted() =>
    Host.RegisterGlobalHotKey(new WindowsUiHotKey(WindowsUiKey.Space, control: true, alt: true));

protected override bool OnGlobalHotKeyPressed(double nowSeconds)
{
    visible = !visible; // PresentSurface reads this field to show or hide the window
    if (visible)
    {
        Host.Activate(); // showing the window does not give it keyboard focus
    }

    return true;
}
```

- Only one hotkey at a time: call `Host.UnregisterGlobalHotKey()` before registering another, or it throws.
- A chord needs at least one modifier.
- `noRepeat` (on by default) makes holding the chord fire once.

> **Warning:** If another program already owns the chord, registration throws `Win32Exception`. From
> `options.HotKey` that happens inside `Run`, before the window shows. Catch it around `RegisterGlobalHotKey` if you
> let users pick a chord, and avoid chords Windows keeps for itself (many Windows-key chords).

## Light and dark mode

`ui.Appearance` tells `Describe` whether the user chose light or dark colours for apps (Settings, Personalization,
Colors). The host reads it when `Run` starts and again when Windows broadcasts the change (`WM_SETTINGCHANGE` with
`ImmersiveColorSet`), and describes again then, so a description that picks its palette from `ui.Appearance` follows
the system with nothing else to wire up. `Host.Appearance` gives the same value outside `Describe`, for example in
`PresentChrome`.

Which colours light and dark mean stays with the app. Code with no host window, such as a tray icon's message
window, can read the setting with `WindowsUiSystem.ReadAppearance()` and test a `WM_SETTINGCHANGE` with
`WindowsUiSystem.IsColorSchemeChange(lParam)`.

## Monitors and placement

The window is borderless: no frame, title bar, caption buttons or resize edges. It moves and resizes only when you
call `Host.SetBounds(bounds, dpi)`, and closes or minimises only when you call `Host.Close()` or
`Host.Minimize()` (or the user presses Alt+F4).

| Member | Use |
| --- | --- |
| `WindowsUiHost.CursorMonitor`, `PrimaryMonitor`, `MonitorAt(x, y)` | A `WindowsMonitorInfo`: `Bounds`, `WorkArea` (without the taskbar) and `Dpi` |
| `WindowsUiHost.AllMonitors` | Every monitor, primary first, with its `DeviceName` |
| `WindowsUiGeometry.ToPixels(w, h, dpi)` | Logical size to physical pixels, rounded up |
| `WindowsUiGeometry.CenteredWithin(workArea, size)` | A rectangle centred in an area |
| `Host.Bounds`, `Host.Dpi` | The window's current rectangle and DPI |
| `Host.Activate()`, `Host.EnsureTopmost()`, `Host.Minimize()` | Foreground, back on top, minimise |

> **Warning:** `Minimize()` with `showInTaskbar: false` leaves no taskbar button to restore the window from. Hide
> the surface with a surface presentation instead.

## DPI

The window lays out at the DPI it was created on. **The host does not follow DPI changes by itself**: it does not
handle a monitor's scaling changing while the app runs. Because only your code moves the window, you know when it
lands on another monitor; pass that monitor's DPI to `SetBounds` and the frame is laid out and drawn at it:

```csharp
private void MoveToMonitorUnderCursor()
{
    WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
    PixelSize size = WindowsUiGeometry.ToPixels(WindowWidthDips, WindowHeightDips, monitor.Dpi);
    Host.SetBounds(WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size), monitor.Dpi);
}
```

After a drag across monitors, check `WindowsUiHost.MonitorAt` at the window's centre and call `SetBounds` again
with its DPI (and a size converted for it) if it changed.

## File dialogs

`ShowOpenFileDialog(title, filters)`, `ShowFolderDialog(title)` and `ShowSaveFileDialog(title, filters,
suggestedFileName, defaultExtension)` show the Windows dialogs over the window and return a full path, or null when
the user cancels. They block the calling hook until the dialog closes. Save only picks a path; writing the file is
yours.

```csharp
string? path = Host.ShowOpenFileDialog("Open image",
    [new WindowsUiFileDialogFilter("Images", "*.png;*.jpg;*.jpeg")]);
```

They need the window to exist: call them from `OnStarted` or later, not the constructor. Titles, filter names and
patterns must not be empty, and there must be at least one filter.

## File drops

With `acceptsFileDrops: true`, files and folders dropped from Explorer arrive as one `FilesDropped` event with
their full paths in `Paths`, the client point they landed on and the `ElementPath` under it. Nothing is copied or
opened, and no drag highlight is drawn; what a drop means is up to you. Drops also work when the app runs elevated.

## Invalidation

`Host.Invalidate()` asks for one redraw from the UI thread. `Host.PostInvalidate()` does the same from any thread
and never throws. Several requests before the redraw make one frame. Hand the data over yourself, through a field or
queue that `Describe` reads. This decodes an image with `WindowsImageDecoder` (see
[drawing](drawing-and-custom-aspects.md#images)) on a background thread:

```csharp
private volatile PixelImage? cover;     // read by Describe
private volatile string? coverError;

protected override void OnStarted() => _ = Task.Run(() =>
{
    try
    {
        cover = WindowsImageDecoder.Decode(File.ReadAllBytes(coverPath));
    }
    catch (Exception exception)
    {
        coverError = exception.Message;     // show it rather than lose it
    }

    Host.PostInvalidate();
});
```

## Threading and errors

- Construct, run and dispose on one thread, normally `[STAThread] Main`. Most host members throw
  `InvalidOperationException` on another thread. From background threads use only `PostInvalidate` and
  `PostClose`.
- An exception thrown from `Describe` or any hook closes the window, ends `Run`, and is rethrown from `Run` with its
  original stack trace. The window can't be used again; dispose it. A layout rule broken in `Describe` ends the app
  this way, which is why the SGUI build rules exist ([analyzers](../analyzers.md), [pitfalls](pitfalls.md)).
- Don't let a background task throw unobserved: catch inside it and post the error to the UI thread like any other
  result.
- Lost graphics devices (driver updates, GPU resets) are recovered by the host.

## Native AOT

The library is AOT-compatible. Add `<PublishAot>true</PublishAot>` to your app and publish for `win-x64`, as the
Dock does (`publish.ps1` in the repository publishes the example apps). A `WinExe` has no console; call
`WindowsUiConsole.TryAttachParentConsole()` at startup to print to the terminal that launched it.

## Using WindowsUiHost directly

`WindowsUiWindow` wraps `WindowsUiHost.Run(describe, activate, callbacks)` with a `WindowsUiHostCallbacks` record.
Use the host directly only for custom wiring. Some callbacks must come in pairs or `Run` throws `ArgumentException`:
`HasActiveAnimations` with exactly one of `AdvanceAnimations` or `AdvanceAnimationFrame`;
`SurfaceAnimationRequested` with `SurfaceAnimationCompleted`; and `GlobalHotKeyPressed` whenever `HotKey` is set.

## Limits

- Windows only.
- No native frame, title bar, caption buttons or resize edges; no snapping or maximise behaviour unless you build it.
- DPI changes are not followed automatically (see [DPI](#dpi)).
- The host owns its window and message loop; it can't be hosted inside another window or another framework's loop.
- No IME composition and no accessibility (UI Automation).
- No keyboard activation or focus management; those are the app's.
