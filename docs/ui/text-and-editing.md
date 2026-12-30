# Text and editing

This page covers labels (`TextStyle`, `ElementText`, wrapping, styled runs), measuring text while you describe,
and editable fields with `TextEditor`: how to route input to them, the clipboard and the caret blink. It ends with
what text input does not support.

## TextStyle

`TextStyle(Family, Size, Weight = 400)` is a font family, a size in logical units and a weight from 1 to 999
(400 regular, 700 bold).

```csharp
private static readonly TextStyle Body = new("Segoe UI", 14);
private static readonly TextStyle Heading = new("Segoe UI", 20, Weight: 600);
```

> **Warning:** Nothing checks a style when you build it. An empty family, a size of 0 or less, or a weight outside
> 1 to 999 throws `ArgumentOutOfRangeException` later, while measuring or drawing, which closes the window. Rule
> SGUI007 catches constant values; check computed sizes yourself.

### Fonts the app ships

A family that isn't installed falls back to a system font without a warning, so ship any font the user's computer may
not have. On Windows, pass the font files' bytes in the host's options and name the family as usual:

```csharp
var options = new WindowsUiHostOptions("App", bounds)
{
    Fonts = [File.ReadAllBytes("fonts/Fredoka-Medium.ttf"), File.ReadAllBytes("fonts/Fredoka-Bold.ttf")]
};

private static readonly TextStyle Body = new("Fredoka", 14, Weight: 500);
```

- The family is the font's typographic one ("Fredoka", not "Fredoka Medium"); `Weight` picks between its files, or the
  nearest one there is. A variable font works as one file.
- A family found here wins over an installed one of the same name. Every other family, and any character the font
  doesn't have, still comes from the system.
- Nothing is installed on the computer. The bytes can come from anywhere, such as an embedded resource, and are copied
  when `Run` starts. Bytes that aren't a font throw an `ArgumentException` there that says which one.
- It needs Windows 10 version 1703 or later. Check that the font's licence lets you ship it.

In the browser the page loads fonts with CSS instead; see [the browser host](browser-host.md#text).

## Labels with ElementText

`ElementText(Content, Style, Color, Wrap = false, CacheBitmap = false, Runs = null)` draws text in the element's
bounds, inset by its padding. A Fit size follows the measured text.

- **Leaves only.** An element with `Text` can't have children (rule SGUI002); layout throws
  `NotSupportedException`. Nest the label inside a container to give it a background or a button around it.
- **One line by default.** Without `Wrap`, the text stays on one line. When there isn't room, a Fit width shrinks
  below the text and the text ends in an ellipsis.
- **Knowing whether it was cut.** To show something else when a label doesn't fit (a tooltip, a click to show it
  whole), cut it yourself with `TextFit.Ellipsize(layout, text, style, width)` and compare: it measures with the host's
  font, cuts between whole characters and returns the text unchanged when it fits.
- **`CacheBitmap: true`** draws from the renderer's GPU glyph cache, which is faster for short labels drawn every
  frame (counters, clock text, tab titles). Newly cached text can be missing for a frame or two while the cache
  fills. It is ignored when the text has runs.

### Wrapped text

`Wrap: true` wraps the text over lines at the element's width. Layout settles every width first, then measures each
wrapped text at its width for its height, so wrapped text works under any ancestor, rows included (since 0.3.0; rule
SGUI001 is retired). Two things to know:

- With a **Fixed** width, the width must be larger than the left and right padding (rule SGUI005).
- With a **Fit** height the text is as tall as its lines. A Fixed or Grow height is kept as it is, and the text is
  not measured. When layout leaves no room inside the padding (a very narrow window), the text gets no lines rather
  than throwing.

```csharp
// Works: the root column is Grow-wide, the card column is Grow-wide, the text wraps to the card's width.
using (ui.OpenElement("root", new ElementOptions
       {
           Layout = new ElementLayout(Padding: 16) { Width = ElementSize.Grow, Height = ElementSize.Grow }
       }))
using (ui.OpenElement("card", new ElementOptions
       {
           Layout = new ElementLayout(Padding: 12) { Width = ElementSize.Grow }
       }))
using (ui.OpenElement("body", new ElementOptions
       {
           Layout = new() { Width = ElementSize.Grow },
           Text = new ElementText(description, Body, Ink, Wrap: true)
       }))
{
}
```

