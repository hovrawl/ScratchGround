# ScratchGround.Tests

xUnit tests for `ScratchGround.Ui`, its build rules and the Designer. The example apps' tests moved with the apps to
ScratchGround.Apps.

```powershell
dotnet test ScratchGround.slnx
```

| Area | Examples |
| --- | --- |
| Layout (sizing, wrapping, floating, clipping, scrolling, capacity) | `ClayLayoutTests.cs`, `FitSizingEdgeTests.cs`, `FitWrappedLayoutTests.cs`, `ClipScrollTests.cs` |
| Overflow finding and responsive layout | `LayoutOverflowTests.cs`, `DemoSceneResponsiveTests.cs` (with `ApproximateTextMeasurer.cs`), `DesignerSizesPanelTests.cs` |
| Text and editing | `TextRunsTests.cs`, `TextEditorTests.cs`, `TextBufferTests.cs`, `WordSelectionTests.cs`, `WordDeletionTests.cs` |
| Build rules SGUI002–SGUI012 | `UiLayoutAnalyzerTests.cs`, `UiValueAnalyzerTests.cs` |
| Designer code generation and compile-and-run checks | `DesignerCompileAndExecuteTests.cs`, `RoslynCompileHarness.cs` |
| The Dock fixture (`Fixtures/ScratchGround.Dock`) | `DockInteractionTests.cs`, `DockLayoutTests.cs`, `DockVisibilityTests.cs` |

Layout tests run anywhere .NET 11 runs, since layout has no native code. `LayoutPassReferenceTests` checks the
layout pass against the managed Clay port (`Reference/ClayReferenceLayout.cs`, the adapter the pass replaced) over
thousands of generated descriptions. Tests that create a window or
call WIC, DirectWrite or named Windows events only pass on Windows.

Tests that use an app through its input, from the press to the frame, belong in `ScratchGround.Testing.Tests`, which runs
on any system.

`DesignerFixtures/` holds a copy of the e-book app's Windows project that the Designer's project tests open. The
analyzer is not attached to this project by `Directory.Build.targets`, because some tests build deliberately broken layouts.
