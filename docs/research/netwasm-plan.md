# Supporting NetWasm beside dotnet wasm

Plan, 2026-12-19. Steps 1 and 2 are built (branch `browser/callbacks-net10`), and step 3 (branch
`browser/netwasm-example`); step 4 is not. Builds on [WASM backend](wasm-backend.md) and the browser host as built
on .NET's own runtime ([The browser host](../ui/browser-host.md)). NetWasm facts come from its repository at commit
`b090efc5` (2026-12-18), read locally; file references below are to that repository.

## The short version

- **One host library, two runtimes.** `ScratchGround.Ui.Browser` stays one project and one JavaScript module. Its C#
  already compiles unchanged for NetWasm: NetWasm reads the same `[JSImport]` and `[JSExport]` attributes and adopts
  the bindings Microsoft's generator wrote. What differs is mostly *outside* the library: the app project, how the page
  starts it, and one way JavaScript calls back into C#.
- **The one change in the host:** JavaScript reaches C# today through `getAssemblyExports`, which NetWasm doesn't have.
  Replace those exports with callbacks C# hands the module at mount. This works on both runtimes, so it can be done and
  checked on dotnet wasm first, with no NetWasm in the build.
- **NetWasm only targets `net10.0-netwasm`.** The core and the browser host then need a `net10.0` target beside
  `net11.0`. Both already compile for `net10.0` (checked by building copies of them).
- **Keep NetWasm out of the packages.** Only an app project references the NetWasm SDK; the ScratchGround libraries
  never do. That keeps NetWasm's compiler licence a question for each app, not for ScratchGround.
- **Suggested order:** (1) the callback change on dotnet wasm; (2) the `net10.0` targets; (3) a NetWasm example app
  sharing the demo scene, served by the same server; (4) measure both in a real browser.

## What NetWasm is today

- An ahead-of-time compiler from .NET IL to one `.wasm` file with its own runtime, garbage collectors and core
  library, built for the browser and other WebAssembly hosts. Pre-1.0, no security audit yet (`docs/security.md`).
- SDK `NetWasm.Sdk`, target framework `net10.0-netwasm`, from any .NET SDK 10.0.303 or later, .NET 11 included
  (`docs/sdk-quickstart.md`). The build defines `NETWASM`.
- *Checked in step 3:* nuget.org has 0.17.1 as the newest stable release (0.18.0 is in preview). The repository's
  templates say 0.4.2, which is an old release without `net10.0-netwasm` (that came in 0.15.0), so the example uses
  `NetWasm.Sdk/0.17.1`. Restore downloads about 330 MB of packages (the toolchain alone is 175 MB, the Linux host tools
  109 MB), over 1 GB unpacked in the NuGet cache; nothing else is installed.
- **Licence:** the runtime, core library, JavaScript host and generated code are MIT (garbage collectors Apache-2.0),
  so built apps can carry any licence. The compiler and SDK are under the NetWasm Community License: free for
  individuals, education, unpaid open source and organisations under 250 staff and USD 10M revenue; larger
  organisations pay. Bundling it into, or offering it "for use with", a product or SDK supplied to others for
  commercial advantage needs a separate agreement at any size (`docs/licensing.md`,
  `LICENSES/LicenseRef-NetWasm-Community-1.0.txt`).
- Browsers: Chrome and Edge 137, Firefox 131, Safari 18.4 or later (`docs/targets-and-outputs.md`).

## What stays the same

| | Both runtimes |
| --- | --- |
| Interop attributes | `[JSImport]`, `[JSExport]` and `[JSMarshalAs]` from `System.Runtime.InteropServices.JavaScript`. Every signature in `BrowserInterop.cs` compiles under NetWasm's contracts. |
| Module loading | `JSHost.ImportAsync`, with a `_content/<Package>/...` URL resolved from the library's static web assets. |
| Static web assets | A Razor SDK library's `wwwroot` is picked up, so `_content/ScratchGround.Ui.Browser/scratchground.js` keeps its place. |
| Threading | One thread. `async`/`await`, `Task.Delay` and timers work; no thread pool or blocking waits. ScratchGround's host is single-threaded already. |
| What the library uses | Generics, LINQ, records, `Span`, unsafe code, `Dictionary`, `StringBuilder`, invariant formatting, `Console.Error`. No reflection. |
| Clay | `Hovrawl.Clay.Net` is managed and ships `net9.0`, which a `net10.0` app can use. |
| The server | Either output is static files; the example's own ASP.NET Core server serves both. |