A wrapped label in a row takes the width the row leaves it: give it `Width = ElementSize.Grow` beside its siblings, and
the row is as tall as the wrapped text.

### Where rows break

ScratchGround has its own line breaking in the core library (since 0.3.0): rows break at line feeds and, when
wrapping, after spaces and tabs; a word wider than the row breaks between characters. Trailing spaces hang past the
row's edge. The browser host always uses it, because the canvas has no line layout.

The Windows host lets DirectWrite break rows by default (`TextLineBreaking.Native`), which also breaks after hyphens
and between Chinese or Japanese characters. Set `LineBreaking` on the host's options to use ScratchGround's breaks, so
wrapped text breaks at the same places as in the browser:

```csharp
var options = new WindowsUiHostOptions("App", bounds) { LineBreaking = TextLineBreaking.ScratchGround };
```

DirectWrite still shapes, draws and hit-tests the text, and still breaks a word that is too wide for its row. Each
wrapped text is measured a little more the first time it is laid out at a width; single-line text is not affected.
Bold or italic runs inside a wrapped label are measured in the label's own style when picking breaks, so a row with
bold words can still be rebroken by DirectWrite. This option is open for review once it has been tried in a real app.

### Styled runs

`TextRuns` styles ranges of one text without splitting it into elements. Build them with `TextRuns.Create`, which
checks that runs are non-empty, sorted, inside the text and don't overlap:

```csharp
string line = "Saved 3 files";
TextRuns? runs = TextRuns.Create(line.Length,
[
    new TextRun(Start: 6, Length: 1, Color: Accent, Weight: 700),
    new TextRun(Start: 8, Length: 5, Underline: true)
]);

Text = new ElementText(line, Body, Ink, Runs: runs)
```

Weight, italic, underline and strikethrough change layout, so measurement uses them; `Color` and `Background` only
change drawing. Build new runs whenever the text changes, so the ranges still mean what you intend.

## Measuring text while you describe

`Describe` receives the host's DirectWrite measurer. It measures with the same fonts and shaping that drawing uses,
so you can size elements from it:

```csharp
protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
{
    // Size a label column to its widest entry.
    float widest = labels.Max(label => layout.Measure(label, Body).Width);
    ElementSize column = ElementSize.Fixed(MathF.Ceiling(widest) + 2 * RowPadding);

    // Height of a paragraph wrapped to 320 units.
    TextSize paragraph = layout.Measure(description, Body, TextShape.WrappedTo(320));

    // build the description into ui using column and paragraph.Height
}
```

| Interface | Gives you |
| --- | --- |
| `ITextMeasurer` | `Measure(text, style)`: one unwrapped line |
| `ITextLayoutMeasurer` | `Measure(text, style, shape)` with `TextShape.SingleLine` or `TextShape.WrappedTo(width)` |
| `ITextEditorLayout` | Caret, hit-test and selection queries for editors |

The measurer passed to `Describe` implements all three; cast it to `ITextEditorLayout` for text editors.

## Editable fields with TextEditor

`TextEditor` is the state and mechanics of one editable field: text, selection, caret, undo history, word and line
selection, and scrolling. It draws through `ElementOptions.EditableText`. It does not take focus or read input by
itself: your app decides which editor has focus and passes it events. Keep one instance per field across frames.

The full pattern has four parts. `Fixtures/ScratchGround.Dock/DockEditing.cs` does the same for several editors.

**1. Create the editor and its helpers once.**

```csharp
private readonly TextEditor note = new("Hello", new TextStyle("Segoe UI", 14), multiLine: true);
private readonly CaretBlinkModel blink = new();
private readonly ITextClipboard clipboard = new WindowsTextClipboard();
private ITextEditorLayout layout = null!;
```

**2. Describe it**, with a Fixed or Grow size (the snapshot has no size of its own) and an `Interaction` so pointer
events name it:

