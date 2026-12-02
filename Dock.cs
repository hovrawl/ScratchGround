using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Graphics.Direct2D.Common;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ScratchGround;

/// <summary>
/// The dock test window, started with <c>dotnet run -- dock</c>. Win+Space shows it on the monitor under
/// the cursor with a summon animation from below, and pressing it again dismisses it.
/// </summary>
/// <remarks>
/// The dock is a <see cref="FloatingPanel"/> in the "Large" preset (two thirds of the work area's width,
/// two fifths of its height, lifted off the bottom edge). Its shadow margin passes clicks through. Clicks
/// on the dock itself are captured by an invisible input window, which is an activating window: while the
/// dock is summoned it has the keyboard. Escape dismisses it, and so does activating another window (for
/// example by clicking elsewhere). A text field supersedes that: while the field has focus, Escape leaves
/// it first, and dock-level keys (N adds an item) do nothing until then (<see cref="DockFocusModel"/>).
///
/// There are two editable text fields (<see cref="TextField"/>): a single line in the header and a multi-line
/// area that wraps to its width and scrolls (mouse wheel, and while a drag runs past its edge). Each shows
/// text with a caret and mouse selection (click to place the caret, drag to select, double-click a word,
/// triple-click a paragraph, Ctrl+A to select all), using DirectWrite hit-testing on the same layout that is
/// drawn. The caret is its own small visual above the dock (<see cref="PanelOverlay"/>) and blinks by
/// changing that visual's opacity on a timer that runs only while a field has focus, so a blink redraws
/// nothing. (When it was drawn into the dock's surface with the text, the text measurably sat 1 pixel lower
/// whenever the caret showed.) Fields support typing, deletion, grapheme-aware Left/Right, word-wise
/// Ctrl+Left/Right, displayed-row Up/Down, paragraph Home/End, Shift selection, and the clipboard.
/// Each field has bounded undo/redo (Ctrl+Z, Ctrl+Y or Ctrl+Shift+Z). IME is not implemented.
///
/// The header also has a button (<see cref="ButtonModel"/>: hover, press, capture, activation). Its label
/// is measured with DirectWrite and the button is sized from it. Each activation adds a dot that buds out of
/// the previous one like a dividing cell (<see cref="DotStrip"/>); the dots live in the dock's one surface,
/// so their rectangle is redrawn every frame until they settle. Only the rectangle that changed is redrawn,
/// and only when state changes. The tiles carry labels that exercise trimming, wrapping, clipping,
/// right-to-left text, other scripts, and color emoji.
///
/// Win+Space is the Windows input-language switcher, and another program may own it too, so
/// <c>RegisterHotKey</c> can fail (error 1409). The dock then logs that and falls back to a low-level
/// keyboard hook, which takes the combination over (<see cref="KeyboardHookHotKey"/>). Change
/// <see cref="HotKeyModifiers"/> and <see cref="HotKeyKey"/> to use another combination.
/// Not handled yet: DPI or display changes while the dock is open, the taskbar/Alt+Tab setting, device
/// loss, an I-beam cursor over the field, and keyboard navigation of items.
/// </remarks>
internal static class Dock
{
    private const HOT_KEY_MODIFIERS HotKeyModifiers = HOT_KEY_MODIFIERS.MOD_WIN;
    private const VIRTUAL_KEY HotKeyKey = VIRTUAL_KEY.VK_SPACE;

    // Logical units. The window is the dock plus the shadow's margin and its downward offset.
    private const float DockCornerRadius = 20;
    private const float ShadowOffsetY = 6;

    // Negative: the dock rises in from below the screen edge instead of dropping in from above.
    private const float SummonTravel = -60;

    private const int HotKeyAlreadyRegistered = 1409;

    // Redraw a little beyond the button so anti-aliased edges are fully replaced.
    private const int ButtonRedrawMargin = 2;
    private const int MaxDots = 18;
    private const float DotSize = 14;
    private const float DotGap = 6;

    // Logical units of room around the dots' slots that a per-frame redraw also covers (the overshoot,
    // and the antialiased edges).
    private const float DotRedrawMargin = 8;

    private const string ButtonLabel = "Add item";
    private const double ButtonPadding = 20;
    private const double ButtonMinimumWidth = 96;

    private const string HeaderFieldText = "Drag to select 日本語 text";