## What differs

| Area | dotnet wasm (built) | NetWasm | What ScratchGround does about it |
| --- | --- | --- | --- |
| App project | `Microsoft.NET.Sdk.WebAssembly`, `net11.0`, `Exe` | `NetWasm.Sdk/0.17.1`, `net10.0-netwasm`, `OutputType` `JsModule` | A second, thin app project; the scene code is shared |
| Framework | Microsoft's runtime and libraries | NetWasm's own core library (`NetWasm.App`) | Libraries need a `net10.0` target; unsupported APIs throw `PlatformNotSupportedException` at the call |
| Output | `_framework/dotnet.js`, the runtime `.wasm`, one file per assembly | `browser/<App>.mjs` (the loader), one `<App>.wasm` with only reachable code, manifests | The page imports a different file |
| Page start | `dotnet.create()` then `runMain()` | `const app = await open()` then call an export, such as `app.Mount()` | Two small entry scripts; the page's HTML stays the same |
| `Main` | May return; exports and callbacks keep working | "A command application ends when Main returns, and its exports and callbacks end with it" | The NetWasm app exports `Mount()` instead of running `Main` |
| JavaScript calling C# | `getAssemblyExports("ScratchGround.Ui.Browser.dll")` from inside the module | Not available: exports are reached only through the object `open()` returns, and modules are imported from checked `blob:` copies the page can't reach | **The host change below** |
| Export names | Per assembly and class | One namespace across all assemblies; names must be unique | Gone with the host change (no exports left) |
| `Span<T>` as `MemoryView` | An `IMemoryView` object, valid during the call | A plain typed array (`Float64Array`, `Uint8Array`) over wasm memory, valid during the call | `scratchground.js` already calls `.slice()`, which copies on both; nothing to change |
| `double[]` | A JavaScript array | A `Float64Array` | Indexing works on both; nothing to change |
| `JSHost.ImportAsync` | Any URL at runtime | Name and URL must be constants, bound at build time | One constant URL; `ModuleUrl` was removed, since any non-constant call fails NetWasm's build |
| Content security policy | `script-src 'self' 'wasm-unsafe-eval'` | `script-src 'self' blob: 'wasm-unsafe-eval'` | The NetWasm page adds `blob:` |
| Caching | Fingerprinted files can be cached | Unfingerprinted files must revalidate (no-cache plus ETag), or the startup integrity check fails | The example server already sends `no-cache` |
| Globalization | Full ICU (or invariant if chosen) | Invariant culture only for now | ScratchGround formats nothing by culture; apps should know |
| Reflection | Works, trimmer warns | Not supported | ScratchGround uses none |

## The host change: callbacks instead of exports

Today the module calls `interop.OnPointer(hostId, ...)` and nine other `[JSExport]` methods that it finds with
`getAssemblyExports`. NetWasm gives a module no such way in. Two ways work on both runtimes:

1. **Callbacks given at mount (suggested).** `BrowserInterop.Mount` takes delegates (`Func<...>`, `Action<...>`) that
   JavaScript calls for frames and events, and `BrowserInterop` has no exports left. Microsoft's runtime passes
   delegates with at most three arguments, so events go through one channel: JavaScript writes an event's numbers into
   a small buffer and calls `onEvent(kind, text)`; C# reads the numbers back with one synchronous import into a
   `Span<double>`. Frames use `onFrame(time)`. Two crossings per pointer move instead of one, which is small next to
   a frame.
2. **Hand the exports object over.** The page passes what `open()` (or `getAssemblyExports`) returns to the module
   with a `bind(exports)` call. This keeps the exports, but each page has to do it, NetWasm needs unique export names
   across assemblies, and the page can't reach the module instance NetWasm loaded from its `blob:` copy, so the hand-over
   would have to go through C#. More moving parts than option 1.

