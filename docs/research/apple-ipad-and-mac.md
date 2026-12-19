# ScratchGround on iPad and Mac, and an iPad Passenger

Research notes, 2026-12-19. Not a commitment to build an Apple backend.

> **Superseded in part:** [Platform backends without hurting Windows](platform-backends.md) replaces this note's
> package names (`ScratchGround.Ui.Apple`) and its Catalyst-first suggestion for the Mac. The Mac gets its own AppKit
> host (`MacUiHost`, `MacUiWindow`), matching the Windows model, and iPad and iPhone get `IosUiHost` with an
> `IosUiView`. The platform details below still apply.

A plan for bringing ScratchGround to iPadOS and macOS, and for an iPad version of the Passenger Scratch IDE that sends builds to another machine. Written against ScratchGround `main` (30df50d) and passenger-scratch `main` (659b03e).

## The short version

- **ScratchGround has no Apple backend yet.** The library is Windows-only today, but most of it is already portable. Layout, the element model, animation maths, the draw command list and the text editing model (about 6,650 lines) have no Windows calls. The Windows host is about 8,100 lines, and that is what an Apple host replaces.
- **One Apple backend for both devices.** Build a shared Apple layer (renderer, Core Text, ImageIO) and a UIKit host first. Mac Catalyst then gives a Mac build from the same host. Add an AppKit host later, only for the things Catalyst can't do (global hotkeys, menu bar icon, borderless app-placed windows like the Dock and Emoter apps).
- **The first job is in the library, not on Apple.** The app-facing API is named and shaped for Windows (`WindowsUiWindow`, `WindowsUiInputEvent`, wheel units of 120 per notch, UTF-16 `Character` events, no touch, pen or IME). A platform-neutral host contract comes first, and Windows keeps working on it.
- **The iPad IDE should be remote-first.** iPadOS won't let a third-party app start processes, so the dotnet CLI, MSBuild, the Roslyn language server, the git CLI and a shell can't run on the iPad. A headless Passenger agent on the dev PC holds the workspace and does those; the iPad is the UI. Editing, syntax colouring and Roslyn syntax checks can still run on the iPad.
- **A 2018 MacBook can't build for iPad with .NET 11.** A 2018 MacBook Pro stops at macOS Sequoia and Xcode 26.3, and .NET 11's iOS tools needed Xcode 26.6 (macOS Tahoe) at RC 1. It can still build iPad apps with .NET 10 and Xcode 26.2. GitHub Actions macOS runners can do .NET 11 builds and TestFlight uploads.
- **Recommended first round:** the neutral host contract and package split, plus a CI job that publishes ScratchGround's layout core for `ios-arm64` with Native AOT. No Apple hardware needed for either.

## 1. Where ScratchGround stands

| Part | Size | Platform ties |
| --- | --- | --- |
| Authoring (elements, `UiBuilder`) | ~1,050 lines | None in code; doc comments name `WindowsUiWindow` |
| Layout (`ClayLayoutAdapter`) | ~820 lines | None; managed Clay (`Hovrawl.Clay.Net` 0.6.0) |
| Animation, Presentation | ~1,230 lines | None |
| Rendering (draw commands, dirty regions, glyph atlas packer) | ~1,620 lines | `SharedTextureSurface` closes a Windows handle |
| Text (buffer, editor, navigation, runs) | ~1,930 lines | None in code; `ITextLayoutMeasurer` is the seam |
| Windows host | ~8,120 lines | All of it: Win32, Direct2D, DirectWrite, DirectComposition, WIC |

Things worth knowing before porting:

- `native/clay/win-x64/Clay.static.lib` is still in the repository, but no project references it since the managed Clay port. Nothing native is left in the portable part.
- The draw commands an Apple renderer must cover: rounded rectangle fill and border, line segment, ellipse, path (lines, quadratic and cubic Béziers, arcs, two fill rules), push and pop clip, image, shared texture, text box with styled runs, and the text editor snapshot.
- Input today: pointer moved, left, down, up and capture lost; key down and up; `Character` (one UTF-16 unit after the keyboard layout); wheel (Windows units); caret blink; focus lost. There is no touch, pen, pinch or IME composition. The README already lists IME as not implemented.
- In passenger-scratch, the app is `net11.0-windows`, but `Passenger.Scratch.Editor`, `.Language` and `.Terminal` are plain `net11.0`. The editor runs Roslyn in process (`Microsoft.CodeAnalysis.CSharp` 5.12.0). The language project starts Roslyn's language server as a separate process, the terminal uses `Porta.Pty`, and Passenger's git support (`Passenger.Vcs`) runs the git CLI. Those three are the parts that can't run on an iPad.

