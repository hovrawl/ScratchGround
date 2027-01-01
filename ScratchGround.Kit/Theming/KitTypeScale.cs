namespace ScratchGround.Kit;

/// <summary>The text styles an app uses, from the window title down to captions, in one family.</summary>
/// <remarks>
/// <see cref="Comfortable"/> is the size the Library and the Designer use; <see cref="Compact"/> is for dense tool
/// windows. Change one style with a record copy: <c>scale with { Title = scale.Title with { Size = 20 } }</c>.
/// </remarks>
/// <param name="Family">The font family every style uses.</param>
/// <param name="Title">A window or page title.</param>
/// <param name="Heading">A section or card heading.</param>
/// <param name="Section">A small label over a group, usually drawn in capitals or muted.</param>
/// <param name="Body">Running text.</param>
/// <param name="BodyStrong">Running text that needs weight, such as a selected row.</param>
/// <param name="Caption">Secondary text under or beside body text.</param>
/// <param name="Button">Button and tab labels.</param>
/// <param name="Field">Text a person types. 16 or more on touch, so iOS Safari doesn't zoom the page when the
/// browser host's hidden field takes focus; see <see cref="ForTouch"/>.</param>
public sealed record KitTypeScale(
    string Family,
    TextStyle Title,
    TextStyle Heading,
    TextStyle Section,
    TextStyle Body,
    TextStyle BodyStrong,
    TextStyle Caption,
    TextStyle Button,
    TextStyle Field)
{
    /// <summary>The family the built-in scales use: platform-resolved system UI font (Segoe UI Variable on Windows,
    /// SF Pro on Apple, <c>system-ui</c> on Web). Override via <see cref="WithFamily"/>.</summary>
    public const string DefaultFamily = TextStyle.SystemUi;

    /// <summary>The smallest field size that iOS Safari doesn't zoom into.</summary>
    public const float TouchFieldSize = 16;

    /// <summary>The roomy scale: 14 body text, 19 titles, 16 headings and fields.</summary>
    /// <param name="family">The font family; <see cref="DefaultFamily"/> when not given.</param>
    public static KitTypeScale Comfortable(string family = DefaultFamily) => new(
        family,
        Title: new(family, 19, 650),
        Heading: new(family, 16, 600),
        Section: new(family, 11, 700),
        Body: new(family, 14),
        BodyStrong: new(family, 14, 600),
        Caption: new(family, 12, 450),
        Button: new(family, 13, 600),
        Field: new(family, 16));

    /// <summary>The dense scale for tool windows: 12 body text, 16 titles, 13 fields.</summary>
    /// <param name="family">The font family; <see cref="DefaultFamily"/> when not given.</param>
    public static KitTypeScale Compact(string family = DefaultFamily) => new(
        family,
        Title: new(family, 16, 650),
        Heading: new(family, 14, 600),
        Section: new(family, 10, 700),
        Body: new(family, 12),
        BodyStrong: new(family, 12, 600),
        Caption: new(family, 11),
        Button: new(family, 12, 600),
        Field: new(family, 13));

    /// <summary>This scale with its field text at least <see cref="TouchFieldSize"/>, for when the last pointer was
    /// a finger.</summary>
    public KitTypeScale ForTouch() =>
        Field.Size >= TouchFieldSize ? this : this with { Field = Field with { Size = TouchFieldSize } };

    /// <summary>This scale in another family, keeping every size and weight.</summary>
    public KitTypeScale WithFamily(string family)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        return new(family, Title with { Family = family }, Heading with { Family = family }, Section with { Family = family },
            Body with { Family = family }, BodyStrong with { Family = family }, Caption with { Family = family },
            Button with { Family = family }, Field with { Family = family });
    }
}
