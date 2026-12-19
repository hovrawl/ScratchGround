# ScratchGround.Ui.Mac (stub)

**Not built yet.** This folder marks where the macOS host for ScratchGround will live. It has a project file and no
code, and it is left out of `ScratchGround.slnx`: building `net11.0-macos` needs a Mac with a current Xcode and the
`macos` workload, which the Windows and Linux builds don't have.

## What it will be

A bespoke host for macOS on AppKit, the Mac's own toolkit, built on [ScratchGround.Ui.Core](../ScratchGround.Ui.Core/)
the same way [ScratchGround.Ui](../ScratchGround.Ui/) is the Windows host.

| | |
| --- | --- |
| Package | `ScratchGround.Ui.Mac` |
| Target | `net11.0-macos` (macOS 15.2 or later, the .NET 11 minimum) |
| Host | `MacUiHost`: the plumbing between an `NSWindow` and the shared draw commands |
| Surface the app uses | `MacUiWindow`: an `NSWindow` (content in an `NSView`) the app creates, places and sizes, and can make borderless |
| The app owns | Its application delegate, menu bar, window placement and lifetime |

AppKit hands an app windows that it places itself, as Win32 does, so `MacUiWindow` follows the `WindowsUiWindow`
model: one scene per window, the app decides where windows go, and the host never takes over `NSApplicationMain`.

## What the host does, and nothing more

- **Frame clock:** a display link drives frames only while something changed or an animation runs.
- **Input:** mouse, trackpad (with precise scrolling) and keyboard, mapped to the shared input types.
- **Text input:** typing and IME composition through `NSTextInputClient`.
- **Scale:** the window's backing scale turned into DIPs, so scenes never see physical pixels.
- **Drawing:** the shared draw command list replayed with Core Graphics first and Metal later, text with Core Text,
  images with ImageIO. This drawing code is shared with the iOS host, since both toolkits draw into a layer the same
  way.
- **Platform quirks** apps shouldn't see, the way the Windows host drops the control character typed after a Ctrl
  shortcut.

Mac-only features (global hotkeys, a menu bar icon) stay on `MacUiHost`; no shared interface pretends every platform
has them.

## Before work starts here

- A Mac that can run the Xcode that .NET 11's macOS workload needs (see the research note below).
- The shared input types and font aliases in the core, which the browser host also needs.

Background: [platform backends](../docs/research/platform-backends.md) and
[ScratchGround on iPad and Mac](../docs/research/apple-ipad-and-mac.md).
