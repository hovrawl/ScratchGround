# ScratchGround.Ui

A Windows UI library for .NET: you describe your interface from your app's state each frame, and the library lays it
out (with the managed Clay engine), draws it with Direct2D, DirectWrite and DirectComposition, and hands input back to
you. It removes the Win32 and rendering boilerplate and leaves state, focus, input meaning and widgets to your app.

- Target: `net11.0-windows` (Windows 10/11, x64). Native AOT and trimming safe.
- This package is the Windows host. It depends on `ScratchGround.Ui.Core`, the platform-neutral core (descriptions,
  layout, presentation, draw commands, text editing), which comes with it; apps reference only this package. All types
  are in the `ScratchGround` namespace either way.
- Package feed: `https://nuget.pkg.github.com/hovrawl/index.json` (GitHub Packages; reading needs a token with
  `read:packages`).
- Includes the API docs for IntelliSense, and (through `ScratchGround.Ui.Core`) the SGUI build rules, which turn layouts that would crash at runtime into
  build errors.

## Install

```xml
<PackageReference Include="ScratchGround.Ui" Version="0.2.0" />
```

[Getting started](https://github.com/hovrawl/ScratchGround/blob/main/docs/getting-started.md) walks through the feed, the DPI manifest and a first window.

## A first window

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
    private int clicks;

    public HelloWindow() : base(CreateOptions())
    {
    }

    private static WindowsUiHostOptions CreateOptions()
    {
        WindowsMonitorInfo monitor = WindowsUiHost.CursorMonitor;
        PixelSize size = WindowsUiGeometry.ToPixels(420, 220, monitor.Dpi);
        return new WindowsUiHostOptions("Hello", WindowsUiGeometry.CenteredWithin(monitor.WorkArea, size));
    }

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
                   Background = new ElementBackground(new DrawColor(0.09f, 0.10f, 0.13f), 12)
               }))
        {
            using (ui.OpenElement("count", new ElementOptions
                   {
                       Layout = new ElementLayout(Padding: 10),
                       Background = new ElementBackground(new DrawColor(0.20f, 0.36f, 0.70f), 6),
                       Text = new ElementText($"Clicked {clicks} times", Body, new DrawColor(1, 1, 1)),
                       Interaction = new ElementInteraction("count", Radius: 6)
                   }))
            {
            }
        }

        return ui.Complete();
    }

    protected override void OnActivate(ArrangedElement element)
    {
        if (element.Options.Interaction?.Action == "count")
        {
            clicks++;
        }
    }
}
```

## What the library does and what your app does

| The library | Your app |
| --- | --- |
| Describing elements (`UiBuilder`, `ElementOptions`) and laying them out (`ClayLayoutAdapter`) | Domain state, and which elements to describe from it |
| Text measuring, shaping, wrapping and drawing; a reusable `TextEditor` | Focus, tab order and what each key or click means |
| Drawing commands, hit-testing, cursors, clipping and scrolling arithmetic | Widgets: a button or list is a plain method that describes elements |
| Animation maths (`ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve`) and DirectComposition surface animation | When things animate and how |
| A borderless Win32 window, message pump, DPI-aware geometry, input, hotkeys, dialogs, clipboard, image decoding, file drops | Window placement, moving and resizing |

## Watch out for

- Everything runs on the thread that created the window. From a worker, call `Host.PostInvalidate()`.
- An exception in `Describe` or a hook closes the window and is rethrown from `Run`. The SGUI rules catch most layout
  mistakes at build time; [What can go wrong](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/pitfalls.md) lists the rest.
- Ship a PerMonitorV2 `app.manifest`; the window doesn't follow DPI changes by itself.
- Not implemented: IME composition, UI Automation (accessibility), hosting inside another app's window.

## Documentation

- [Getting started](https://github.com/hovrawl/ScratchGround/blob/main/docs/getting-started.md)
- [How it works](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/concepts.md), [Describing UI](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/describing-ui.md),
  [Text and editing](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/text-and-editing.md), [Animation](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/animation-and-presentation.md),
  [The Windows host](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/windows-host.md), [Drawing](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/drawing-and-custom-aspects.md)
- [What can go wrong](https://github.com/hovrawl/ScratchGround/blob/main/docs/ui/pitfalls.md) and [Build rules](https://github.com/hovrawl/ScratchGround/blob/main/docs/analyzers.md)
- [Example apps](https://github.com/hovrawl/ScratchGround/blob/main/docs/examples.md) and the [Designer](https://github.com/hovrawl/ScratchGround/blob/main/docs/designer.md)

## Source layout

| Folder | What it holds |
| --- | --- |
| `Authoring/` | `UiBuilder`, `ElementOptions` and the element records, `ElementAddress`, `ScrollArea`, Designer attributes |
| `Layout/` | `ClayLayoutAdapter` and `LayoutCapacity` |
| `Presentation/` | `ElementFrame`, `ArrangedElement`, `ElementPresentation` |
| `Rendering/` | Drawing commands, `ElementAspectRenderer`, `PixelImage`, shared textures |
| `Text/` | `TextStyle`, `TextRuns`, `TextEditor` and its models |
| `Animation/` | Transitions, keyframe curves, easing |
| `Windows/` | `WindowsUiWindow`, `WindowsUiHost`, input, geometry, Direct2D/DirectWrite/DirectComposition, clipboard, images |
