# Getting started with ScratchGround.Ui

This page takes you from an empty folder to a running window built on the `ScratchGround.Ui` package. It takes about
ten minutes. Read [How ScratchGround.Ui works](ui/concepts.md) next.

## What you need

- Windows 10 or 11, x64. The library draws with Direct2D, DirectWrite and DirectComposition and only runs on Windows.
- The .NET 11 SDK.
- A GitHub personal access token with the `read:packages` scope. The package and its layout dependency
  (`Hovrawl.Clay.Net`) are published to the hovrawl GitHub Packages feed, and GitHub Packages asks for a token even
  to read.

## 1. Create the project

```powershell
dotnet new console -n HelloScratch
cd HelloScratch
```

Replace `HelloScratch.csproj` with:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net11.0-windows</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <ApplicationManifest>app.manifest</ApplicationManifest>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="ScratchGround.Ui" Version="0.1.0" />
  </ItemGroup>

</Project>
```

`WinExe` stops a console window opening next to yours. Use the newest published version in place of `0.1.0`.

## 2. Add the package feed

Add a `nuget.config` next to the project (or in a folder above it):

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <add key="github-hovrawl" value="https://nuget.pkg.github.com/hovrawl/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
    <packageSource key="github-hovrawl">
      <package pattern="Hovrawl.*" />
      <package pattern="ScratchGround.*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

Then store your token for that feed once (it is kept in your user-level NuGet config, not in the project):

```powershell
dotnet nuget update source github-hovrawl --username <your GitHub user> --password <token> --store-password-in-clear-text
```

> **Warning:** Don't commit a token in a project's `nuget.config`. Keep it in your user config as above, or in an
> environment variable for CI (the repository's `.github/workflows/publish-ui.yml` shows the CI version).

## 3. Add the DPI manifest

Add `app.manifest` next to the project so Windows gives the window real per-monitor DPI:

```xml
<?xml version="1.0" encoding="utf-8"?>
<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0">
  <assemblyIdentity version="1.0.0.0" name="HelloScratch" />
  <application xmlns="urn:schemas-microsoft-com:asm.v3">
    <windowsSettings>
      <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
      <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2,PerMonitor</dpiAwareness>
    </windowsSettings>
  </application>
</assembly>
```

> **Warning:** Without it, Windows reports 96 DPI everywhere and stretches the window as a bitmap, so text looks
> blurry on high-DPI screens.

## 4. Write the window

Replace `Program.cs` with:

```csharp
using ScratchGround;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        using var window = new HelloWindow();
        return window.Run();
    }
}

internal sealed class HelloWindow : WindowsUiWindow
{
    private static readonly TextStyle Body = new("Segoe UI", 16);
    private static readonly DrawColor Panel = new(0.09f, 0.10f, 0.13f);
    private static readonly DrawColor Button = new(0.20f, 0.36f, 0.70f);
    private static readonly DrawColor Ink = new(0.94f, 0.95f, 0.97f);

    private int clicks;

    public HelloWindow() : base(CreateOptions())
    {
    }

