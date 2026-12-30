# ScratchGround.Automation

Lets tests and tools read a running ScratchGround app: which elements are on screen, where they are, their text and
their actions. Attach it once, in debug and test builds:

```csharp
var canvas = new MyCanvas("app");
await canvas.MountAsync();
#if DEBUG
await UiAutomation.AttachAsync(canvas);
#endif
```

```xml
<PackageReference Include="ScratchGround.Automation" Version="0.3.0" Condition="'$(Configuration)' == 'Debug'" />
```

A Release build that still references the package fails with SGAUTO01. To test a Release build, pass
`-p:UiAutomation=true`.

In a browser, the page's own scripts can then ask for the frame. `ScratchGround.Testing.Browser` does that for you. See
[docs/testing.md](https://github.com/hovrawl/ScratchGround/blob/main/docs/testing.md).