```csharp
protected override void Describe(UiBuilder ui, ITextLayoutMeasurer measurer)
{
    layout = (ITextEditorLayout)measurer;
    using (ui.OpenElement("note", new ElementOptions
           {
               Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(120) },
               EditableText = note.Snapshot(blink.Visible),
               Interaction = new ElementInteraction("edit-note"),
               Cursor = UiCursor.Text
           }))
    {
    }
}
```

**3. Keep its bounds current.** Call `SetBounds` with the arranged bounds before pointer input and before taking a
snapshot. The Dock does this in `PresentFrame` and refreshes the snapshot there, so scrolling to the caret uses this
frame's size (see `DockEditing.UpdateFrame`).

**4. Route input.** Focus on press, then pass the focused editor its events:

```csharp
protected override bool IsTextEditorFocused() => note.Focused; // turns on CaretBlink events

protected override bool OnInput(WindowsUiInputEvent input)
{
    if (input.PresentedFrame?.FindElement(ElementAddress.Root("note")) is not { } element)
    {
        return false;
    }

    note.SetBounds(element.Bounds, layout);
    LogicalPoint p = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);

    if (input.Kind == WindowsUiInputKind.PointerDown)
    {
        note.SetFocused(input.ElementPath == element.Path); // the app decides focus
        if (note.Focused)
        {
            blink.Reset();
            note.PointerDown(p.X, p.Y, input.TimeSeconds, layout);
        }

        return true;
    }

    if (!note.Focused)
    {
        return false;
    }

    switch (input.Kind)
    {
        case WindowsUiInputKind.PointerMoved: return note.PointerMove(p.X, p.Y, layout);
        case WindowsUiInputKind.PointerUp: note.PointerUp(); return false;
        case WindowsUiInputKind.PointerCaptureLost: note.ClearInteraction(); return false;
        case WindowsUiInputKind.PointerWheel: return note.Scroll(input.WheelDelta);
        case WindowsUiInputKind.CaretBlink: blink.Toggle(); return true;
        case WindowsUiInputKind.Character: blink.Reset(); return note.Character(input.Character, layout);
        case WindowsUiInputKind.KeyDown when ToEditorKey(input.Key) is { } key:
            blink.Reset();
            return note.KeyDown(key, input.Control, input.Shift, layout, clipboard);
        default: return false;
    }
}

private static TextEditorKey? ToEditorKey(WindowsUiKey? key) => key switch
{
    WindowsUiKey.A => TextEditorKey.A,
    WindowsUiKey.C => TextEditorKey.C,
    WindowsUiKey.X => TextEditorKey.X,
    WindowsUiKey.V => TextEditorKey.V,
    WindowsUiKey.Z => TextEditorKey.Z,
    WindowsUiKey.Y => TextEditorKey.Y,
    WindowsUiKey.Left => TextEditorKey.Left,
    WindowsUiKey.Right => TextEditorKey.Right,
    WindowsUiKey.Up => TextEditorKey.Up,
    WindowsUiKey.Down => TextEditorKey.Down,
    WindowsUiKey.Home => TextEditorKey.Home,
    WindowsUiKey.End => TextEditorKey.End,
    WindowsUiKey.Backspace => TextEditorKey.Backspace,
    WindowsUiKey.Delete => TextEditorKey.Delete,
    _ => null
};
```

> **Warning:** `SetBounds` throws `ArgumentOutOfRangeException` for a width or height of 0 or less, for example
> while the element is collapsed by an animation. Skip the call until the element has a size.

### Keys and characters

Text arrives as `Character` events and commands arrive as `KeyDown` events; an editor needs both.

- Letters typed without Ctrl go to `Character`. `KeyDown` returns false for them, so the same key is not used twice.
- **Enter** arrives as `KeyDown` and then as the character `'\r'`. A multi-line editor inserts a line break for the
  character; a single-line editor ignores it, so your app can treat `KeyDown` Enter as submit.
- **Tab and Escape** are left to your app (focus moves, cancel). The editor ignores their characters.
- **Backspace** works through `KeyDown`; its character `'\b'` is ignored.
- **Ctrl shortcuts** reach you as the key only: the host drops the control character Windows types after them,
  so Ctrl+A doesn't also type a character. Ctrl+Alt (AltGr) text is delivered.