## 2. Step zero: a platform-neutral host contract

This keeps the library's rule (handle the minimum and hide platform quirks) and makes the Apple host a peer of the Windows one rather than a fork.

- **Split the package.** `ScratchGround.Ui` becomes plain `net11.0` (elements, layout, animation, draw commands, text model). `ScratchGround.Ui.Windows` holds today's host. `ScratchGround.Ui.Apple` targets `net11.0-ios` and `net11.0-maccatalyst` (and later `net11.0-macos`).
- **Neutral window and event types.** A `UiWindow` base with the same hooks (`Describe`, `OnActivate`, `OnInput`, `AdvanceAnimations`, `PresentFrame`), a `UiInputEvent`, a `UiKey` and an `IUiHost` (invalidate, post invalidate, pointer capture, bounds request, clipboard, screens). `WindowsUiWindow` can stay as a thin subclass for Windows-only extras (global hotkeys, chrome, surface animation), or be renamed in a 0.3.0 break. That choice is yours.
- **A richer pointer.** Add a pointer id and kind (mouse, touch, pen), pen pressure and tilt, hover without contact, and scroll in DIPs with a flag for precise (trackpad) versus notched (wheel). Report positions in DIPs; Apple reports points, so physical pixels stop being the natural unit.
- **A text input model with composition.** Apple text input arrives as replace-range, marked (composing) text, and questions back to the editor (what is the selection, where is the caret rectangle, what text is in this range). Designing that once on `TextEditor` also gives Windows IME later through TSF. `Character` events stay for simple cases.
- **Platform services behind interfaces:** text measuring, shaping and drawing; image decoding; clipboard (`ITextClipboard` already exists); frame clock; renderer taking a `DrawCommand` list.
- **Primary modifier.** Shortcuts should match Cmd on Apple and Ctrl on Windows through one flag, so apps don't hard-code Ctrl.

## 3. The Apple backend

**How to call Apple APIs.** Use the .NET for iOS and Mac Catalyst workloads. They bring bindings for UIKit, Metal, Core Text and ImageIO, plus app bundling, `Info.plist`, entitlements, signing and Native AOT publishing for `ios-arm64`. Raw `objc_msgSend` interop in the CsWin32 style is possible, but you would be rebuilding bundling and class registration yourself. Native AOT has been supported on iOS-like platforms since .NET 9. In .NET 11 the default runtime for iOS and Mac Catalyst is CoreCLR (ReadyToRun plus an always-on interpreter, since JIT is banned), and Native AOT is opt-in. ScratchGround already being AOT-safe means both work. .NET 11 apps need iOS 18.2, Mac Catalyst 18.2 or macOS 15.2 at minimum.

| Windows today | iPad (UIKit) | Notes for Mac |
| --- | --- | --- |
| Borderless Win32 window and message loop | `UIApplication`, a `UIWindowScene` per window, one `UIView` backed by a layer. UIKit owns the loop, so `Run()` becomes app start-up plus a scene delegate. | Catalyst: same code. AppKit: `NSWindow`, which can be borderless and app-placed like today. |
| App-placed windows, `SetBounds`, monitors | Not possible on iPad; the system sizes scenes. Treat bounds as a request (scene geometry update) and report the size you get. Screens come from the scene. | AppKit only. |
| Direct2D drawing | Round 2: Core Graphics, the closest match to Direct2D (paths, clips, rounded shapes, images, dirty-rectangle redraws). Later: a Metal renderer with instanced rounded-shape quads and a glyph atlas ([fluent-gpu research](../fluent-gpu-research.md) applies almost as written; `GlyphAtlasPacker` is already neutral). | Same renderer. |
| DirectWrite | Core Text: fonts, shaping, wrapping, line metrics, hit testing and caret positions. Font names need mapping: Segoe UI and Cascadia aren't there; map to the system font and SF Mono or Menlo. | Same. |
| DirectComposition surface animations | Core Animation on the view's layer; `CADisplayLink` for frame pacing (up to 120 Hz on ProMotion iPads). | Same on Catalyst; `CVDisplayLink` or `NSView` display link on AppKit. |
| WIC image decoding | ImageIO (`CGImageSource`). | Same. |
| Clipboard | `UIPasteboard`. Reading another app's copy from code shows an Allow Paste prompt, so route Cmd+V and the edit menu through UIKit's own paste action. | `NSPasteboard` on AppKit. |
| File drop | `UIDropInteraction`. | Same on Catalyst. |
| Global hotkeys, tray icon, keyboard hook | No equivalent on iPad. | AppKit host only (hotkey registration, `NSStatusItem`). |
| Shared D3D textures | `IOSurface` or a Metal texture, once the Metal renderer exists. | Same. |

