# ScratchGround.Designer

A visual tool for making ScratchGround apps. Lay out a scene with a live preview from the real layout engine, bind it
to your C# models, design shapes and animations, and save it as C# that uses `ScratchGround.Ui`, or open your app's
`.csproj` and edit its scenes and `[UiWidget]` methods in place.

```powershell
dotnet run --project ScratchGround.Designer
```

It is a Windows app built on `ScratchGround.Ui` itself, so it is also a large worked example of the library. The
engine (everything but the window) lives in [ScratchGround.Designer.Core](../ScratchGround.Designer.Core/), which the
browser Designer shares; this project is the Windows shell around it.

| Area | Where |
| --- | --- |
| The Windows window: file dialogs, moving and maximising, the clipboard | `DesignerWindow.cs`, `WindowState.cs` |
| Windows input to the core's `UiInputEvent` | `DesignerInput.cs` |
| Scene and editing | `../ScratchGround.Designer.Core/DesignerScene.cs`, `DesignerEditing.cs` |
| Scene document and model binding | `Model/` |
| The rest, all in the core: | |
| Live preview (layout, interaction rules, compiled widgets) | `Preview/` |
| Opening a `.csproj`, scanning for `[UiWidget]`, `[UiScene]` and other attributes | `Project/`, `Widgets/` |
| Shape Studio and Animation Studio | `Shapes/`, `Animation/` |
| `.sgscene.json` files and C# code generation, write-back | `Persistence/`, `CodeGen/` |

> **Warning:** Live preview runs your project's code inside the Designer, and Direct AST Rewrite replaces the whole
> body of the method it writes. Use it on code you trust, with your changes committed.

Full guide: [The Designer](../docs/designer.md).