    // The window is borderless and placed by the app: here, centred on the monitor under the cursor.
    private static WindowsUiHostOptions CreateOptions()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize size = WindowsUiGeometry.ToPixels(420, 220, monitor.Dpi);
        return new WindowsUiHostOptions("Hello ScratchGround", WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size));
    }

    // Called for every redraw: describe the whole UI from your state.
    protected override IReadOnlyList<ElementDescription> Describe(ITextLayoutMeasurer layout)
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 24, Gap: 16)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new ElementBackground(Panel, 12)
               }))
        {
            using (ui.OpenElement("title", new ElementOptions
                   {
                       Text = new ElementText($"Clicked {clicks} times", Body, Ink)
                   }))
            {
            }

            using (ui.OpenElement("buttons", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                   }))
            {
                DescribeButton(ui, "count", "Click me");
                DescribeButton(ui, "close", "Close");
            }
        }

        return ui.Complete();
    }

    // A plain method is all a "widget" needs to be.
    private static void DescribeButton(UiBuilder ui, string id, string label)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(Padding: 10),
                   Background = new ElementBackground(Button, 6),
                   Text = new ElementText(label, Body, Ink),
                   Interaction = new ElementInteraction(id, Radius: 6),
                   Cursor = UiCursor.Pointer
               }))
        {
        }
    }

    // A click on an interactive element: change state, and the host redraws.
    protected override void OnActivate(ArrangedElement element)
    {
        switch (element.Options.Interaction?.Action)
        {
            case "count":
                clicks++;
                break;
            case "close":
                Host.Close();
                break;
        }
    }

    protected override bool OnInput(WindowsUiInputEvent input)
    {
        if (input is { Kind: WindowsUiInputKind.KeyDown, Key: WindowsUiKey.Escape })
        {
            Host.Close();
        }

        return false;
    }
}
```

## 5. Build and run

```powershell
dotnet run
```

You get a dark rounded panel with a counter and two buttons; Escape or Close ends the app.

The package also adds the ScratchGround build rules to your project. Try one: add a child element inside the
`title` element above and build. You get `error SGUI002: Text-bearing element 'title' must be a leaf...` instead of an
exception the first time the window draws. [Build rules](analyzers.md) lists them all.

## What the package gives you

| In the package | What it does |
| --- | --- |
| `lib/net11.0-windows/ScratchGround.Ui.dll` | The library. |
| `ScratchGround.Ui.xml` | The API docs IntelliSense shows as you type. |
| `analyzers/dotnet/cs/ScratchGround.Ui.Analyzers.dll` | Build rules SGUI001–SGUI007, which turn layouts that would throw at runtime into build errors. |
| Dependency `Hovrawl.Clay.Net` | The managed C# port of the Clay layout engine. Nothing native to ship. |

## Things to know before you go further

- **Everything is on one thread.** Construct, run and dispose the window on the same `[STAThread]` thread. From a
  worker, change your state and call `Host.PostInvalidate()`; never touch the host from another thread.
- **An exception in `Describe` or any hook closes the window.** `Run` rethrows it. Most layout mistakes are caught at
  build time by the SGUI rules; [What can go wrong](ui/pitfalls.md) lists the rest.
- **The app owns behaviour.** The library has no buttons, lists or focus manager. You keep state, decide focus and
  what input means, and describe the UI from that state. The [example apps](examples.md) show the patterns.
- **The window is borderless and app-placed.** There is no title bar, move, resize or snap unless you build them
  (see [The Windows host](ui/windows-host.md)). It is topmost by default; pass `topmost: false` for an ordinary window.
- **Big screens:** a window holds 511 elements by default. Set `LayoutCapacity` on `WindowsUiHostOptions` for more:
  `new WindowsUiHostOptions(...) { LayoutCapacity = LayoutCapacity.Large }`.

## Using the library from source instead

The Passenger Scratch and HomeSpace apps use the ScratchGround repository as a git submodule and reference
`ScratchGround.Ui/ScratchGround.Ui.csproj` directly. A project reference does not bring the build rules along, so add
the analyzer project too:

```xml
<ItemGroup>
  <ProjectReference Include="external\ScratchGround\ScratchGround.Ui\ScratchGround.Ui.csproj" />
  <ProjectReference Include="external\ScratchGround\ScratchGround.Ui.Analyzers\ScratchGround.Ui.Analyzers.csproj"
                    OutputItemType="Analyzer"
                    ReferenceOutputAssembly="false" />
</ItemGroup>
```

## Native AOT

`ScratchGround.Ui` is trimming- and AOT-safe. Add `<PublishAot>true</PublishAot>` and publish for `win-x64`:

```powershell
dotnet publish -c Release -r win-x64
```

The Dock, Emoter and Consumer example apps publish this way (see `publish.ps1` in the repository).
