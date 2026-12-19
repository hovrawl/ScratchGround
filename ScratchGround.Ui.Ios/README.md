# ScratchGround.Ui.Ios (stub)

**Not built yet.** This folder marks where the iPadOS and iOS host for ScratchGround will live. It has a project file
and no code, and it is left out of `ScratchGround.slnx`: building `net11.0-ios` needs a Mac with a current Xcode and
the `ios` workload, which the Windows and Linux builds don't have.

## What it will be

A bespoke host for iPad and iPhone on UIKit, built on [ScratchGround.Ui.Core](../ScratchGround.Ui.Core/) the same way
[ScratchGround.Ui](../ScratchGround.Ui/) is the Windows host.

| | |
| --- | --- |
| Package | `ScratchGround.Ui.Ios` |
| Target | `net11.0-ios` (iOS and iPadOS 18.2 or later, the .NET 11 minimum) |
| Host | `IosUiHost`: the plumbing between a `UIView` and the shared draw commands |
| Surface the app uses | `IosUiView`: a `UIView` the app puts in its own view controller |
| The app owns | Its app and scene delegates, view controllers, document picker, and how many scenes it has |

UIKit hands an app views inside windows that the system sizes (split view, Stage Manager), so unlike Windows and
macOS the surface is a view, not a window. One host covers iPad and iPhone: UIKit is the same on both, and the app
decides its layout from the view's size. The host never takes over `UIApplicationMain`.

## What the host does, and nothing more

- **Frame clock:** a display link (`CADisplayLink`) drives frames only while something changed or an animation runs.
- **Input:** touch, Apple Pencil (pressure, tilt, hover), trackpad and hardware keyboard, mapped to the shared input
  types.
- **Text input:** the software keyboard, dictation and IME through `UITextInput`.
- **Scale:** the screen scale turned into DIPs, so scenes never see physical pixels.
- **Drawing:** the shared draw command list replayed with Core Graphics first and Metal later, text with Core Text,
  images with ImageIO, shared with the macOS host.
- **Platform quirks** apps shouldn't see, such as routing paste through UIKit's own paste action so the Allow Paste
  prompt behaves.

iOS-only features (Pencil double tap and squeeze, scene sizing) stay on `IosUiHost`.

## Before work starts here

- A Mac that can run the Xcode that .NET 11's iOS workload needs (see the research note below).
- The shared input types (with touch and pen) and the text composition model in the core, which the browser host also
  needs for the software keyboard and IME.

Naming: `Ios` follows .NET's identifier casing for short platform names; `iOS` in type names is the alternative.

Background: [platform backends](../docs/research/platform-backends.md) and
[ScratchGround on iPad and Mac](../docs/research/apple-ipad-and-mac.md).
