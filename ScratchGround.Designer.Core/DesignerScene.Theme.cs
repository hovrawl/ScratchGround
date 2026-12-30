using ScratchGround;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;

namespace ScratchGround.Designer;

// The Designer's theme: light, dark, or whichever the system asks for. The scene holds the choice and draws with it;
// the shell that hosts it keeps the choice between visits (a settings file on the desktop, browser storage on the web).
internal sealed partial class DesignerScene
{
    private const string ThemeMenuAction = "theme-menu";
    private const string ThemePickPrefix = "theme-pick:";
    private const string ThemePopupId = "theme";
    private const float ThemeMenuWidth = 184;

    private static readonly (KitThemePreference Preference, string Label, DesignerIcon Icon)[] ThemeChoices =
    [
        (KitThemePreference.System, "System", DesignerIcon.Screen),
        (KitThemePreference.Light, "Light", DesignerIcon.Sun),
        (KitThemePreference.Dark, "Dark", DesignerIcon.Moon)
    ];

    private readonly KitPopups popups = new();
    private DesignerTheme theme = DesignerTheme.Light;
    private KitThemePreference themePreference = KitThemePreference.System;
    // The press that opened or closed the menu also activates its button when it lifts; that activation does nothing.
    private bool themePressHandled;

    /// <summary>Raised when the person picks a theme, for the shell to remember.</summary>
    internal event Action<KitThemePreference>? ThemePreferenceChanged;

    /// <summary>The person's choice. Set it at start from what the shell remembered; setting it raises nothing.</summary>
    internal KitThemePreference ThemePreference
    {
        get => themePreference;
        set => themePreference = value;
    }

    /// <summary>The theme the last frame was described in.</summary>
    internal DesignerTheme Theme => theme;

    internal bool IsThemeMenuOpen => popups.IsOpen(ThemePopupId);

    private void ResolveTheme(UiAppearance appearance)
    {
        theme = DesignerTheme.Resolve(themePreference, appearance);
        editing.Colors = theme.Kit;
    }

    private void PickTheme(KitThemePreference preference)
    {
        popups.Close();
        if (themePreference == preference)
        {
            return;
        }

        themePreference = preference;
        ThemePreferenceChanged?.Invoke(preference);
    }

    // The menu opens and closes on the press, before anything else sees it, and a press outside only closes it.
    private bool HandleThemeMenuInput(UiInputEvent input)
    {
        if (input.Kind == UiInputKind.PointerDown)
        {
            themePressHandled = input.Button == UiPointerButton.Primary && ActionAt(input) == ThemeMenuAction;
        }

        if (popups.Update(input))
        {
            return true;
        }

        if (themePressHandled && input.Kind == UiInputKind.PointerDown)
        {
            editing.Blur();
            popups.Open(ThemePopupId, input);
            return true;
        }

        // While the menu is up, a press on it goes nowhere else: its rows act when the press lifts.
        return IsThemeMenuOpen && input.Kind == UiInputKind.PointerDown;
    }

    private bool HandleThemeAction(string action)
    {
        if (action == ThemeMenuAction)
        {
            if (!themePressHandled && !popups.Close())
            {
                popups.Open(ThemePopupId, themeButtonBounds, ThemeMenuAction);
            }

            themePressHandled = false;
            return true;
        }

        if (action.StartsWith(ThemePickPrefix, StringComparison.Ordinal))
        {
            if (Enum.TryParse(action[ThemePickPrefix.Length..], out KitThemePreference preference))
            {
                PickTheme(preference);
            }

            return true;
        }

        return action == KitPopups.CardId;
    }

    private DrawRect themeButtonBounds;

    private void RememberThemeButton(ElementFrame frame)
    {
        if (frame.Elements.FirstOrDefault(element => element.Id == "btn-theme") is { } button)
        {
            themeButtonBounds = button.Bounds;
        }
    }

    // The button shows the choice, not the result: a screen while the Designer follows the system.
    private void DescribeThemeButton(UiBuilder ui)
    {
        (_, string label, DesignerIcon icon) = ThemeChoices.First(choice => choice.Preference == themePreference);
        DescribeIconButton(ui, "btn-theme", icon, $"Theme: {label}", ThemeMenuAction, quiet: !IsThemeMenuOpen);
    }

    private void DescribeThemeMenu(UiBuilder ui)
    {
        if (!IsThemeMenuOpen)
        {
            return;
        }

        using (popups.OpenCard(ui, theme.Kit, ThemeMenuWidth))
        {
            foreach ((KitThemePreference preference, string label, DesignerIcon icon) in ThemeChoices)
            {
                using (ui.OpenElement($"theme-{preference}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(ControlHeight),
                        Sides = new ElementPadding(8, 0, 8, 0),
                        AlignY = ElementAlign.Center
                    },
                    Interaction = new ElementInteraction(ThemePickPrefix + preference, 5),
                    PaintAspects = [TextButtonName]
                }))
                {
                    DescribeIconSlot(ui, icon, Foreground);
                    using (ui.OpenElement("lbl", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                        Text = new ElementText(label, BodyStyle, Foreground)
                    })) { }

                    if (preference == themePreference)
                    {
                        using (ui.OpenElement("on", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Fixed(IconSize), Height = ElementSize.Fixed(IconSize) },
                            PaintAspects = [new DesignerIconAspect(DesignerIcon.Check, theme.Kit.AccentBorder)]
                        })) { }
                    }
                }
            }
        }
    }
}
