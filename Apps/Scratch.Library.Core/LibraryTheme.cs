using ScratchGround;

namespace Scratch.Library;

// The library's look, kept in step with the Designer's: dark surfaces, one sans family, edges of anything you can
// press at 3:1 or more against what they sit on, and controls 36 tall for a finger or 30 for a mouse.
internal static class LibraryTheme
{
    public static readonly DrawColor WindowSurface = new(0.055f, 0.070f, 0.105f);
    public static readonly DrawColor ChromeSurface = new(0.080f, 0.100f, 0.150f);
    public static readonly DrawColor PanelSurface = new(0.072f, 0.090f, 0.135f);
    public static readonly DrawColor CardSurface = new(0.085f, 0.105f, 0.155f);
    public static readonly DrawColor CardSelected = new(0.105f, 0.145f, 0.225f);
    public static readonly DrawColor PanelBorder = new(0.19f, 0.24f, 0.35f);
    public static readonly DrawColor ControlBorder = new(0.37f, 0.43f, 0.56f);
    public static readonly DrawColor AccentFill = new(0.18f, 0.34f, 0.62f);
    public static readonly DrawColor AccentBorder = new(0.36f, 0.56f, 0.90f);
    public static readonly DrawColor ButtonSurface = new(0.12f, 0.15f, 0.22f);
    public static readonly DrawColor InputSurface = new(0.05f, 0.065f, 0.10f);
    public static readonly DrawColor DangerSurface = new(0.34f, 0.13f, 0.16f);
    public static readonly DrawColor DangerBorder = new(0.70f, 0.32f, 0.36f);
    public static readonly DrawColor Foreground = new(0.93f, 0.95f, 0.99f);
    public static readonly DrawColor Muted = new(0.64f, 0.71f, 0.82f);
    public static readonly DrawColor Progress = new(0.36f, 0.66f, 0.92f);
    public static readonly DrawColor HoverLayer = new(1f, 1f, 1f, 0.07f);
    public static readonly DrawColor PressLayer = new(1f, 1f, 1f, 0.14f);
    public static readonly DrawColor Scrim = new(0.02f, 0.03f, 0.05f, 0.62f);

    public const string Family = "Segoe UI";
    public static readonly TextStyle Title = new(Family, 17, 650);
    public static readonly TextStyle Heading = new(Family, 15, 650);
    public static readonly TextStyle Section = new(Family, 11, 700);
    public static readonly TextStyle Body = new(Family, 14);
    public static readonly TextStyle BodyStrong = new(Family, 14, 600);
    public static readonly TextStyle Caption = new(Family, 12);
    public static readonly TextStyle Button = new(Family, 13, 600);
    public static readonly TextStyle CoverTitle = new(Family, 12, 700);
    public static readonly TextStyle CoverAuthor = new(Family, 10);
    // 16 px so iOS Safari doesn't zoom the page when the hidden field takes focus.
    public static readonly TextStyle Field = new(Family, 16);

    // Generated covers: muted cloth colours, picked by the book's key so a book keeps its colour.
    public static readonly DrawColor[] CoverColors =
    [
        new(0.36f, 0.20f, 0.24f),
        new(0.17f, 0.29f, 0.36f),
        new(0.22f, 0.32f, 0.22f),
        new(0.38f, 0.29f, 0.15f),
        new(0.27f, 0.22f, 0.38f),
        new(0.16f, 0.30f, 0.30f),
        new(0.34f, 0.24f, 0.18f),
    ];
}
