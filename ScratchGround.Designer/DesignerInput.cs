using ScratchGround;

namespace ScratchGround.Designer;

/// <summary>
/// Turns the Windows host's input into the core's <see cref="UiInputEvent"/>, which the shared Designer engine reads.
/// </summary>
/// <remarks>
/// Positions go from client pixels to DIPs with the event's DPI, a typed character becomes one-character text, and
/// keys and buttons map by name (every <see cref="WindowsUiKey"/> has a <see cref="UiKey"/> of the same name).
/// Dropped files have no core equivalent and the Designer doesn't use them, so they map to null.
/// </remarks>
internal static class DesignerInput
{
    internal static UiInputEvent? FromWindows(WindowsUiInputEvent input) => input.ToUiInputEvent();

    /// <summary>Client pixels to DIPs, as the engine read them before the split.</summary>
    internal static float ToDips(int pixels, uint dpi) => dpi == 0 ? pixels : pixels * 96f / dpi;

    /// <summary>DIPs back to whole pixels with the same DPI. A delta between two positions read with
    /// <see cref="ToDips"/> comes back as the exact pixel delta.</summary>
    internal static int ToPixels(float dips, uint dpi) => (int)MathF.Round(dpi == 0 ? dips : dips * dpi / 96f);
}
