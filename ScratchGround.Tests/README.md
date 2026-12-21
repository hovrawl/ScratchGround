# ScratchGround.Tests

xUnit tests for `ScratchGround.Ui`, its build rules, the Designer and the example apps' scene and model logic.

```powershell
dotnet test ScratchGround.slnx
```

| Area | Examples |
| --- | --- |
| Layout (sizing, wrapping, floating, clipping, scrolling, capacity) | `ClayLayoutTests.cs`, `FitSizingEdgeTests.cs`, `FitWrappedLayoutTests.cs`, `ClipScrollTests.cs` |
| Overflow finding and responsive layout | `LayoutOverflowTests.cs`, `DemoSceneResponsiveTests.cs` (with `ApproximateTextMeasurer.cs`), `DesignerSizesPanelTests.cs` |
| Text and editing | `TextRunsTests.cs`, `TextEditorTests.cs`, `TextBufferTests.cs`, `WordSelectionTests.cs`, `WordDeletionTests.cs` |
| Build rules SGUI001–SGUI007 | `UiLayoutAnalyzerTests.cs`, `UiValueAnalyzerTests.cs` |
| Designer code generation and compile-and-run checks | `DesignerCompileAndExecuteTests.cs`, `RoslynCompileHarness.cs` |
| Example apps | `Emoter/`, Dock, Visualiser and Library tests |

Layout tests run anywhere .NET 11 runs, since layout has no native code. `LayoutPassReferenceTests` checks the
layout pass against the managed Clay port (`Reference/ClayReferenceLayout.cs`, the adapter the pass replaced) over
thousands of generated descriptions. Tests that create a window or
call WIC, DirectWrite or named Windows events only pass on Windows. Two tests are opt-in: set
`SCRATCH_LIBRARY_SAMPLE` (an `.lcpl` file) or `SCRATCHGROUND_NETCOREDBG` (the `netcoredbg` path) to run them.

`AnalysisFixtures/` holds small projects that the Visualiser's analysis tests load. The analyzer is not attached to
this project by `Directory.Build.targets`, because some tests build deliberately broken layouts.