Option 1 changes only `BrowserInterop.cs`, `BrowserUiHost.HandleEvent` and the module's listeners. It can be checked
fully on dotnet wasm with the existing headless browser run and tests before NetWasm is involved.

*Built (2026-12-20, option 1):* `BrowserInterop.Mount` takes `Func<int, string?, bool> onEvent` and
`Action<double> onFrame`; the module keeps an event's numbers in an eight-number buffer that C# copies with
`readEvent`; the event kinds are in `BrowserEvents.cs`. No `[JSExport]` is left. The default module URL is now a
constant passed to `JSHost.ImportAsync` as one; a custom `ModuleUrl` still worked on .NET's runtime but might not build
under NetWasm (step 3 found it doesn't, and removed it). The demo behaves as before in headless Chromium.

## Projects

| Project | Targets | Notes |
| --- | --- | --- |
| `ScratchGround.Ui.Core` | `net10.0;net11.0` | Built: no source changes were needed; the analyzer is packed once |
| `ScratchGround.Ui.Browser` | `net10.0;net11.0` | Built, with the callback change; `#if NETWASM` is not needed in the library, since NetWasm adopts the Microsoft-built `net10.0` assembly |
| `Apps/ScratchGround.Web.Scenes` | `net10.0;net11.0` | Built: `DemoCanvas` moved out of the client, shared by both apps |
| `Apps/ScratchGround.Web.Client` | `net11.0`, Microsoft WebAssembly SDK | Runs the shared scene |
| `Apps/ScratchGround.Web.NetWasm` | `net10.0-netwasm`, NetWasm SDK 0.17.1, `JsModule` | Built: one export, `scratchGroundDemoMount`; its own `index.html` and `app.mjs`; not in the main solution (it downloads its tools on restore) |
| `Apps/ScratchGround.Web.Server` | `net11.0` | Built: serves the NetWasm publish folder at `/netwasm/`, with `blob:` in that page's script policy |

Windows is untouched: none of this changes `ScratchGround.Ui` or the Windows apps.

*Built (step 3):* NetWasm compiled the plain `net10.0` browser host with no changes beyond removing `ModuleUrl`
(NWSDK112: an `ImportAsync` whose URL isn't a constant stops the build even when only a custom option reaches it). The
callbacks at mount, the `Span<double>` import and the bundled `scratchground.js` all worked. In headless Chromium at
pixel ratio 1.5 the NetWasm build passed the same run as the .NET build with no console errors, and the canvas was
pixel-identical between the two before the animation started. Published: 1.25 MB (0.32 MB gzipped) against 9.7 MB
(3.7 MB gzipped); start to first frame on localhost about 140 ms against 410 ms. These are rough, unthrottled numbers
from one machine, not step 4.

## Checks before calling it supported

- The headless Chromium run used for the dotnet wasm host, on both builds: clicks, typing (including emoji through the
  text field), paste, wheel, animation, resize, no console errors.
- Download size and start time of each build, and frame time and memory on the demo with the animation running, in a
  real Chrome and Firefox. NetWasm's own benchmarks run outside a browser, so they don't settle this.
- The tests that cover the host's pure code (`BrowserHostTests`) also run against the `net10.0` build.

## Unknowns

1. *Settled:* the current release is 0.17.1 on nuget.org; 0.4.2 was an old template value.
2. *Settled:* NetWasm adopts the plain `net10.0` library, imports included.
3. *Settled:* the two callbacks (two arguments and one) work.
4. Whether a ScratchGround package could ever count as "for use with" NetWasm under its licence. Keeping the NetWasm SDK
   out of every ScratchGround package avoids the question.

## Decisions for you

1. The host change: callbacks at mount (option 1, suggested) or handing exports over (option 2).
2. Adding `net10.0` targets to the core and browser host now, or waiting for NetWasm to support `net11.0`.
3. Whether the NetWasm example lives in this repository (outside the main solution) or in a separate one.
4. Whether NetWasm's compiler licence suits how you plan to ship apps built on it.
