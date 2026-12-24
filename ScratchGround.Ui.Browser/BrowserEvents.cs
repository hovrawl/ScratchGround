namespace ScratchGround;

/// <summary>
/// The event kinds scratchground.js sends through the host's event callback, and their numbers, in the order the
/// module writes them. Keep in step with the <c>EVENT_</c> constants in wwwroot/scratchground.js.
/// </summary>
internal static class BrowserEvents
{
    internal const int MaxArguments = 8;

    /// <summary>The canvas was laid out: CSS width, CSS height, device pixel ratio.</summary>
    internal const int Resize = 0;

    /// <summary>Pointer: action (0 move, 1 down, 2 up, 3 leave, 4 cancel), x, y, DOM button, kind (0 mouse,
    /// 1 touch, 2 pen), pointer id, modifiers.</summary>
    internal const int Pointer = 1;

    /// <summary>The canvas lost pointer capture: pointer id.</summary>
    internal const int LostPointerCapture = 2;

    /// <summary>Wheel: x, y, delta x, delta y, delta mode, modifiers.</summary>
    internal const int Wheel = 3;

    /// <summary>Key: down (1) or up (0), repeat, modifiers; the text is the DOM <c>code</c>.</summary>
    internal const int Key = 4;

    /// <summary>Typed or pasted text, in the text; no numbers.</summary>
    internal const int Text = 5;

    /// <summary>Focus: 1 gained, 0 lost.</summary>
    internal const int Focus = 6;

    /// <summary>A caret blink tick; no numbers.</summary>
    internal const int CaretTick = 7;

    /// <summary>Pinch: phase (0 start, 1 change), midpoint x, midpoint y, scale since the last pinch event,
    /// modifiers.</summary>
    internal const int Pinch = 8;

    /// <summary>The system's colour scheme: 0 not known, 1 light, 2 dark.</summary>
    internal const int Appearance = 9;

    /// <summary>The canvas lost what it had drawn (a WebGL context came back after the GPU was lost); no numbers
    /// that matter. The next frame draws everything.</summary>
    internal const int Redraw = 10;

    internal static bool HasArguments(int kind) => kind is not (Text or CaretTick or Redraw);
}