**Input on iPad**

- **Touch:** `UITouch` becomes pointer events with kind Touch. Momentum scrolling and pinch are hard for apps to get right, so the host could offer them as optional helpers (pan with inertia, pinch, long press for context menus, tap to activate) while raw touches still reach the app.
- **Trackpad and mouse:** hover through a hover gesture recogniser, cursor shapes through pointer interactions, scrolling through a pan recogniser that accepts continuous and discrete scroll, secondary click through button masks.
- **Apple Pencil:** touches of type pencil carry force, altitude and azimuth; newer iPad Pros also report hover height; double tap and squeeze come through the pencil interaction. Scribble (handwriting into text fields) works with a custom text view through `UIIndirectScribbleInteraction`.
- **Hardware keyboard:** raw key down and up from press events (HID key code plus modifiers), and `UIKeyCommand` for shortcuts so they show in the Cmd-hold shortcut list and the iPadOS menu bar.
- **Text input:** the host view adopts `UITextInput`. That one protocol gives the software keyboard, dictation, IME composition for Chinese and Japanese, and Scribble. For a code editor, turn off autocorrect, smart quotes and smart dashes.

**Files on iPad.** The app picks a folder with the document picker. It gets a security-scoped URL that covers the folder and everything under it, can save a bookmark to reopen it after a restart, and should use file coordination for reads and writes. The user can revoke access in Settings, so the app has to cope with failures. There is no `FileSystemWatcher` across other apps' folders; use file presenters or rescan.

**Lifecycle.** iPad apps are suspended soon after going to the background. Save editor state when a scene goes to the background, stop rendering, and expect network connections to drop.

## 4. Mac: Catalyst or AppKit

- **Mac Catalyst** runs the UIKit host on the Mac with almost no extra code. Good enough for Passenger on Mac. It looks and behaves more like an iPad app, and can't do global hotkeys or truly borderless windows.
- **AppKit** matches ScratchGround's Windows model closely: borderless, app-placed `NSWindow`s, hotkeys and a menu bar icon. That is what the Dock and Emoter apps need. It is a second host (window, input, text input via `NSTextInputClient`) over the same renderer and Core Text code.
- **Suggestion:** Catalyst first, because it gives iPad and Mac from one host. Add AppKit when the Dock or Emoter should run on the Mac.

## 5. What an iPad IDE may do on the device

- **Apple's rule (App Review Guideline 2.5.2):** apps “may not … download, install, or execute code which introduces or changes features or functionality of the app”. Educational apps may download code “in limited circumstances”, with the source “completely viewable and editable by the user”. Building and running on the dev PC sits well clear of this. Running code the user writes on the device is a judgment call by App Review; Continuous shows it has been accepted for C#.
- **No JIT and no child processes.** Third-party iPad apps can't start other programs, so the dotnet CLI, MSBuild, the Roslyn language server process, the git CLI and a shell are out. Native code must be in the app bundle.
- **Roslyn as a library is possible.** Continuous, a C# and F# IDE for iPad, has run Roslyn on iPad since 2016 and was updated for iOS 18 in April 2025. With .NET 11's CoreCLR on iOS, Roslyn should load as it does elsewhere; under Native AOT it isn't annotated as AOT-safe, so it needs a spike. On-device syntax colouring and syntax errors are low risk. Full semantic help needs project references, so it stays with the agent through LSP at first.
- **Swift Playgrounds** builds Swift apps on iPad and uploads them to App Store Connect, but it is Apple's own app with its own toolchain. It shows what Apple allows itself, not a route for a C# IDE.
- **Running user code on the iPad** (Roslyn emits an assembly, the CoreCLR interpreter runs it) might work on .NET 11 and is how Continuous works. It isn't needed for the remote plan, so it's a later experiment.

## 6. Remote builds and running