    // Several paragraphs so the box has wrapping, an empty line, mixed scripts, right-to-left text, emoji, a
    // combining accent, and more text than fits, so it scrolls.
    private const string AreaText =
        "Multi-line text wraps to the width of the box. Drag to select across lines, double-click a word, "
        + "triple-click a paragraph, or press Ctrl+A. The mouse wheel scrolls.\n\n"
        + "日本語のテキストも、箱の幅で折り返されます。ひらがな、カタカナ、漢字が混ざっていても単語ごとに選べます。\n\n"
        + "مرحبا بالعالم — an Arabic phrase inside a left-to-right paragraph.\n\n"
        + "Emoji 🙂🎉 and a combining accent: café.\n\n"
        + "The last paragraph is here so the text is taller than its box and the scroll thumb has room to move: "
        + "one, two, three, four, five, six, seven, eight, nine, ten.";
    private const uint DefaultCaretBlinkMilliseconds = 530;
    private const float CaretWidth = 1.5f;

    private static readonly TextStyle ButtonTextStyle = new("Segoe UI", 14, 600);
    private static readonly TextStyle TileTextStyle = new("Segoe UI", 14);
    private static readonly TextStyle FieldTextStyle = new("Segoe UI", 14);

    // Tile labels, chosen to exercise the text path: short, too long for the tile (ellipsis), Japanese,
    // Arabic (right to left, mixed with Latin), emoji first (so the ellipsis cannot hide them) then Greek
    // and Cyrillic, and a wrapping paragraph that is clipped at the bottom of its tile.
    private static readonly (string Text, bool Wrap)[] TileLabels =
    [
        ("Inbox", false),
        ("A very long title that cannot fit in a small tile, so it ends in an ellipsis", false),
        ("日本語のテキストとカタカナ", false),
        ("مرحبا بالعالم — right-to-left text", false),
        ("🙂🎉 Ελληνικά, Кириллица", false),
        ("This paragraph wraps onto several lines and is clipped at the bottom of its tile, because there is more text than room for it.", true)
    ];

    private static readonly ShadowStyle Shadow = new(Sigma: 12, Margin: 36, Opacity: 0.5f, CornerRadius: DockCornerRadius);
    private static readonly PanelStyle Style = new(DockCornerRadius, ShadowOffsetY, Shadow);

    private static readonly DockPreset Preset = new(
        DockPreset.LargeWidthFraction,
        DockPreset.LargeHeightFraction,
        BottomMargin: 12,
        WindowMargin: Shadow.Margin + ShadowOffsetY);

    // Placeholder tile colors, repeated as needed.
    private static readonly D2D1_COLOR_F[] TileColors =
    [
        new() { r = 0.30f, g = 0.62f, b = 1.00f, a = 1 },
        new() { r = 1.00f, g = 0.55f, b = 0.30f, a = 1 },
        new() { r = 0.40f, g = 0.80f, b = 0.55f, a = 1 },
        new() { r = 0.80f, g = 0.50f, b = 0.90f, a = 1 },
        new() { r = 0.95f, g = 0.80f, b = 0.30f, a = 1 }
    ];

    private static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    public static int Run()
    {
        using var devices = new GraphicsDevices();
        devices.Trace = message => Console.WriteLine($"Dock: {message}");
        using var text = new TextService(devices);
        using var dock = new DockController(devices, text);

        IDisposable? hotKey = RegisterHotKey(dock);

        if (hotKey is null)
        {
            return 2;
        }

        using var registered = hotKey;

        // Declared last so it is disposed first, removing the icon before the dock goes away.
        using var tray = new TrayIcon("ScratchGround dock", () => PInvoke.PostQuitMessage(0));

        // Ctrl+C works only while the terminal has focus; it ends the message loop from another thread.
        uint uiThread = PInvoke.GetCurrentThreadId();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            PInvoke.PostThreadMessage(uiThread, PInvoke.WM_QUIT, default, default);
        };

        Console.WriteLine($"Press {HotKeyModifiers} + {HotKeyKey} to show or hide the dock on the monitor under the cursor.");
        Console.WriteLine("The dock takes the keyboard: Escape or clicking another window dismisses it; N adds an item.");
        Console.WriteLine("Click a text field to focus it (drag to select, double-click a word, triple-click a paragraph, Ctrl+A selects all);");
        Console.WriteLine("the mouse wheel scrolls the multi-line area. Escape leaves a focused field first.");
        Console.WriteLine("Fields: type, Backspace/Delete, arrows, Ctrl+Left/Right (word), Shift+arrows (select), Ctrl+Shift+Left/Right (select words).");
        Console.WriteLine("Home/End (paragraph), Ctrl+Home/End (document), Ctrl+A/C/X/V; Ctrl+Z undo, Ctrl+Y or Ctrl+Shift+Z redo.");
        Console.WriteLine("Enter adds a line in the text area. History keeps 100 edits per field (one edit per step); no IME yet.");
        Console.WriteLine("Click the button in the header to add an item; press on it and drag off before releasing to cancel.");
        Console.WriteLine("Clicks on the dock are captured; clicks on its shadow pass through. Right-click the tray icon and choose Close.");

