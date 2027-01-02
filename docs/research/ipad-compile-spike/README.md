# Compiling on the iPad: a spike

Research, started 2027-01-02. Not in the solution and not part of any package. It asks whether an iPad can compile and
run ScratchGround apps itself, with no other machine running, while the code is changed elsewhere and pushed to a
branch.

| Folder | What it is |
| --- | --- |
| `Engine` | The compiler, the same on every route: Roslyn, .NET's reference assemblies and source generators, and ScratchGround's build rules, in one process. Reads the simple part of a `.csproj`, follows project references, compiles only what an edit reaches, follows a GitHub branch, puts breakpoints in, packs a web upload. |
| `MsBuild` | MSBuild as a library: restore and build with no second program. |
| `Contract` | `PreviewApp`: the hooks every ScratchGround host has, without a host. |
| `Sample` | A two-project app with a source generator, to compile. |
| `Template` | The web runtime with ScratchGround and no app in it, for the upload. |
| `Web` | The browser route: the page shows the app, a Web Worker compiles it. |
| `Ios` | The native route: an iPhone and iPad app with the compiler inside. |
| `Console` | The same measurements as an ordinary program. |

Two workflows run it: `ipad-compile.yml` builds, `ipad-try.yml` tries each check on a simulated iPad on a Mac of its
own.

## What came out

It can, on both routes, in Apple's iPad simulator on GitHub's Macs. No real iPad has run it yet. Seconds to compile,
the first build and then one edit:

| Code | .NET on a server | Safari, compiler built ahead | Native app |
| --- | --- | --- | --- |
| `Sample` | 1.9, then 0.03 | 5.4, then 0.3 | 2.1, then 0.03 to 0.1 |
| ScratchGround's core and Kit, 20,149 lines | 4, then 1.5 to 1.8 | 15, then 4 to 6 | 5.3, then 2.2 to 2.9 |

- **Changes while it runs:** the new build takes the old one's place and its state. A mistake is listed with file and
  line, and the last good build stays up.
- **Breakpoints:** the native app stops at a line, shows the values, steps and goes on, and its own screen keeps
  working. A web page can't stop, so there it can only note the values.
- **A web upload:** 199 files, made in 0.7 s in the native app. Safari opened them and drew the app.
- **Starting:** Safari took 56 s to get the compiler's runtime going. The native app takes a few seconds.
- **Size:** the web route is 37 MB compressed, of which 11 MB is the shell for uploads. The native app, untrimmed, is
  71 MB zipped and 249 MB installed.
- **MSBuild as a library:** on a server it restored, built and even published a web app (17 s) without starting
  another program. In the native app it restores, runs every step and the compiler, and reports errors, but the
  compiler doesn't recognise the source generators yet. The app's own Roslyn beside the SDK's is the first suspect.

## Things worth knowing

- .NET on iOS runs new code in its interpreter. Native AOT has none, so the previewing app must not be built with it,
  and nothing may be trimmed.
- In the browser there's only one thread. Roslyn's own threads have to be off, and a portable PDB can't be made,
  because hashing its sources waits on another thread.
- Builds unload again on iOS's runtime. In the browser they don't (20 of 20 stayed), so start the preview's frame over
  now and then.
- On iOS `Environment.GetCommandLineArgs()` lacks the app's arguments. `NSProcessInfo` has them.
- The page that shows the app should load a plain runtime, not the compiler's 60 MB one a second time.
- MSBuild's compile task can be subclassed to call the compiler in place. The web SDK's tasks that ask for
  `TaskHostFactory` have to be registered again without it, and the native relink has to be off.
- What MSBuild needs on iOS: the SDK's assemblies with their machine code taken out (`il-only.cs`), no `.deps.json`
  beside its tasks, and `Utf8Output` off. When a task won't load it hides the reason and looks for a helper program.
- A simulated iPad sets itself up for a minute after it starts. Timings from that minute were ten times too long.
- One of GitHub's Macs can't build the app and then simulate an iPad: memory runs out and the log is lost.