- Pass a key on with `TextEditorKeys.TryFrom(input.Key, out TextEditorKey key)` for core events, or
  `windowsKey.TryGetEditorKey(out TextEditorKey key)` on Windows, instead of mapping keys by hand.
- `KeyDown` returns true when the editor used the key. Check that before using the key for your own shortcuts.

The editor handles select all, copy, cut, paste, undo (Ctrl+Z) and redo (Ctrl+Y or Ctrl+Shift+Z), caret movement
by character, word, row and line, and deleting by character or word. There are no Page Up or Page Down keys in
`TextEditorKey`.

### Clipboard

Pass an `ITextClipboard` to `KeyDown`; on Windows use `WindowsTextClipboard`. It never throws for clipboard
failures (for example another program holding the clipboard open): reads return null and writes return false. Cut
deletes the selection only when the copy succeeded. Pass `null` to turn off copy, cut and paste.

### Caret blink

While `IsTextEditorFocused()` returns true, the host sends a `CaretBlink` event about every 530 ms (while the window
is visible and accepting input). `CaretBlinkModel` holds the visible phase: call `Toggle()` on each blink,
`Reset()` on typing, clicks and focus changes so the caret stays solid while the user works, and pass `Visible` to
`Snapshot`. Return true from the blink so the frame redraws.

### Look

`TextEditorAppearance` sets colours, corner radius, border width, insets and scrollbar size. Start from the dark
default and change what you need:

```csharp
var appearance = TextEditorAppearance.Default with { CornerRadius = 4, HorizontalInset = 10 };
var title = new TextEditor("", Body, appearance: appearance);
```

Every dimension must be finite and 0 or more, or the `TextEditor` constructor throws.

### Atoms: pills inside an editor

Some apps put a piece of text in an editor that should edit as one unit: a pasted block shown as a short label, a
mention, an attached file. Set `Atoms` to a function that finds those ranges in a text. The editor calls it when the
text changes and keeps the answer until the text changes again (set the property again to ask afresh).

```csharp
note.Atoms = text => TextRuns.Create(text.Length,
    Regex.Matches(text, @"\u2060[^\u2060]*\u2060").Select(match =>
        new TextRun(match.Index, match.Length, Background: new DrawColor(0.20f, 0.30f, 0.50f))));
```

Each run is one atom:

- The caret never stops inside one. Arrow keys jump over it, and a click inside it puts the caret at the nearer edge.
- Backspace just after it, or Delete just before it, removes all of it. Control+Backspace and Control+Delete remove
  it whole too.
- A selection that cuts into one, by Shift+arrow, drag, double click or `Select`, grows to cover it.
- Its `Color` and `Background` are drawn, with the background under the selection. Runs may set only those two:
  weight, italic, underline and strikethrough would change the layout the editor measures with, so the editor
  throws `InvalidOperationException` for them.

What marks an atom in the text is the app's choice; the editor only asks for the ranges. Two more members help with
pills:

- `PasteTransform` rewrites clipboard text before Control+V inserts it, for example to turn a long paste into a
  pill's text. Return an empty string to ignore the paste.
- `Select(start, length)` and `Insert(text, layout)` change the text from code as one undoable edit: insert a pill
  at the caret, or select one and insert an empty string to remove it.

## Limits

- **No IME composition.** Input methods for Chinese, Japanese, Korean and other languages that compose text are not
  supported. Characters typed directly still arrive.
- **No accessibility.** Screen readers and UI Automation can't see the text or the editor.
- **Bidirectional text** is drawn by DirectWrite, but caret movement and selection are not a full bidirectional
  implementation.
- Single-line editors turn line breaks into spaces; both kinds turn tabs into spaces and drop other control
  characters from the starting text.
- `TextEditor` draws only colour and background runs, and only for its `Atoms`. Weight, italic and the other styles
  apply to `ElementText` labels only.

See [pitfalls](pitfalls.md) for the full list of text configurations that throw.