**A Passenger agent.** A headless `net11.0` process that reuses what is already UI-free: `Passenger.Scratch.Editor` (workspace tree, disk watching), `.Language` (Roslyn language server), `.Terminal` (shell in a pseudo-terminal), Passenger's git support, and `dotnet build`, `run` and `test`. The iPad talks to it over one connection with these channels: file tree and file contents, LSP passed through, build output and problems, run output, terminal bytes. JSON-RPC over a WebSocket, using System.Text.Json source generation so the client stays AOT-safe. Give every stream a sequence number so the iPad can reconnect after being suspended and pick up where it left off, while builds keep running on the agent.

The Windows app could use the same agent in process. That would keep one code path for both clients.

| Option | Good | Costs and limits |
| --- | --- | --- |
| Agent on the dev PC | Free; builds Windows targets including ScratchGround apps; reuses today's code; fast | PC must be on; needs a safe route in (a private network such as Tailscale or WireGuard, not port forwarding); Windows apps can be built and run there, but their windows show on the PC, not the iPad |
| Agent on a cloud Linux machine or container | Always on; cheap | Can compile `net11.0-windows` projects with Windows targeting turned on, but can't run them; ScratchGround is Windows-only today |
| Agent started over SSH (like VS Code Remote-SSH) | Works with any machine running OpenSSH (PC, Mac, Linux); standard key sign-in; no custom port open | Needs an SSH client library that works under Native AOT on iOS (not checked); keys kept in the Keychain |
| A Mac as the remote | Needed to build iPad apps, including this IDE itself | See section 7 |

