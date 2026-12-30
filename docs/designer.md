# ScratchGround Designer

ScratchGround Designer is a desktop tool for building ScratchGround screens visually and turning them into C#. Read
this page when you want to lay out a scene with a live preview, wire it to your own models, widgets, shapes and
animations, and write the result back into your app's project.

The Designer is built on `ScratchGround.Ui` itself and uses the same layout pass as your app, so what you see on its
canvas is laid out by the same code that runs at runtime. It is a tool in the ScratchGround repository, not part of the
`ScratchGround.Ui` NuGet package. Your app only needs the package; the attributes the Designer reads ship in the
package and do nothing at runtime.

## Run it

The Designer is a Windows app (`ScratchGround.Designer`) around a platform-neutral engine
(`ScratchGround.Designer.Core`), which the browser Designer shares (see [In the browser](#in-the-browser)). From the
root of a ScratchGround repository clone, on Windows:

```powershell
dotnet run --project ScratchGround.Designer
```

It opens a 1280 x 780 DIP window on the monitor under the mouse, on a welcome screen with four ways to start:

| Welcome action | What it does |
| --- | --- |
| Open a project | Scans your app's project and opens its scenes, models, widgets, shapes and animations. |
| Open a scene | Opens a saved design file on its own, with no project. |
| Start blank | Starts an empty artboard. |
| Look at the sample | Opens a sample scene with states, rules and an overlay, useful for trying the tool. |

Recent projects are listed beside them and kept in
`%LOCALAPPDATA%\ScratchGround.Designer\recent-projects.json`. The `Home` button returns to the welcome screen.

## The workspace

The title bar shows the scene name, with an `*` when there are unsaved changes. Its buttons are `Undo`, `Redo`, `Open`,
`Save`, `Design` / `Preview`, and the artboard's size, which opens the Sizes panel.

The middle of the window is the canvas: your scene drawn on an artboard. Panels dock on the left and right, and you
switch between them with tabs:

| Tab | Panel | Default side |
| --- | --- | --- |
| Tree | Hierarchy: the element tree, with add, duplicate, move and delete buttons and component templates | Left |
| Project | The open project: scenes, models, actions, shapes, animations, write-back settings | Left |
| Widgets | Templates and the `[UiWidget]` methods found in your project | Left |
| Actions | Named actions, their arguments, and which element uses each | Left |
| Inspect | Inspector: layout, background, border, text, binding and interaction of the selected element | Right |
| Data | Sample data: values for widget nodes and the scene's bound model | Right |
| Animate | Animation tracks, curves and keyframes | Right |
| Shapes | Vector shapes | Right |
| Code | Generated C# preview, copy and export | Right |
| Sizes | Phone, tablet and desktop artboard sizes, and what doesn't fit at them | Left |
| Style | Painted UI of your own, and the colours and sizes it shares | Right |

Right-click a panel tab to move that panel to the other side.

## Light and dark

The button at the right of the top bar (a screen, a sun or a moon) opens a menu with `System`, `Light` and `Dark`.
`System` is the default: the Designer follows Windows' or the browser's light or dark setting and changes with it. The
choice is remembered, in `%LOCALAPPDATA%\ScratchGround.Designer\settings.json` on the desktop and in the browser's
storage on the web.

The theme is only the Designer's own. The artboard always shows your scene in its own colours.

Every button is painted with [ScratchGround.Style](style.md) in one soft finish, from its own colour (`DesignerPaint`).
Blue is the one to press next, or the tab or setting that is on; a setting that is on is painted pushed in.

## Smaller screens

The side panels narrow on windows under 1280 wide and again under 1000, and a few transport buttons step aside.
`<<` and `>>` in a side panel's header collapse it to a strip of its tabs, giving the preview the room; `>>`/`<<` at the
top of the strip, or any tab on it, opens it again.

Drag the edge between a side panel and the canvas (the short line halfway down) to make the panel wider or narrower,
from 200 wide up to 40% of the window. Pressing that edge twice in quick succession puts the panel back to its usual
width. Both work with a mouse, a pen or a finger.

### Portrait

When the window or page is taller than it is wide (an iPad held upright, a phone), the Designer switches to a portrait
layout, and back again when it's turned. The canvas fills the top, and every side panel shares one sheet below it, with
a tab for each panel from both sides.

- Drag the grip along the sheet's top edge to make the sheet taller or shorter; the canvas always keeps some room.
  Tap the grip, or the chevron in a panel's header, to hide the sheet down to its tabs; tap a tab or the grip to bring it back.
  Dragging the grip well down hides it too.
- Only the panel in the sheet is open, so what the canvas area shows (the Shape Studio, the code editor) follows the
  tab that's picked. Turned back to landscape, each side's panel is open again.
- A finger dragging the sheet scrolls it, and flings; the wheel scrolls it too. The hierarchy
  scrolls with the sheet, so to move an element by touch use `Up` and `Dn` (a mouse can still drag rows).
- The top bar leaves out the app's name and the artboard's size. Under 600 wide (a phone) it takes two rows, the
  sheet's tabs wrap, the animation bar keeps play, reset, loop and zoom (turn it, or use a wider page, for the scrub steps and
  `Track`), and the canvas zooms out to fit a scene's artboard the first time it's shown; the percentage button then
  fits the artboard instead of going back to 100%.
- The welcome screen stacks its two cards.

## Mouse and keyboard

| Input | Effect |
| --- | --- |
| Click an element on the canvas (Design mode) | Selects it in the hierarchy and inspector. |
| Click an element on the canvas (Preview mode) | Runs its action against the scene's states and rules. |
| Drag on the canvas, with a mouse or a finger | Pans the canvas once the press has moved a few pixels, so a tap still selects or clicks. In Design mode the press selects what's under it first; in Preview mode a press on something with an action runs the action instead of panning. |
| Middle-button drag on the canvas | Pans straight away, even over an element. |
| Two fingers on the canvas | Pinch or spread to zoom about the point between them; move them together to pan. A trackpad pinch zooms too. |
| A finger on the canvas (Design mode) | Selects when it lifts without having moved, so a pan or a pinch doesn't change the selection. |
| Mouse wheel over the canvas | Pans up and down. |
| Shift + wheel, or horizontal wheel | Pans left and right. |
| Ctrl + wheel over the canvas | Zooms in and out about the pointer, 12% a notch (less for a trackpad's small steps). The `+` and `-` buttons zoom too; the percentage button resets to 100%. |
| Mouse wheel or a finger over a side panel | Scrolls the panel when it is taller than its room. Its header and tabs stay put. |
| Drag a hierarchy row | Moves the element to a new parent or position. Esc cancels the drag. |
| Drag the title bar | Moves the window. |
| Ctrl+Z / Ctrl+Shift+Z / Ctrl+Y | Undo / redo / redo. |
| Ctrl+P | Switches between Design and Preview mode. |
| Ctrl+R | Resets canvas zoom and pan to 100%. |
| Delete | Deletes the selected element. |
| Space | Plays or pauses the scene's animations. |

Inspector text fields apply as you type. Enter or Esc leaves the field. While a text field has focus, keys go to the
field, so Delete and Space edit text instead of acting on the scene.

## Edit a scene

A scene is a tree of elements, each with a layout (direction, width and height as Fit, Grow, Fixed or Percent with
optional min and max, alignment, padding or padding per side, gap, aspect ratio),
and optional background, border, text, editable text, image and click interaction. These map one to one onto
`ElementOptions` in `ScratchGround.Ui`; see [Describing UI](ui/describing-ui.md).

1. In the **Tree** panel, select an element and use `+Ch` (add child), `+Sb` (add sibling), `Dup`, `Up`, `Dn` and
   `Del`. The template buttons add ready-made parts: `+Bar` (toolbar), `+Btn`, `+Card`, `+Drop` (dropdown overlay),
   `+Mod` (modal overlay). The **Widgets** panel adds `+Input` too.
2. In the **Inspect** panel, set the ID, sizes, padding, gap, colours (hex), radii and text. The `Width` and
   `Height` buttons cycle a size through Fit, Grow, Fixed and Percent (typed as 0 to 100); Fit, Grow and Percent sizes
   have a minimum and a maximum (0 is none). The `Align` buttons cycle where the children sit, across and then up and
   down, `Shrink when tight` lets the width go below its content, `Aspect` keeps a width-to-height ratio, and
   `Each side` turns on padding per side. Toggle `Fill`, `Border`, `Text`, `Click`, `Input` and `Image` to add or remove
   those parts. `Wrap lines` turns text wrapping on. The scene file, the generated C# and the C# importer all carry these options; a value out of range
   (a max below the min, say) is kept in range in the preview.
3. `Hover` and `Pressed` give the element another look while the pointer is over or pressing it: another fill, or
   another piece when it is painted. Press either again to take it off. The app needs `Click` on for the element to
   notice the pointer.
4. `State` adds a true/false state, and `Popup` adds an overlay anchored to the selected element. Overlays are shown
   when their state condition holds.

The Designer lays out the artboard with `UiLayout` on every change. When the scene breaks a layout rule, the
canvas shows a "Preview layout error" banner with the library's message instead of the scene, and the Designer keeps
running. Fix the element and the preview returns.

> **Warning:** The Designer does not stop you from building every layout that fails at runtime. The banner catches
> them in the preview, and the build rules catch them in the generated C#. Watch for these in particular:
>
> - Padding and gap must be whole numbers. The inspector accepts `6.5`; layout then throws (rule SGUI005).
> - An element with text must be a leaf. `+Ch` on a text element, or `Bind` on an element that has children, gives
>   it both (rule SGUI002).
> - A clickable element needs an ID. Clearing the ID of an element with `Click` on makes it anonymous (rule SGUI003).
>
> See [Pitfalls](ui/pitfalls.md) for the full list and [Build rules](analyzers.md) for what each rule checks.

The Designer does refuse two mistakes outright: a sibling ID that is already used, and an ID containing `/`. The
status bar says why.

## Sizes and overflow

The **Sizes** panel checks how the scene fits at common screen sizes:

- Its size buttons set the artboard to a small phone (320 x 640), a phone (390 x 844), a phone on its side
  (844 x 390), a tablet (820 x 1180) or a desktop (1280 x 800). `Rotate` swaps the artboard's width and height.
- In Design mode the canvas outlines content that doesn't fit: red where it is drawn past its container's edge, amber
  where a container cuts it off without scrolling. The outlines are drawn outside the artboard too, so you can see where
  content runs. `Outlines` turns them off.
- `Check all` lays the scene out at every size without drawing it and marks each size as fitting or with its counts.
- Under the current size, each finding names the element, how far it doesn't fit and its container. Click one to select
  the element.

The panel uses `ElementFrame.FindOverflow()` on the artboard's resting layout, so it sees what an app's tests would.
Live widgets from your project see the artboard's size in `ui.Viewport`, and `Check all` describes the scene again
at each size, so a widget that switches layout at a width is checked in the layout it shows there.
Overlays aren't checked. See [responsive layout](ui/responsive-layout.md) for why content gets cut off and the rules that
keep it fitting.

## Preview mode

Switch to **Preview** (button or Ctrl+P) to try the scene. Clicking an element with an action runs the scene's rules:
each rule toggles, sets or cycles a state when its action fires. Elements and overlays whose visibility depends on a
state appear and disappear, hover and press overrides show, and animations tied to states retarget. `Rst` resets all
states and animations.

Rules come from the starter sample, the dropdown and modal templates (which add a toggle rule and a close rule), and
from code the Designer imports. In Design mode you can still flip a state by hand from the states list to see how the
scene looks in each state.

## Open your app's project

Choose **Open a project** on the welcome screen or in the **Project** panel. The Designer reads
your C# source with Roslyn (syntax only, without building) and lists:

| What | How the Designer finds it |
| --- | --- |
| Scenes and views | A class with a `Describe` method that returns `ElementDescription`s, or a class or method marked `[UiScene]` or `[UiView]`. A `WindowsUiWindow` subclass counts when its own `Describe` builds UI with `UiBuilder`. |
| Windows | Classes that derive from `WindowsUiWindow`. |
| Models | Records, classes and structs with properties, plus anything marked `[UiModel]`. Enums are listed for their values. |
| Widgets | Methods marked `[UiWidget]`, plus helper methods that return `void`, take `UiBuilder` first and use it. |
| Shapes | Types that implement `IElementPaintAspect` or derive from `ElementAspectRenderer`, or carry `[UiShape]`. |
| Animations | Types or members marked `[UiAnimation]`, plus methods and fields of type `ScalarTransition`, `BoundsTransition`, `ScalarKeyframeCurve` or `WindowsUiSurfaceAnimation`. |
| Actions | Constants, fields, properties or methods marked `[UiAction]`, and `static readonly UiAction` members. |
| Design files | Every `*.sgscene.json` in the project folder. |

`bin`, `obj`, `.git` and `.vs` folders are skipped. If the project has exactly one scene, the Designer opens it;
otherwise pick one from the **Project** panel.

When you open a scene, the Designer uses its `.sgscene.json` design file if there is one, because that file holds
everything the Designer knows about the scene. If there is none, it imports the scene's `Describe` method from C#: it
reads `ui.OpenElement(...)` calls with constant options, helper and widget calls, `if`/`else` blocks (as state
conditions) and the body of `foreach` loops. Other statements are skipped, and the status bar reports how many
elements it imported.

`Refresh` rescans the project. `Watch files` (on at first) rescans automatically about 250 ms after a `.cs`, `.csproj`
or `.sgscene.json` file, or your built DLL, changes; the change shows on the Designer's next redraw or input. A rescan
updates the lists, models and live DLL. It does not re-import the scene you have open, so reopen the scene to pick up
edits you made to it outside the Designer.

## Mark your code for the Designer

The Designer finds most things by their shape, but attributes make the intent explicit, give friendly names and
categories, and in some cases are the only way it finds them. They are in the `ScratchGround` namespace and only
tooling reads them; they change nothing at runtime.

| Attribute | Put it on | Effect in the Designer |
| --- | --- | --- |
| `[UiWidget]` | A static helper method that takes `UiBuilder` first | Listed in the Widgets toolbox under its `Category`, with its `Description`. |
| `[UiScene]` | A scene class or describe method | Listed as a scene. `Model` names its model type; `Source` names its `.sgscene.json` file. |
| `[UiView]` | A `WindowsUiWindow`, view class or describe method | Listed as an editable view without a separate scene class. Same `Model` and `Source` options. |
| `[UiModel]` | A model type, or a model field or property on a window or view | Listed as a model, and used as the scene's model when it is on a member. |
| `[UiAction]` | An action constant, `UiAction` field or handler method | Listed in the Actions panel. `[UiAction(typeof(TPayload))]` records the payload type. |
| `[UiShape]` | An `IElementPaintAspect` type | Listed under Project Shapes in the Shape Studio, with its `Category`. |
| `[UiAnimation]` | An animation type, curve factory method, property or field | Listed under Project animations in the Animation Studio. |

### Make a widget the toolbox finds

Write a `static` method that takes `UiBuilder` first and, ideally, a `string id` second, and mark it `[UiWidget]`:

```csharp
using ScratchGround;

namespace MyApp.Widgets;

public static class Badges
{
    private static readonly TextStyle BadgeText = new("Segoe UI", 12, 600);

    [UiWidget("Status badge", Category = "Badges", Description = "A rounded label with a coloured fill.")]
    public static void StatusBadge(UiBuilder ui, string id, string label = "Ready", bool warning = false)
    {
        DrawColor fill = warning ? new DrawColor(0.75f, 0.45f, 0.10f) : new DrawColor(0.18f, 0.34f, 0.62f);
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 6),
            Background = new ElementBackground(fill, 8)
        }))
        {
            using (ui.OpenElement("label", new ElementOptions
            {
                Text = new ElementText(label, BadgeText, new DrawColor(1f, 1f, 1f))
            }))
            {
            }
        }
    }
}
```

What the Designer does with it:

- The toolbox lists **Status badge** under **Badges**. Adding it creates a widget node whose arguments start at the
  parameter defaults (`"Ready"`, `false`).
- A second parameter of type `string` named `id` or `elementId` receives the node's ID, so each instance gets its own
  element ID. Other parameters show up as editable arguments.
- In generated C#, the node becomes a call to `Badges.StatusBadge(ui, ...)` with the node's ID and arguments.
- With a built project and `Live widgets` on, the preview runs your real method. Arguments of type `string`, `bool`,
  `int`, `float`, `double` and enums are converted from the values you type.

> **Warning:** For a live preview the method must be `static` with `UiBuilder` as its first parameter. Instance
> methods and other signatures are still listed, but the preview falls back to reading their source. The preview
> calls your method twice per frame (once to count its elements, once for real), so keep widget methods free of side
> effects.

`Find widgets` in the Widgets panel scans the folder of any `.csproj` or `.cs` file for widgets without
opening the project.

### Save an element as a widget

Select an element and press **Save as a widget** at the bottom of the Inspector. It is written to
`Widgets/<Name>Widget.cs` in your project as a `[UiWidget]` method, painted and laid out as it is, and the scene uses the
widget in its place. Each text in it becomes a parameter with what it says now as its default, so every use can say
something else: they are listed under **In this one** in the Inspector.

A widget with a hover or pressed look takes `bool hovered = false` and `bool pressed = false`, and each use passes them:
`hovered: HoveredElementId == "buy"`. Add such a look while editing inside a widget and its method gets the parameter,
and the use you came from passes it.

An element that depends on its scene in another way can't be saved as a widget yet: one with a condition, a text bound to
the model, a repeat, a shape kept in the scene, or a part with a hover or pressed look of its own (make that part a widget
first).

### Edit a widget's own layout

Select a widget node and choose `Edit inside` to open the widget method itself as a scene. Nested widgets can be
opened in turn; the bar above the canvas shows the path. `Save and back` writes the method body back into its source
file, `Back` discards your changes, and `Save all` saves every open level.

> **Warning:** Saving a widget replaces the whole body of the method with generated code, and adds `[UiWidget]` to a
> helper that did not have it. Logic the importer skipped (anything other than element calls, widget calls, `if` and
> `foreach`) is lost. Commit your work before you save a hand-written widget.

## Bind to your models

In the **Project** panel, `Bind` a model to the scene. The Designer lists the model's properties with sample values you
can edit, so the preview shows realistic data without running your app.

- Select a text element and press `Bind` next to a property, or type the property in the inspector's
  `From property` field. The text shows `Model.<Property>`.
- `From property` also takes a template that mixes text and property names: `{Title} ({Count})`.
- Press `Repeat` next to a collection property with a container selected to make that container repeat its children
  once per item. `For each` names the collection and `Copies` sets how many sample items the preview shows
  (0 to 50). Inside a repeater, `{item.Name}` reads a field of the current item and `{index}` gives its position.
- The **Data** tab holds sample values for the selected widget node and the scene model. `Sample data` in the Project
  panel opens it. `Reset` clears a widget's own values.

In generated C#, a bound scene gets a `[UiModel] public TModel? Model { get; set; }` property, bindings read from it,
and repeaters become `foreach` loops with interpolated strings. Mock values are kept in the `.sgscene.json` file and do
not appear in the C#.

## Actions

The **Actions** panel lists your project's `[UiAction]` actions and the scene's own. Add an action with a name, and
optionally typed arguments (`string`, `int`, `bool`), then assign it to the selected element. Generated code puts the
scene's own actions in a static class such as `HomeActions`:

```csharp
public static class HomeActions
{
    [UiAction]
    public const string Refresh = "refresh";

    [UiAction(typeof(OpenItemArgs))]
    public const string OpenItem = "open-item";
    public sealed record OpenItemArgs(string Item);
}
```

## Shape Studio

The **Shape** panel draws vector shapes that become `IElementPaintAspect` types with an `ElementAspectRenderer`.

- Start from `+Star`, `+Wave` or `+Circle`, or draw with the tools: `Move` (drag points and handles), `+Pt` (add line
  points), `+Curve` (add curve segments) and `+Oval` (add an ellipse layer). `Snap` snaps to the grid.
- Convert the selected segment with `Line`, `Quad`, `Cubic` or `Arc`, and open or close a path with `Close`.
- `Attach` paints the shape on the selected element, `Detach` removes it, and `C#` copies the shape's
  aspect and renderer code.
- Under **In the project**, pressing one of your project's shapes paints it on the selected element (rendered live when
  the DLL is loaded) and its pencil imports a shape file the Studio generated so you can change it.
- `Shape` in the Project panel writes the selected shape to `Shapes/<Name>Aspect.cs` in your project, marked
  `[UiShape]`. An existing file with the same name is overwritten.

> **Warning:** Shapes in the scene's own shape list are also written into the scene's generated C#. A shape you
> brought in with the pencil joins that list, so if you then save the scene into the same namespace as the shape file,
> the aspect type is declared twice and the project does not compile.

`Edit` can read only files in the form the Studio writes; hand-written aspects can be attached but not edited.

## Style Studio

The **Style** panel makes painted UI: a `.sgstyle.json` file holding pieces you draw, and the colours, numbers and
lettering they can share ([style.md](style.md)). It has two views, and the canvas shows what each one edits:

- **Pieces**: painted UI of your own, below.
- **Shared style**: what pieces can follow, and the built-in frames painted with it.

**Undo** and **Redo** go back and forth through the style's changes while the panel is open.

![A slanted piece in the Style panel, with its points on the canvas and its layers in the panel](ui/designer-pieces.png)

### Pieces

A piece is an outline of points with layers of paint ([style.md](style.md#pieces-of-your-own)). **Start from** adds a
copy of a template: a box, button, panel, slanted or notched panel, tab, badge, banner, bar or speech bubble. The copy
is yours to change; nothing ties it to the template. Pick a piece, in the panel or on the canvas, to edit it.

- **Points**: drag one to shape the piece, by whole units. Drag the small dot in the middle of a side to add a point
  there. Tap a point to round it, or to change which side, middle or corner of the piece it is tied to; a line shows
  where that is. A tied point keeps its distance from there at any size, so a slant stays the same slant on a wide
  panel.
- **Size**: the square outside the bottom right corner, or **Width** and **Height**, tries the piece at another size.
  It's the size the piece is drawn at to edit it; an app draws it at any size.
- **Layers** are listed top first. Pick one for its colours and numbers, and to move, hide, copy or remove it.
- **Following the shared style**: type a colour, or press its swatch and pick one of the shared ones. The drop beside a
  number makes it follow the shared style's (the outline, shadow, gloss and so on). Whatever follows changes with the
  shared style; whatever doesn't is the piece's own.

### Painting an element with a piece

In the Inspector, **Painted** sits beside **Fill** and **Border**. It opens a popup of every piece in the project, as
they look, grouped by style: those in the project's `.sgstyle.json` files, and those of the style you are editing, saved
or not. Pick one and the element is drawn with it at its own size, behind its text and children; its fill and border are
turned off, since a square fill would show round any other shape. The picture under the choices opens the popup again,
and the pencil opens the piece in the Style panel.

![The popup of pieces over the Inspector, and a scene with three painted elements](ui/designer-painted.png)

Saving the scene to its project writes the piece as C#:

```csharp
PaintAspects = [GamePieces.Slanted(ui)],
```

`GamePieces.cs`, beside the project file, is written with it. It holds the pieces of `game.sgstyle.json` with a method
for each, so a piece that is gone or renamed is a compile error and not a blank element, and the app needs no file at
run time. Saving the style writes it again.

The project needs a reference to `ScratchGround.Style`, and its host a `StyleAspectRenderer` as its `AspectRenderer` (a
window the Designer generates has one). While either is missing, the Inspector says so under the piece, and saving the
scene asks once whether to add them. The dialog lists each file and what it gets before anything changes:

- the project file references `ScratchGround.Style` the way it references ScratchGround already: as a package of the same
  version (in `Directory.Packages.props` too, where versions are kept there), or as the project beside the one it uses;
- wherever the project makes a `WindowsUiHostOptions` or `BrowserUiHostOptions`, its renderer becomes
  `new StyleAspectRenderer(...)` around the one there, so the app's own aspects still draw.

It changes only the open project. When the window or canvas is made in another one, the dialog says what to set there.

**Hover** and **Pressed** then open the same popup, for a piece that takes this one's place while the mouse is over the
element or it is held down. The pieces swap in place, so nothing around them moves. **Preview** shows them.

```csharp
PaintAspects = [(PressedElementId == "buy" ? GamePieces.ButtonDown(ui) : (HoveredElementId == "buy" ? GamePieces.ButtonLit(ui) : GamePieces.Button(ui)))],
```

A window the Designer generates follows the pointer itself. Anywhere else, pass the scene its input and draw again when it
returns true. The Designer says so once when nothing in the project does:

```csharp
protected override bool OnInput(UiInputEvent input) => scene.TrackPointer(input); // on Windows, input.ToUiInputEvent()
```

By hand, an aspect does the same: see [style.md](style.md#pieces-of-your-own).

### Shared style

- **New** starts with no pieces and the storybook colours. **Save** writes the file it came from, or a new style beside your project
  as `<Project>.sgstyle.json`. **Find** looks for style files again.
- **Style files** lists the `.sgstyle.json` files in your project's repository (the project folder, or the repository
  above it, so a style kept in a content folder is found), leaving out `bin`, `obj` and hidden folders. Pick one to
  open it.
- **Colours**: pick a role (Dark, Green, Fire, Water, Wind, Light, Shadow), then type its light, base and dark tones as
  `#RRGGBB`. The outline colour is shared by every role. The canvas puts the picked role's frames first, and shows one
  button in every role so a change can be compared.
- **Shape, light and sizes**: the outline width, corner radius, chamfer, slant, bevel, gloss, the halftone dots'
  spacing, size and strength, the drop shadow, and the three size classes' heights. Drag a slider,
  or type an exact value beside it. A finger drags sideways, so dragging up or down still scrolls the panel. Values
  outside a field's range are clamped.
- **Lettering** lists the style's lettering sets (each is baked as its own set of glyph pictures). Change a set's name
  and size by typing; its buttons step through the look (`Label`: white with an outline; `Colored`: a role's gradient;
  `Ink`: plain dark), the role a coloured set uses, and its font. `+Lettering` adds a 16 px label in the first font.
  The canvas draws a sample line of each set.
- **Fonts** lists the fonts the style names, with their licence, and the `.ttf` and `.otf` files near the style.
  `Use` adds one: the style keeps its path relative to the style file, so keep fonts in a folder beside it (`fonts/`).
  The licence is read as OFL when an `OFL.txt` or licence file beside the font says so, otherwise it shows as
  `unknown`; check a font's licence before shipping it, since the bake puts its glyphs in your app. A style has to be
  saved before it can take a font.
- **Compare with** lists PNG pictures near the style. Pick one to show it beside the frames, for matching a look
  you're after. Only 8-bit PNGs that aren't interlaced can be shown.

- **Pictures for your app** lists the built-in frames the style bakes for an app, such as *Green button, 3 states,
  1 size*. Tap one to choose its kind, colour, states and sizes, or to remove it. Pieces don't need this: an app paints
  them from the style file. With **Make them when I save** on, Save also bakes the atlas beside the style
  (`game.sgstyle.json` bakes to `game.sgatlas`) with the same source hash the bake command writes, so an app's
  staleness check agrees. The typed C# class still comes from the bake command's `--code`, so run it when you add or
  rename frames or lettering.

The canvas pans and zooms in both views like the scene canvas, with its own view: drag it with a mouse or one finger, pinch with
two fingers or Ctrl+wheel (a trackpad pinch) to zoom about the point under them, scroll with the wheel, and use the
zoom buttons, whose percentage puts it back to 100%. Zoomed in, the frames and lettering are painted again at the
higher density in steps (up to 6x), so they stay sharp. A press on the gallery never selects anything in the scene.

The style's recipes are code in ScratchGround.Style: every frame is built from the theme, so the panel edits the theme
and a change restyles every frame at once. To use a style in an app, bake it with `sgstyle-bake` (see
[style.md](style.md#baking-in-a-build-and-the-typed-class)). Each change repaints the frames on the canvas, about
twenty of them, which takes a moment on a slow machine.

## Animation Studio

The **Animate** panel previews and edits animations against the scene.

- `Track` adds a slide-in translation track for the selected element or overlay. `Easing` cycles its easing
  (`Linear`, `OutCubic`, `InCubic`, `OutBack`, `OutBounce`). Tracks in imported or saved scenes can also map bounds
  and be driven by a state.
- `Curve` turns on keyframes. Drag keyframe handles on the graph, add or remove them with the `Key`
  buttons, and set each key's easing with `Key easing`.
- `Surface` adds a window surface animation (offset, scale and opacity), the kind `WindowsUiSurfaceAnimation` plays on
  the composition layer.
- Project animations can be attached to the selected element (surface animations attach to the window); for a
  `ScalarTransition` factory method, the generated code calls your method.
- The bar under the canvas plays and pauses (Space), loops, goes to the start or the end, and steps by 50 ms.

`Animation` in the Project panel writes the selected track to `Animations/<Name>Animation.cs` as a `[UiAnimation]` static
class with a `CreateTransition()` method. In generated scenes, tracks become `ScalarTransition` and
`ScalarKeyframeCurve` fields that retarget when their state changes. See
[Animation and presentation](ui/animation-and-presentation.md) for the runtime side.

## Live preview from your built project

When `Live widgets` is on (the default) and your project has been built, the Designer loads the newest
`<ProjectName>.dll` under your project's `bin` folder. It loads a copy into memory in a separate, unloadable load
context, so your build output is never locked and you can rebuild while the Designer is open. With the DLL loaded:

- `[UiWidget]` methods run for real in the preview.
- Your `ElementAspectRenderer` subclasses paint project shapes. The preview uses their background, underlay and
  overlay commands; renderers need a constructor it can call (a parameterless one is best).

`Live widgets` in the Project panel lights up when the DLL is loaded; its name in the status bar says so when no build
was found.
Without a DLL, widgets are previewed from their source: the Designer reads each widget's method and expands nested
widgets up to 8 levels deep, guarding against cycles. A widget it cannot resolve shows as a `[Widget]` placeholder.

> **Warning:** A live preview runs your project's code inside the Designer process: widget methods and renderer
> constructors execute as you edit. Open only projects you trust, or turn `Live widgets` off.

> **Warning:** The Designer shares its own `ScratchGround.Ui` with the loaded DLL. If your app was built against a
> different version of the package, calls that differ between versions fail and the preview falls back to source.

## Save your work

There are three ways out of the Designer.

### Design files (.sgscene.json)

`Save` writes the whole scene to a `.sgscene.json` file: elements, states, rules, overlays, animations, shapes,
actions, model binding and mock values. It is indented camelCase JSON with a `schemaVersion` (currently `1`); the
Designer refuses files with another version or an artboard size that is not a finite positive number. `Open` loads
one.

### Generated C# (Code panel)

The **Code** panel shows the first lines of the generated C#. `Copy` copies it and `Export` writes it. Options:

| Option | Effect |
| --- | --- |
| Namespace, Class | The namespace and class name of the generated code. |
| `Make it a window` | A class that derives from `WindowsUiWindow` instead of a plain scene class. |
| `Add a window to show it` | For a scene class, also emits a window class that hosts it. |
| `Split into .Designer.cs` | Splits the output into `<Class>.Designer.cs` (generated) and `<Class>.cs` (yours). |

A generated scene class has state fields, a `Describe(UiBuilder ui, ITextLayoutMeasurer layout)` method, overlay methods, an
`Activate(UiAction action, double nowSeconds = 0)` method (plus a `string` overload) that applies the rules, and
animation fields with `HasActiveAnimations`. With the partial split, the generated file calls two partial methods you
implement in your own file: `OnInitialize()` and `OnAfterActivate(...)`.

### Write back into your project

With a project open, `Save` in the Project panel writes the open scene into the project. `Edit scene files in place` picks how:

| `Edit scene files in place` | Writes | Notes |
| --- | --- | --- |
| Off (the default) | `<Class>.Designer.cs` and `<Class>.sgscene.json`, plus `<Class>.cs` the first time | Next to the existing scene file, or in a `Scenes` folder for a new scene. The `.Designer.cs` file is overwritten each save. `<Class>.cs` is created only if it does not exist, so your code there is kept. |
| On | The scene's existing `.cs` file | Replaces the body of the class's `Describe` method in place. Needs an existing scene file with a `Describe` method. |

Before writing C#, the Designer parses it and refuses to write a file with syntax errors; the original stays as it
was. It does not compile the result against your project. Build your app afterwards: the build rules check the
generated layout code like any other code (see [Build rules](analyzers.md)).

> **Warning:** Editing in place replaces everything inside `Describe`. Anything the importer skipped when it opened
> the scene (local variables, loops other than `foreach`, calls it does not recognise) is gone after the save. Leave it
> off for scenes with hand-written logic, and commit before you save.

The Project panel can also create files: `Scene` (a new partial scene in `Scenes/`), `Window` (a `WindowsUiWindow` that
hosts the open scene, in the project folder), `Shape` and `Animation` (see above). These overwrite a file with the same
name.

ScratchGround's own test suite compiles generated scenes with Roslyn, runs them, and lays them out
(`ScratchGround.Tests/DesignerCompileAndExecuteTests.cs`), so the code the Designer emits is checked against the
real library on each test run.

## Edit code

The Source panel (left side, `Source` tab) lists the open project's C# files, skipping `bin`, `obj`, `.git`, `.vs`
and `node_modules`; Find narrows the list. Picking a file opens it in a code editor in place of the preview:

- Enter keeps the line's indent, Tab inserts four spaces, Page Up and Page Down move 20 lines, and the wheel scrolls.
- A syntax check runs half a second after you stop typing. Errors are listed in the panel with their line and column;
  pick one to jump to it. This is the parser only: nothing is compiled, so a misspelt name or a wrong type is not
  reported.
- `Save` (or Ctrl+S, Command+S on a Mac) writes the file with its own line endings and encoding, then refreshes the
  project, so a scene or widget read from that file shows the change. `Revert` goes back to the file on disk.
  `Preview` brings the preview back; the file stays open.
- Another file opens only once the open one is saved or reverted. If the file changes on disk while it's open (a
  refresh, or the agent saying it changed), the editor takes the new text when you have no unsaved edits, and keeps
  yours (saying so in the status bar) when you have.
- Files over 256 KB don't open.

Saving a scene into the project rewrites its `.Designer.cs` file. Leave that file to the Designer, or save your
code edits to it first.

## Limits

- Windows only, like the rest of ScratchGround. The Designer is run from the repository; it is not published as a
  tool or package.
- Closing the window, opening another scene or opening a project does not ask about unsaved changes. Save first.
- Project scanning reads syntax, not compiled types. It matches by name (a base type called `WindowsUiWindow`, a
  method called `Describe`), so types reached through aliases or other projects are not recognised.
- Importing C# understands element calls with constant options, widget and helper calls, `if`/`else` and `foreach`.
  Other code is skipped. The `.sgscene.json` file is the lossless record of a design.
- Interaction rules can be run and edited through templates and imports, but there is no editor for writing new
  rules by hand.
- The Designer itself is not published with Native AOT; it uses Roslyn and loads your DLL at runtime.
- Accessibility, IME and DPI-change handling are not implemented in `ScratchGround.Ui`, so the Designer does not have
  them either.

## In the browser

`ScratchGround.Designer.Web` runs the same editor in a browser. It opens and saves `.sgscene.json` files through the
browser's file pickers, keeps unsaved work in the browser between visits, and downloads exported C#. Open Project
opens a project from a GitHub repository; Save keeps changes in the browser and Commit sends them to GitHub after
showing what changed, or from the [Designer agent](../ScratchGround.Designer.Agent/README.md) running next to a
project on your machine, where Save writes straight into its files. The code editor (see [Edit code](#edit-code))
works there too: a saved file goes into the GitHub working copy, or straight on to the agent's machine. See
[its README](../ScratchGround.Designer.Web/README.md).

The Style Studio works there too. A project opened from GitHub also brings any `.sgstyle.json` kept outside the
project's folder (a game's content folder, say), with the fonts and PNG pictures beside it, so the panel can open the
style and draw its lettering. Only the style files themselves go back in a commit. Making the pictures on save is off in the browser,
because the atlas is a binary file the commit can't send: have the app bake its atlas from the style file in its build
instead (see [style.md](style.md#baking-in-a-build-and-the-typed-class)).

## See also

- [Getting started](getting-started.md)
- [Describing UI](ui/describing-ui.md)
- [Drawing and custom aspects](ui/drawing-and-custom-aspects.md)
- [Pitfalls](ui/pitfalls.md)
- [Example apps](examples.md)
