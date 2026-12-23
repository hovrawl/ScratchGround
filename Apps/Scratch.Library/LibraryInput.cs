using ScratchGround;

namespace Scratch.Library;

/// <summary>Turns the Windows host's input into the core's <see cref="UiInputEvent"/>, which the shared scene reads:
/// client pixels become DIPs with the event's DPI, a typed character becomes one-character text, and keys map by
/// name.</summary>
internal static class LibraryInput
{
    internal static UiInputEvent? FromWindows(WindowsUiInputEvent input) => input.ToUiInputEvent();

    internal static float ToDips(int pixels, uint dpi) => dpi == 0 ? pixels : pixels * 96f / dpi;

    internal static int ToPixels(float dips, uint dpi) => (int)MathF.Round(dpi == 0 ? dips : dips * dpi / 96f);
}
