# ScratchGround.Designer.Core

The Designer's engine, shared by the desktop Designer ([ScratchGround.Designer](../ScratchGround.Designer/)) and the
browser Designer. It is a `net11.0` library on `ScratchGround.Ui.Core` with no platform calls, so it runs wherever a
host can draw a `UiBuilder` description and send `UiInputEvent` input.

| Area | Folder |
| --- | --- |
| The Designer scene (shell layout, panels, input) and its text fields | `DesignerScene.cs`, `DesignerEditing.cs` |
| Scene document and model binding | `Model/` |
| Live preview (layout, interaction rules, compiled widgets) | `Preview/` |
| Preview runtime state, animation sampling, surface animation | `Runtime/` |
| Opening a `.csproj`, scanning for `[UiWidget]`, `[UiScene]` and other attributes, write-back | `Project/`, `Widgets/` |
| Shape Studio and Animation Studio | `Shapes/`, `Animation/` |
| `.sgscene.json` files, recent projects, C# code generation | `Persistence/`, `CodeGen/` |
| A project copied from elsewhere: what changed since, Git blob IDs, a line diff | `Sync/` |
| The code editor: listing a project's C# files, the syntax check, reading and writing a file in its own line endings | `Source/`, `DesignerScene.Source.cs` |

What a shell supplies:

- **Input** as the core's `UiInputEvent` (positions in DIPs). The desktop Designer converts Windows input in
  `DesignerInput`.
- **Window actions** (close, minimise, maximise, the file pickers) by handling those actions in its own `OnActivate`
  and passing the rest to `DesignerScene.Activate`. Dragging the title bar calls the shell's move callback with a
  delta in DIPs; a shell with no window to move passes none.
- **A clipboard** as an `ITextClipboard`, or none.
- **What to do after a code file is saved**, if anything, through `DesignerScene.SourceFileSaved` (the browser sends
  it to the agent).
- **Its own ways to open a project**, if any, as `openProjectActions`: the welcome screen shows them in place of
  Open Project (.csproj) (the browser's Open from GitHub and Open from the Designer agent).
- **Its own buttons**, if any, as `DesignerShellAction`s on the top bar (the browser's Commit), handled in its own
  activation hook.

Files are read and written with `System.IO`, so the desktop Designer works on the disk as before. Roslyn is used for
syntax only (importing scenes, shapes and widgets, and checking code before it is written); nothing is compiled here.
Loading a project's built assembly for live widgets (`Project/LiveProjectAssemblyHost.cs`) and watching its folder
(`Project/ProjectFileWatcher.cs`) are in the core too, because the scene drives them; a shell that can't use them turns
them off.

The surface animation preview samples the Designer's own copy of the Windows host's surface animation types
(`Runtime/PreviewSurfaceAnimation.cs`), so the core needs no Windows host. Generated code still targets
`WindowsUiSurfaceAnimation`.
