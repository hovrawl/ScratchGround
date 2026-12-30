namespace ScratchGround;

/// <summary>
/// What an element is and what to call it, for those who can't go by its looks: tests, assistants, and later screen
/// readers. It changes nothing on screen.
/// </summary>
/// <remarks>
/// Most elements need none. One with an <see cref="ElementOptions.Interaction"/> is a <see cref="UiRole.Button"/> named by
/// the text in it, one with <see cref="ElementOptions.EditableText"/> a <see cref="UiRole.TextBox"/>, and one with
/// <see cref="ElementOptions.Text"/> a <see cref="UiRole.Text"/>. Give it where that is wrong or not enough: a button with only an
/// icon, a tab, something that is on or off.
/// </remarks>
/// <param name="Role">What it is.</param>
/// <param name="Name">What to call it, as a person would. Null for the text in it, or for no name when it holds other things,
/// such as a dialog or a list.</param>
/// <param name="States">What state it is in.</param>
/// <param name="Value">What it is set to, such as a slider's position. Null for an editor's own text, or none.</param>
/// <example>
/// <code>
/// using (ui.OpenElement("close", new ElementOptions
/// {
///     Interaction = new ElementInteraction("close"),
///     Semantics = new ElementSemantics(UiRole.Button, "Close window")
/// })) { /* an icon */ }
/// </code>
/// </example>
public readonly record struct ElementSemantics(
    UiRole Role,
    string? Name = null,
    UiStates States = UiStates.None,
    string? Value = null);

/// <summary>What an element is. The names are those screen readers and the web use.</summary>
public enum UiRole
{
    /// <summary>Nothing worth mentioning: decoration, or a box that only arranges what is in it.</summary>
    None,

    /// <summary>Things that belong together.</summary>
    Group,

    /// <summary>Text to read.</summary>
    Text,

    /// <summary>A heading.</summary>
    Heading,

    /// <summary>Something to press.</summary>
    Button,

    /// <summary>Something that goes somewhere when pressed.</summary>
    Link,

    /// <summary>A box to tick.</summary>
    CheckBox,

    /// <summary>A switch that is on or off.</summary>
    Switch,

    /// <summary>One of a few, of which one is chosen.</summary>
    RadioButton,

    /// <summary>A tab.</summary>
    Tab,

    /// <summary>The tabs together.</summary>
    TabList,

    /// <summary>A list.</summary>
    List,

    /// <summary>One item of a list.</summary>
    ListItem,

    /// <summary>A tree.</summary>
    Tree,

    /// <summary>One item of a tree.</summary>
    TreeItem,

    /// <summary>A menu.</summary>
    Menu,

    /// <summary>One item of a menu.</summary>
    MenuItem,

    /// <summary>A field to type in.</summary>
    TextBox,

    /// <summary>A handle to drag along a range.</summary>
    Slider,

    /// <summary>How far along something is.</summary>
    ProgressBar,

    /// <summary>A picture that says something.</summary>
    Image,

    /// <summary>A dialog over the rest.</summary>
    Dialog,

    /// <summary>A bar of controls.</summary>
    Toolbar,

    /// <summary>A line that says how things stand.</summary>
    StatusBar,

    /// <summary>An area that scrolls.</summary>
    ScrollArea
}

/// <summary>What state an element is in.</summary>
[Flags]
public enum UiStates
{
    /// <summary>Nothing in particular.</summary>
    None = 0,

    /// <summary>It is the chosen one: a tab, a row.</summary>
    Selected = 1,

    /// <summary>It is ticked or on.</summary>
    Checked = 2,

    /// <summary>What belongs to it is showing.</summary>
    Expanded = 4,

    /// <summary>What belongs to it is folded away.</summary>
    Collapsed = 8,

    /// <summary>It can't be used now.</summary>
    Disabled = 16,

    /// <summary>It has the keyboard.</summary>
    Focused = 32
}

/// <summary>Works out what an element is where the app doesn't say.</summary>
internal static class Semantics
{
    /// <summary>The element's role, name, value and states, or null when there is nothing to say of it.</summary>
    internal static ElementSemantics? Of(ElementFrame frame, ArrangedElement element)
    {
        ElementOptions options = element.Options;
        ElementSemantics semantics = Known(element) ?? new ElementSemantics(
            options.Interaction is not null ? UiRole.Button
            : options.Text is not null ? UiRole.Text
            : options.Clip is { } clip && (clip.ScrollsX || clip.ScrollsY) ? UiRole.ScrollArea
            : UiRole.None);
        return semantics.Role switch
        {
            UiRole.None => null,
            // What is typed in it isn't what it is called.
            UiRole.TextBox => semantics with { Value = semantics.Value ?? options.EditableText?.Text ?? options.Text?.Content },
            UiRole.Text or UiRole.Heading or UiRole.Button or UiRole.Link or UiRole.CheckBox or UiRole.Switch or
                UiRole.RadioButton or UiRole.Tab or UiRole.ListItem or UiRole.TreeItem or UiRole.MenuItem =>
                semantics with { Name = semantics.Name ?? TextIn(frame, element) },
            // The text in a dialog or a list is what it holds, not what it is called.
            _ => semantics
        };
    }

    /// <summary>What can't be worked out from the element's text and interaction: what the app said, and that it is an
    /// editor with the keyboard or without.</summary>
    internal static ElementSemantics? Known(ArrangedElement element)
    {
        if (element.Options.EditableText is not { } editor)
        {
            return element.Options.Semantics;
        }

        ElementSemantics said = element.Options.Semantics ?? new ElementSemantics(UiRole.TextBox);
        return editor.Focused ? said with { States = said.States | UiStates.Focused } : said;
    }

    private static string? TextIn(ElementFrame frame, ArrangedElement element)
    {
        if (element.Options.Text is { } own)
        {
            return own.Content;
        }

        var parts = new List<string>();
        foreach (ArrangedElement inside in frame.Elements)
        {
            if (inside.Path.Length > element.Path.Length && inside.Path[element.Path.Length] == '/' &&
                inside.Path.StartsWith(element.Path, StringComparison.Ordinal) && inside.Options.Text is { Content.Length: > 0 } text)
            {
                parts.Add(text.Content);
            }
        }

        return parts.Count == 0 ? null : string.Join(' ', parts);
    }
}
