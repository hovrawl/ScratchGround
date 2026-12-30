# ScratchGround.Automation

Lets tests and tools read and use a running ScratchGround app. Attach it once, in debug and test builds: a canvas after
`MountAsync`, a window in `OnStarted`.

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

In a browser, the page's own scripts can then ask what is on the canvas, which is how `ScratchGround.Testing.Browser` finds
elements. When the page's address or an environment variable names a tool on this computer, the app also connects to it;
that is how `ScratchGround.Mcp` uses it. Otherwise nothing is opened.

A Release build that still references the package fails with SGAUTO01. To test a Release build, pass
`-p:UiAutomation=true`. Guides: [tests](https://github.com/hovrawl/ScratchGround/blob/main/docs/testing.md),
[assistants](https://github.com/hovrawl/ScratchGround/blob/main/docs/mcp.md).
