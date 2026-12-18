# ScratchGround.Visualiser

An example app for ScratchGround.Ui. It references the library as a project, so it always builds against
the library in the same commit; your own app would use the `ScratchGround.Ui` package and the same code.

A program-flow visualiser for C# code (its window is titled "CodeVis"). Load a `.csproj`, `.sln` or `.slnx`, or a
folder, and it analyses the code with Roslyn, then shows methods as a graph you can pan, zoom and expand, with source
excerpts and details beside it. **Simulate** walks a method's possible paths with branch assumptions. **Real** launches
a prebuilt target under an external `netcoredbg` debug adapter, after you review the launch and give consent, and shows
breakpoints, threads and stack frames with step and continue controls.

```powershell
dotnet run --project Apps\ScratchGround.Visualiser
```

The app starts on built-in sample graphs. Mouse wheel pans the graph, Shift + wheel pans sideways, and Ctrl + wheel
zooms at the pointer.

> **Warning:** Loading a project runs MSBuild evaluation, which can run build tasks and source generators from that
> project. Load only code you trust. Loading needs an installed .NET SDK; the Real view needs `netcoredbg` installed
> separately.

| Feature | Where to look |
| --- | --- |
| A custom title bar: dragging the window by its header, minimise, maximise to the monitor's work area, close | `VisualiserWindow.cs`, `WindowState.cs` |
| Native file and folder dialogs (`Host.ShowOpenFileDialog`, `Host.ShowFolderDialog`) | `VisualiserWindow.cs` |
| Drawing a large custom canvas with `DrawCommand`s added in `PresentFrame`, each tagged with a `DrawCommandSource` | `Canvas/GraphPresenter.cs` |
| Pan and zoom with a camera, and pointer-to-canvas mapping | `Canvas/CanvasCamera.cs`, `Canvas/CanvasInteraction.cs` |
| Scrolling panels by translating a subtree with `ElementPresentation.TranslateSubtree` inside a clip | `VisualiserScene.PresentFrame` |
| An app-drawn dropdown popup, clipped with `PushClipCommand`, with pages | `VisualiserScene.cs` (popup drawing) |
| Background work (Roslyn analysis, the debug adapter) that hands results to the UI thread through a queue the UI drains | `Analysis/AnalysisSession.cs`, `Runtime/RuntimeSession.cs` |
| Text editing in the app's fields | `VisualiserEditing.cs` |
| Owning and disposing app resources with `DisposeApplicationResources` | `VisualiserWindow.cs` |

The Visualiser is not set up for Native AOT publishing; it loads projects with Roslyn workspaces and MSBuild.

More example apps: [Example apps](../../docs/examples.md#scratchgroundvisualiser).