**Where the files live.** Remote-first (files stay on the agent's machine) keeps the language server, build and git looking at the same files. A local mode can come later: edit a folder picked from Files, including repositories cloned by an iPad git app such as Working Copy, with on-device syntax checks, and hand it to the agent when connected.

**Suggestion:** the agent on the dev PC over a private network, remote-first, with the transport written so an SSH stdio transport can be added later.

## 7. The build machine and an older MacBook

| Fact | Source |
| --- | --- |
| App Store uploads must be built with Xcode 26 or later and the iOS or iPadOS 26 SDK (since 28 April 2026) | Apple, upcoming requirements |
| Xcode 26.0 to 26.3 need macOS Sequoia 15.6; 26.4.1 to 26.6 need macOS Tahoe 26.2; Xcode 27 needs Tahoe 26.6 | Apple, Xcode versions |
| Intel MacBook Pros that run Tahoe: only the 16-inch 2019 and the 13-inch 2020 with four Thunderbolt ports | Apple, Tahoe compatibility |
| .NET 11 for iOS required Xcode 26.6 (Tahoe 26.2 or later) at RC 1; .NET 10's current servicing also needs 26.6 | dotnet/macios releases |
| .NET for iOS supports one Xcode per release; older Xcode means an older workload, or new hardware | Microsoft, Xcode requirement |

A 2018 MacBook Pro (15-inch, or 13-inch with four Thunderbolt ports) can reach Sequoia and Xcode 26.3 at most, which is below what .NET 11's iOS tools need. It can still build with .NET 10 and the iOS workload made for Xcode 26.2 (release 26.2.10217): iPad builds, signing, installing on the iPad over a cable, and App Store uploads while Xcode 26 builds are accepted. The iOS projects would then target `net10.0-ios`, so the portable ScratchGround core needs a `net10.0` target beside `net11.0`. A 2018 MacBook Air stops at macOS Sonoma, too early for Xcode 26. Apple has raised the required SDK every spring, so expect Xcode 27 to be required around April 2027 (a pattern, not yet announced). Check the exact model in About This Mac: a 16-inch 2019 MacBook Pro would change this.

Ways to build:

1. **GitHub Actions macOS runners.** The `xcode-27` label runs macOS 27 on Apple silicon. Standard macOS runners cost $0.062 a minute on private repositories, so a 10-minute build is about $0.62. Good for builds, signing and TestFlight uploads; no interactive debugging. Included free macOS minutes per GitHub plan were not checked.
2. **A rented cloud Mac** (MacStadium, AWS EC2 Mac, Scaleway and others). Interactive, paid by the day or month. Prices not checked; AWS bills Mac hosts with a 24-hour minimum.
3. **A used or new Apple silicon Mac mini.** Best for debugging on the iPad over a cable, Metal frame capture and Instruments. Prices not checked.
4. **An older MacBook.** If it is a 2018 MacBook Pro: a working build machine on .NET 10 and Xcode 26.2 or 26.3 until Apple requires a newer SDK (likely spring 2027). Slower than Apple silicon, and no .NET 11 for Apple targets.

Publishing to TestFlight or the App Store also needs a paid Apple Developer Program membership.

## 8. Rounds

1. **Round 1, recommended first (no Apple hardware):** the neutral host contract and package split in ScratchGround, with Windows unchanged in behaviour and all tests passing. Pointer kinds, precise scroll and the text composition model designed (Windows can fill the new fields as far as it can). A GitHub Actions job that publishes `ScratchGround.Ui` core and the Consumer layout check for `ios-arm64` with Native AOT, to prove the toolchain.
2. **Round 2: an Apple host on iPad.** UIKit scene and view, Core Graphics and Core Text renderer for every draw command, touch, trackpad, keyboard and basic `UITextInput`, clipboard and image decoding. A small sample in the simulator, and a CI build that goes to TestFlight.
3. **Round 3: the Passenger agent.** Headless on the dev PC, built from the UI-free projects, with the protocol and reconnects. The Windows app talks to it in process.
4. **Round 4: Passenger on iPad.** Explorer, tabs, editor, problems, language help through the agent, build and run output, terminal, folder picking.
5. **Round 5: Metal and Mac.** The Metal renderer, the Mac Catalyst build, and the AppKit host if the Dock or Emoter should run on the Mac.

## 9. Open decisions

1. **API names:** rename the `Windows*` types to neutral ones in a 0.3.0 break, or keep them as Windows subclasses next to new neutral types.
2. **Mac route:** Catalyst first (suggested), or an AppKit host from the start.
3. **Renderer start:** Core Graphics first, then Metal (suggested), or Metal straight away.
4. **Build machine:** GitHub Actions only, a rented Mac, or buying one. And which MacBook model is on hand.
5. **Where workspaces live:** on the dev PC with the iPad as the UI (suggested), or files on the iPad with sync.

## 10. Not verified

- The exact Xcode version the final .NET 11 iOS release needs (RC 1 needed 26.6).
- Roslyn under Native AOT on iOS, and running Roslyn-built assemblies through .NET 11's CoreCLR interpreter on iOS.
- How App Review would treat running user-written C# on the device today; Continuous is the precedent.
- Whether UIKit repeats raw key presses while a key is held, and how borderless a Mac Catalyst window can be.
- SSH client libraries under Native AOT on iOS.
- Included GitHub macOS minutes per plan, and cloud Mac and Mac mini prices.
- Existing ways to code on an iPad today (VS Code tunnels in Safari, Codespaces, Blink Shell) weren't checked for this plan.

## Sources

- Apple, [App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/)
- Apple, [SDK minimum requirements](https://www.developer.apple.com/news/upcoming-requirements/)
- Apple, [Latest Xcode versions](https://developer.apple.com/support/xcode/)
- Apple, [macOS Tahoe compatible computers](https://support.apple.com/en-mz/122867)
- Apple, [Providing access to directories](https://developer.apple.com/documentation/uikit/providing-access-to-directories)
- Apple, [Handwriting recognition (Scribble)](https://developer.apple.com/documentation/uikit/handwriting-recognition)
- Apple, [Swift Playgrounds: submit an app](https://support.apple.com/guide/playgrounds-ipad/itc65b2d9a15/ipados)
- Microsoft, [Native AOT on iOS-like platforms](https://learn.microsoft.com/dotnet/core/deploying/native-aot/ios-like-platforms/)
- Microsoft, [What's new in .NET MAUI for .NET 11](https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-11)
- Microsoft, [CoreCLR progress and Mono timeline](https://devblogs.microsoft.com/dotnet/coreclr-progress-and-mono-timeline-dotnet-maui/)
- Microsoft, [.NET for iOS Xcode requirement](https://learn.microsoft.com/dotnet/ios/troubleshooting/xcode-requirement)
- GitHub, [dotnet/macios releases](https://github.com/dotnet/macios/releases)
- GitHub, [Xcode 27 runner image generally available](https://github.blog/changelog/2026-10-15-xcode-27-runner-image-generally-available)
- GitHub, [Actions runner pricing](https://docs.github.com/en/enterprise-cloud@latest/billing/reference/actions-runner-pricing)
- App Store, [Continuous .NET C# and F# IDE](https://apps.apple.com/us/app/id1095213378)