        return FloatingWindows.RunLoop(() => dock.IsAnimating, dock.Tick);
    }

    /// <summary>
    /// Registers the hotkey with <c>RegisterHotKey</c>. If the combination is already owned, falls back to a
    /// low-level keyboard hook, which takes it over, and says so. Returns null (after saying why) if neither works.
    /// </summary>
    private static IDisposable? RegisterHotKey(DockController dock)
    {
        try
        {
            var registered = new GlobalHotKey(HotKeyModifiers, HotKeyKey, dock.Toggle);
            Console.WriteLine($"Hotkey {HotKeyModifiers} + {HotKeyKey}: registered with RegisterHotKey.");
            return registered;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == HotKeyAlreadyRegistered)
        {
            Console.WriteLine($"RegisterHotKey failed for {HotKeyModifiers} + {HotKeyKey} (error {exception.NativeErrorCode}): the combination is already in use, by Windows or another program (Windows cannot say which; Win+Space is the input-language switcher).");
            Console.WriteLine("Falling back to a low-level keyboard hook. This takes the combination over for as long as the dock runs, so whatever used it stops receiving it.");
            Console.WriteLine("It does not see keys typed into elevated (administrator) windows unless this program is elevated.");
        }
        catch (Win32Exception exception)
        {
            Console.WriteLine($"Could not register {HotKeyModifiers} + {HotKeyKey}: {exception.Message} (error {exception.NativeErrorCode}).");
            return null;
        }

        try
        {
            var hook = new KeyboardHookHotKey(ToChordModifiers(HotKeyModifiers), HotKeyKey, dock.Toggle);
            Console.WriteLine("Hotkey: using the low-level keyboard hook.");
            return hook;
        }
        catch (Win32Exception exception)
        {
            Console.WriteLine($"Installing the keyboard hook also failed: {exception.Message} (error {exception.NativeErrorCode}). Change HotKeyModifiers and HotKeyKey in Dock.cs.");
            return null;
        }
    }

    private static ChordModifiers ToChordModifiers(HOT_KEY_MODIFIERS modifiers)
    {
        ChordModifiers result = ChordModifiers.None;

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_ALT))
        {
            result |= ChordModifiers.Alt;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_CONTROL))
        {
            result |= ChordModifiers.Control;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_SHIFT))
        {
            result |= ChordModifiers.Shift;
        }

        if (modifiers.HasFlag(HOT_KEY_MODIFIERS.MOD_WIN))
        {
            result |= ChordModifiers.Win;
        }

        return result;
    }

    /// <summary>
    /// The dock's content and the state it is drawn from: two editable text fields (<see cref="TextField"/>: a
    /// single line in the header and a scrolling multi-line area), one button, the dots it adds, and placeholder
    /// tiles. Drawing reads this state, so a partial redraw of any rectangle shows the current appearance. State
    /// changes call <paramref name="invalidate"/> with the rectangle (in the dock's pixels) to redraw. Keyboard
    /// focus rules come from <see cref="DockFocusModel"/>; this class decides which field has it.
    /// </summary>
    private sealed class DockContent(
        GraphicsDevices devices,
        TextService text,
        Action<PixelRect> invalidate,
        Action dismiss,
        Action<bool> setCaretBlink,
        Action<PixelRect?> setNativeCaret)
    {
        private readonly ButtonModel button = new();
        private readonly DotStrip dots = new(DotSize, DotGap, (float)DockContentLayout.DotsStart, MaxDots);
        private readonly DockFocusModel focus = new();
        private readonly CaretBlinkModel caret = new();

        private TextField? headerField;
        private TextField? areaField;
        private TextField? focusedField;
        private TextField? dragField;

        private int activations;
        private uint dpi = Placement.BaseDpi;
        private PixelRect buttonBounds;
        private PixelRect headerBounds;
        private TextSize labelSize;
        private float tilesRight;

        // The caret is its own small visual above the dock, so blinking it never redraws the dock's surface (and
        // so cannot disturb the text). Its pixel size is set by Layout; null until the controller attaches it.
        private PanelOverlay? caretOverlay;
        private int caretWidthPixels = 2;
        private int caretHeightPixels = 20;
        private int lastCaretX;
        private int lastCaretY;

        private IEnumerable<TextField> Fields => [headerField!, areaField!];

        /// <summary>
        /// Sets the geometry for a dock of this width and forgets any press, focus, or selection in progress. The
        /// button is sized from its measured label, so the box fits exactly the text that is drawn in it.
        /// </summary>
        public void Layout(int dockWidthPixels, uint dpi)
        {
            this.dpi = dpi;

            headerField ??= new TextField(devices, text, "field", HeaderFieldText, FieldTextStyle, false, invalidate, OnCaretMoved);
            areaField ??= new TextField(devices, text, "text area", AreaText, FieldTextStyle, true, invalidate, OnCaretMoved);

            labelSize = text.Measure(ButtonLabel, ButtonTextStyle);
            double buttonWidth = ButtonMetrics.Width(labelSize.Width, ButtonPadding, ButtonMinimumWidth);
            buttonBounds = DockContentLayout.Button(dockWidthPixels, dpi, buttonWidth);
            headerBounds = DockContentLayout.Header(dockWidthPixels, dpi);

            PixelRect areaBounds = DockContentLayout.MultiLine(dockWidthPixels, dpi);
            headerField.Layout(DockContentLayout.Field(dpi), dpi);
            areaField.Layout(areaBounds, dpi);

            float scale = (float)Placement.BaseDpi / dpi;
            tilesRight = areaBounds.X * scale - (float)DockContentLayout.ContentGap;

            caretWidthPixels = Math.Max(1, Placement.ToPhysical(CaretWidth, dpi));
            caretHeightPixels = Math.Max(1, Placement.ToPhysical(Math.Max(headerField.LineHeight, areaField.LineHeight), dpi));
            caretOverlay = null;

            button.Reset();
            focus.Reset();
            focusedField = null;
            dragField = null;
            caret.Reset();
            dots.SettleAll();
        }

        /// <summary>True while a dot is still moving, so frames are needed.</summary>
        public bool DotsAnimating => dots.IsAnimating(Now());

        /// <summary>
        /// The rectangle covering every dot slot (and the room they overshoot into), for a per-frame redraw.
        /// Shapes never leave it, so clearing it each frame erases the previous frame completely.
        /// </summary>
        public PixelRect? DotsDirtyRect()
        {
            if (dots.Count == 0)
            {
                return null;
            }

            int margin = Placement.ToPhysical(DotRedrawMargin, dpi);
            int left = Math.Max(0, Placement.ToPhysical(dots.Slot(0).Left, dpi) - margin);
            int right = Placement.ToPhysical(dots.Slot(dots.Count - 1).Right, dpi) + margin;

            return new PixelRect(left, 0, right - left, headerBounds.Height);
        }

        // ---- Caret overlay ----

        /// <summary>The caret overlay's pixel size, for the controller to create it.</summary>
        public (int Width, int Height) CaretOverlaySize => (caretWidthPixels, caretHeightPixels);

        /// <summary>Draws the caret's glyph into its overlay surface (width and height in logical units).</summary>
        public void DrawCaretGlyph(float width, float height)
        {
            devices.FillRoundedRectangle(0, 0, width, height, width / 2, new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 1 });
        }

        public void AttachCaretOverlay(PanelOverlay overlay)
        {
            caretOverlay = overlay;
            UpdateCaret();
        }

        /// <summary>
        /// Forgets any hover, press, focus, or drag, because the input window is going away (its timer dies with
        /// it), and hides the caret before the dock fades (the overlay is not covered by the dock's fade).
        /// </summary>
        public void Reset()
        {
            button.Reset();
            focus.Reset();
            caret.Reset();
            dragField = null;
            focusedField = null;

            foreach (TextField field in Fields)
            {
                field.ClearInteraction();
            }

            UpdateCaret();
        }

        /// <summary>A field's selection or scroll position changed: make the caret solid and move it there.</summary>
        private void OnCaretMoved()
        {
            caret.Reset();
            UpdateCaret();
        }

        /// <summary>
        /// Positions the caret overlay at the focused field's caret and shows it if that field has focus, the blink
        /// is in its visible half, and the caret is inside the field's visible area. Changes visual properties only;
        /// nothing is redrawn.
        /// </summary>
        private void UpdateCaret()
        {
            if (caretOverlay is null)
            {
                return;
            }

            FieldCaret? placement = focusedField?.GetCaret(caretWidthPixels);

            if (placement is { } position)
            {
                lastCaretX = position.X;
                lastCaretY = position.Y;
            }

            bool fieldActive = focus.State == DockFocusState.Field && placement is { InView: true };
            // Windows must retain a stable insertion rectangle through the custom caret's blink-off phase.
            setNativeCaret(fieldActive && placement is { } native
                ? new PixelRect(native.X, native.Y, caretWidthPixels, Math.Max(1, native.Height))
                : null);
            bool show = fieldActive && caret.Visible;
            caretOverlay.Set(lastCaretX, lastCaretY, show);
        }

        public void KeyboardFocusChanged(bool focused)
        {
            if (focused)
            {
                UpdateCaret();
            }
            else
            {
                setNativeCaret(null);
            }
        }

        // ---- Pointer ----

        private TextField? FieldAt(int x, int y)
        {
            return Fields.FirstOrDefault(field => field.Contains(x, y));
        }

        // Keep the I-beam during a captured text-selection drag, even outside the field.
        public bool WantsTextCursor(int x, int y) => dragField is not null || FieldAt(x, y) is not null;

        public void PointerMoved(int x, int y)
        {
            if (dragField is not null)
            {
                dragField.Drag(x, y);
                return;
            }

            ApplyButton(button.PointerMoved(HitTesting.Contains(buttonBounds, x, y)));
        }

        public void PointerLeft()
        {
            ApplyButton(button.PointerLeft());
        }

        /// <summary>The mouse wheel turned: scroll the field under the pointer, if it scrolls.</summary>
        public void Wheel(int delta, int x, int y)
        {
            FieldAt(x, y)?.Wheel(delta);
        }

        /// <summary>Returns whether the pointer should be captured (a press that started on a field or the button).</summary>
        public bool ButtonDown(int x, int y)
        {
            TextField? hit = FieldAt(x, y);

            if (hit is not null)
            {
                SetFocusedField(hit);
                RunFocus(focus.FieldPressed());

                foreach (TextField other in Fields.Where(field => !ReferenceEquals(field, hit)))
                {
                    other.ClearInteraction();
                }

                dragField = hit;
                hit.Press(x, y, Now());
                return true;
            }

            foreach (TextField field in Fields)
            {
                field.ClearInteraction();
            }

            RunFocus(focus.OutsideFieldPressed());

            ButtonResult result = button.ButtonDown(HitTesting.Contains(buttonBounds, x, y));
            ApplyButton(result);
            return result.CaptureWanted;
        }

        public void ButtonUp(int x, int y)
        {
            if (dragField is not null)
            {
                dragField.Release();
                dragField = null;
                return;
            }

            ButtonResult result = button.ButtonUp(HitTesting.Contains(buttonBounds, x, y));

            if (!result.Activated)
            {
                Console.WriteLine("Dock: press released without activating the button.");
            }

            ApplyButton(result);
        }

        public void CaptureLost()
        {
            dragField?.Release();
            dragField = null;
            ButtonResult result = button.CaptureLost();

            if (result.Changed)
            {
                Console.WriteLine("Dock: capture lost, press cancelled.");
            }

            ApplyButton(result);
        }

        // ---- Keyboard and focus ----

        /// <summary>The dock lost activation: stop the caret and dismiss it.</summary>
        public void Deactivated()
        {
            RunFocus(focus.Deactivated());
        }

        /// <summary>The caret's blink timer fired.</summary>
        public void BlinkTick()
        {
            caret.Toggle();
            UpdateCaret();
        }

        /// <summary>
        /// A key went down. Escape is handled by the focus rules. While a field has focus it takes the other
        /// keys first (so dock-level keys do nothing); otherwise dock-level keys apply.
        /// </summary>
        public void KeyDown(int virtualKey)
        {
            if (virtualKey == (int)VIRTUAL_KEY.VK_ESCAPE)
            {
                RunFocus(focus.EscapePressed());
                return;
            }

            if (focus.State == DockFocusState.Field)
            {
                // Read the modifier state for this queued message, not the current asynchronous state.
                bool control = (PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_CONTROL) & 0x8000) != 0;
                bool shift = (PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_SHIFT) & 0x8000) != 0;
                bool alt = (PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_MENU) & 0x8000) != 0;

                if (!alt && focusedField?.KeyDown(virtualKey, control, shift) == true)
                {
                    RunFocus(focus.FieldPressed());
                }

                return;
            }

            if (virtualKey == (int)VIRTUAL_KEY.VK_N)
            {
                AddItem();
            }
        }

        public void Character(char value)
        {
            if (focus.State == DockFocusState.Field && focusedField?.Character(value) == true)
            {
                // Restart the native timer too, so a keystroke just before a scheduled blink still
                // gets a full visible interval (including Enter in the multi-line field).
                RunFocus(focus.FieldPressed());
            }
        }

        private void SetFocusedField(TextField? next)
        {
            if (ReferenceEquals(focusedField, next))
            {
                return;
            }

            TextField? previous = focusedField;
            focusedField = next;
            previous?.SetFocused(false);
            next?.SetFocused(true);
        }

        private void RunFocus(IReadOnlyList<DockFocusCommand> commands)
        {
            foreach (DockFocusCommand command in commands)
            {
                switch (command)
                {
                    case DockFocusCommand.StartCaretBlink:
                        caret.Reset();
                        setCaretBlink(true);
                        UpdateCaret();
                        break;

                    case DockFocusCommand.StopCaretBlink:
                        caret.Reset();
                        setCaretBlink(false);
                        SetFocusedField(null);
                        UpdateCaret();
                        break;

                    case DockFocusCommand.Dismiss:
                        dismiss();
                        break;
                }
            }
        }

        // ---- State changes ----

        private void ApplyButton(ButtonResult result)
        {
            if (result.Activated)
            {
                AddItem();
            }
            else if (result.Changed)
            {
                invalidate(buttonBounds.Inflate(ButtonRedrawMargin));
            }
        }

        /// <summary>Adds an item (a dot that buds from the previous one). Used by the button and by the N key.</summary>
        private void AddItem()
        {
            activations++;
            dots.TryAdd(Now());
            Console.WriteLine($"Dock: item added ({activations} so far).");
            invalidate(headerBounds);
        }

        // ---- Drawing ----

        /// <summary>Draws the whole dock (width and height in logical units).</summary>
        public void Draw(float width, float height)
        {
            float scale = (float)Placement.BaseDpi / dpi;

            devices.FillRoundedRectangle(
                0,
                0,
                width,
                height,
                DockCornerRadius,
                new D2D1_COLOR_F { r = 0.10f, g = 0.12f, b = 0.16f, a = 0.90f });

            headerField!.Draw();
            areaField!.Draw();
            DrawActivationDots();
            DrawButton(scale);
            DrawTiles(height);
        }

        /// <summary>One dot per item, in the header after the field, in its shape at this instant.</summary>
        private void DrawActivationDots()
        {
            float centerY = (float)DockContentLayout.HeaderHeight / 2;
            var white = new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.85f };

            foreach (DotRect dot in dots.Rects(Now()))
            {
                if (dot.Width <= 0 || dot.Height <= 0)
                {
                    continue;
                }

                // A capsule: fully rounded ends, so a stretched dot looks like a stretched cell.
                devices.FillRoundedRectangle(
                    dot.Left,
                    centerY - dot.Height / 2,
                    dot.Right,
                    centerY + dot.Height / 2,
                    Math.Min(dot.Width, dot.Height) / 2,
                    white);
            }
        }

        private void DrawButton(float scale)
        {
            float left = buttonBounds.X * scale;
            float top = buttonBounds.Y * scale;
            float right = buttonBounds.Right * scale;
            float bottom = buttonBounds.Bottom * scale;

            D2D1_COLOR_F fill = button.Visual switch
            {
                ButtonVisual.Pressed => new D2D1_COLOR_F { r = 0.16f, g = 0.42f, b = 0.78f, a = 1 },
                ButtonVisual.Hover => new D2D1_COLOR_F { r = 0.45f, g = 0.72f, b = 1.00f, a = 1 },
                _ => new D2D1_COLOR_F { r = 0.30f, g = 0.62f, b = 1.00f, a = 1 }
            };

            devices.FillRoundedRectangle(left, top, right, bottom, 8, fill);

            // The label, centered using the same measured size the button was sized from.
            text.DrawLine(
                ButtonLabel,
                ButtonTextStyle,
                (left + right) / 2 - labelSize.Width / 2,
                (top + bottom) / 2 - labelSize.Height / 2,
                new D2D1_COLOR_F { r = 1, g = 1, b = 1, a = 0.98f });
        }

        /// <summary>Placeholder tiles filling the area below the header, left of the multi-line text, each with a label.</summary>
        private void DrawTiles(float height)
        {
            const float padding = 24;
            const float gap = 16;
            const float tileWidth = 150;
            const float tileHeight = 100;

            int index = 0;

            for (float y = (float)DockContentLayout.HeaderHeight; y + tileHeight <= height - padding; y += tileHeight + gap)
            {
                for (float x = padding; x + tileWidth <= tilesRight; x += tileWidth + gap)
                {
                    devices.FillRoundedRectangle(
                        x,
                        y,
                        x + tileWidth,
                        y + tileHeight,
                        12,
                        TileColors[index % TileColors.Length]);

                    // Inset by 10 on every side; the text is clipped to this box.
                    (string label, bool wrap) = TileLabels[index % TileLabels.Length];
                    text.DrawInBox(
                        label,
                        TileTextStyle,
                        x + 10,
                        y + 10,
                        tileWidth - 20,
                        tileHeight - 20,
                        wrap,
                        new D2D1_COLOR_F { r = 0.07f, g = 0.09f, b = 0.12f, a = 1 });
                    index++;
                }
            }
        }
    }

    /// <summary>Owns the (at most one) dock and applies the commands from <see cref="DockVisibilityModel"/>.</summary>
    private sealed class DockController : IDisposable
    {
        private readonly GraphicsDevices devices;
        private readonly TextService text;
        private readonly DockVisibilityModel model = new();
        private readonly PanelAnimator animator;
        private readonly DockContent content;

        private FloatingPanel? dock;
        private MonitorInfo summonMonitor;

        // Frames for the dots (they are drawn into the dock's surface, not their own visuals). One more
        // frame is drawn after they stop, to show the settled state.
        private bool dotsFinalFrame;
        private long dotsLastFrame;
        private int dotFrames;
        private double dotLongestGapMilliseconds;
        private double dotRedrawMilliseconds;
        private double dotLongestRedrawMilliseconds;

        public DockController(GraphicsDevices devices, TextService text)
        {
            this.devices = devices;
            this.text = text;
            animator = new PanelAnimator(devices, SummonTravel);
            content = new DockContent(
                devices,
                text,
                rect => dock?.Redraw(rect),
                () => Execute(model.DismissRequested()),
                SetCaretBlink,
                rectangle => dock?.SetNativeCaret(rectangle));
        }

        public bool IsAnimating => animator.Running || (dock is not null && (dotsFinalFrame || content.DotsAnimating));

        public void Dispose()
        {
            dock?.Dispose();
            dock = null;
        }

        /// <summary>The hotkey was pressed. A summon goes to the monitor under the cursor at this moment.</summary>
        public void Toggle()
        {
            summonMonitor = Monitors.FromCursor();
            Execute(model.Toggle());
        }

        /// <summary>Starts or stops the caret's blink timer (which exists only while the field has focus).</summary>
        private void SetCaretBlink(bool on)
        {
            if (!on)
            {
                dock?.StopInputTimer();
                return;
            }

            // The system's caret blink time; it can be "never" (the caret stays solid) or unset.
            uint interval = PInvoke.GetCaretBlinkTime();

            if (interval == uint.MaxValue)
            {
                dock?.StopInputTimer();
            }
            else
            {
                dock?.StartInputTimer(interval == 0 ? DefaultCaretBlinkMilliseconds : interval);
            }
        }

        private void Execute(IReadOnlyList<DockCommand> commands)
        {
            foreach (DockCommand command in commands)
            {
                switch (command)
                {
                    case DockCommand.Summon:
                        StartSummon();
                        break;

                    case DockCommand.BeginDismiss:
                        // Destroying the input window ends any capture and the caret timer, and Windows then
                        // activates another window (normally the one that was in front), so forget the state.
                        dock?.DestroyInput();
                        content.Reset();
                        dotsFinalFrame = false;
                        animator.Start(PanelAnimation.Dismiss);
                        Console.WriteLine("Dock: dismiss.");
                        Console.WriteLine($"Dock: {text.CacheReport()}");
                        break;

                    case DockCommand.Recover:
                        animator.Start(PanelAnimation.Recover);
                        CreateDockInput();
                        Console.WriteLine("Dock: dismissal interrupted, recovering.");
                        break;
                }
            }
        }

        private void StartSummon()
        {
            BarLayout layout = DockPlacement.Bottom(summonMonitor.WorkArea, summonMonitor.Dpi, Preset);
            content.Layout(layout.VisualInWindow.Width, summonMonitor.Dpi);

            dock = new FloatingPanel(
                devices,
                layout,
                summonMonitor.Dpi,
                Style,
                content.Draw,
                "ScratchGround dock");

            // The caret is its own small visual above the dock: blinking it changes visual properties only.
            (int caretWidth, int caretHeight) = content.CaretOverlaySize;
            content.AttachCaretOverlay(dock.CreateOverlay(caretWidth, caretHeight, content.DrawCaretGlyph));

            animator.PrepareSummon(dock);
            dock.Show();
            animator.Start(PanelAnimation.Summon);
            CreateDockInput();
            Console.WriteLine($"Dock: summon, visible dock {layout.Visual}, DPI {summonMonitor.Dpi}.");
        }

        /// <summary>
        /// Creates the dock's input window as an activating window and gives it the keyboard, so Escape and the
        /// field work from the moment the dock appears. Windows may refuse to move the foreground; the log says so.
        /// </summary>
        private void CreateDockInput()
        {
            if (dock is null)
            {
                return;
            }

            dock.CreateInput("ScratchGround dock input", CreateInputRegion(), activating: true);

            Console.WriteLine(dock.Activate()
                ? "Dock: activated; it has the keyboard."
                : "Dock: Windows did not let the dock take the foreground; click the dock to give it the keyboard.");
        }

        private InputRegion CreateInputRegion()
        {
            return new InputRegion
            {
                PointerMoved = content.PointerMoved,
                TextCursor = content.WantsTextCursor,
                Left = content.PointerLeft,
                ButtonDown = content.ButtonDown,
                ButtonUp = content.ButtonUp,
                Wheel = content.Wheel,
                CaptureLost = content.CaptureLost,
                KeyDown = content.KeyDown,
                Character = content.Character,
                KeyboardFocusChanged = content.KeyboardFocusChanged,
                Timer = content.BlinkTick,
                ActivationChanged = active =>
                {
                    if (!active)
                    {
                        Console.WriteLine("Dock: lost activation.");
                        content.Deactivated();
                    }
                }
            };
        }

        /// <summary>Produces one frame: the panel animation if one is running, and the dots if they are moving.</summary>
        public void Tick()
        {
            if (dock is null)
            {
                return;
            }

            if (animator.Running && animator.Advance(dock))
            {
                FinishPanelAnimation(dock);
            }

            if (dock is not null)
            {
                RedrawDots(dock);
            }
        }

        private void FinishPanelAnimation(FloatingPanel finished)
        {
            if (animator.Kind == PanelAnimation.Dismiss)
            {
                finished.Dispose();
                dock = null;
            }

            Execute(model.TransitionFinished());
        }

        /// <summary>
        /// Redraws the dots' rectangle with their shapes at this instant. This is the cost of animating things
        /// that are not their own visuals: a partial redraw (clear, replay the content clipped to the rectangle)
        /// and a commit, every frame, until they settle; the console reports it.
        /// </summary>
        private void RedrawDots(FloatingPanel target)
        {
            bool moving = content.DotsAnimating;

            if (!moving && !dotsFinalFrame)
            {
                return;
            }

            long now = Stopwatch.GetTimestamp();

            if (!dotsFinalFrame)
            {
                // The first frame of a new run.
                dotFrames = 0;
                dotLongestGapMilliseconds = 0;
                dotRedrawMilliseconds = 0;
                dotLongestRedrawMilliseconds = 0;
            }
            else
            {
                dotLongestGapMilliseconds = Math.Max(
                    dotLongestGapMilliseconds,
                    Stopwatch.GetElapsedTime(dotsLastFrame, now).TotalMilliseconds);
            }

            dotsLastFrame = now;

            if (content.DotsDirtyRect() is PixelRect rect)
            {
                long before = Stopwatch.GetTimestamp();
                target.Redraw(rect);
                double milliseconds = Stopwatch.GetElapsedTime(before).TotalMilliseconds;

                dotFrames++;
                dotRedrawMilliseconds += milliseconds;
                dotLongestRedrawMilliseconds = Math.Max(dotLongestRedrawMilliseconds, milliseconds);
            }

            dotsFinalFrame = moving;

            if (!moving)
            {
                Console.WriteLine(
                    $"Dock: dots settled after {dotFrames} frames; redraw CPU time per frame average {dotRedrawMilliseconds / Math.Max(1, dotFrames):F2} ms, longest {dotLongestRedrawMilliseconds:F2} ms (not GPU time); longest gap between frames {dotLongestGapMilliseconds:F1} ms. Idle.");
            }
        }
    }
}
