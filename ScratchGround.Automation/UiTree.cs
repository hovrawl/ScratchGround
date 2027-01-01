using System.Globalization;
using System.Text;

namespace ScratchGround.Automation;

/// <summary>Reads a frame's elements as people do: names, text and visible areas rather than paths and options.</summary>
internal static class UiTree
{
    /// <summary>
    /// The elements that have a name, text or an action, one a line, indented under each other:
    /// <c>id [action] "text" role "name" (states) x,y widthxheight</c>. The role part is there for an
    /// editor and where the app gives one. Unnamed containers are left out.
    /// </summary>
    internal static string Write(ElementFrame frame, string? under = null)
    {
        var text = new StringBuilder();
        var shown = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ArrangedElement element in frame.Elements)
        {
            if (under is not null && !IsSelfOrInside(element.Path, under))
            {
                continue;
            }

            string? content = TextOf(element);
            string? action = element.Options.Interaction?.Action;
            if (element.Id is null && content is null && action is null)
            {
                continue;
            }

            int depth = 0;
            for (string? parent = Parent(element.Path); parent is not null; parent = Parent(parent))
            {
                if (shown.TryGetValue(parent, out int above))
                {
                    depth = above + 1;
                    break;
                }
            }

            shown[element.Path] = depth;
            text.Append(' ', depth * 2).Append(element.Id ?? "(unnamed)");
            if (element.Options.Interaction is not null)
            {
                text.Append(" [").Append(action).Append(']');
            }

            if (content is not null)
            {
                text.Append(" \"").Append(content.Replace("\n", "\\n", StringComparison.Ordinal)).Append('"');
            }

            // That a button is a button is plain from its action.
            if (Semantics.Known(element) is not null && Semantics.Of(frame, element) is { } semantics)
            {
                text.Append(' ').Append(Role(semantics.Role));
                if (semantics.Name is { } name && name != content)
                {
                    text.Append(" \"").Append(name.Replace("\n", "\\n", StringComparison.Ordinal)).Append('"');
                }

                if (semantics.States != UiStates.None)
                {
                    text.Append(" (").Append(States(semantics.States)).Append(')');
                }
            }

            DrawRect bounds = element.Bounds;
            text.Append(CultureInfo.InvariantCulture, $" {bounds.X:0.#},{bounds.Y:0.#} {bounds.Width:0.#}x{bounds.Height:0.#}");
            if (Visible(frame, element) is null)
            {
                text.Append(" (out of view)");
            }

            text.Append('\n');
        }

        return text.ToString().TrimEnd('\n');
    }

    /// <summary>A role as people write it: <c>radio button</c>.</summary>
    internal static string Role(UiRole role) => role switch
    {
        UiRole.CheckBox => "checkbox",
        UiRole.RadioButton => "radio button",
        UiRole.TabList => "tab list",
        UiRole.ListItem => "list item",
        UiRole.TreeItem => "tree item",
        UiRole.MenuItem => "menu item",
        UiRole.TextBox => "text box",
        UiRole.ProgressBar => "progress bar",
        UiRole.StatusBar => "status bar",
        UiRole.ScrollArea => "scroll area",
        _ => role.ToString().ToLowerInvariant()
    };

    internal static string States(UiStates states) => states.ToString().ToLowerInvariant();

    /// <summary>What an element itself shows: its label, or the text in its editor.</summary>
    internal static string? TextOf(ArrangedElement element) =>
        element.Options.EditableText?.Text ?? element.Options.Text?.Content;

    /// <summary>The part of an element that can be seen: its bounds inside its clipping ancestors and the viewport, or
    /// null when nothing of it shows.</summary>
    internal static DrawRect? Visible(ElementFrame frame, ArrangedElement element)
    {
        DrawRect? area = Intersect(element.Bounds, frame.Viewport);
        foreach (string path in element.ClipAncestors)
        {
            if (area is not { } seen)
            {
                return null;
            }

            if (frame.FindElement(path) is { } clip)
            {
                area = Intersect(seen, clip.Bounds);
            }
        }

        return area;
    }

    internal static string? Parent(string path) =>
        ElementPath.TryGetParent(path, out string? parent) ? parent : null;

    internal static bool IsSelfOrInside(string path, string ancestor) =>
        path.StartsWith(ancestor, StringComparison.Ordinal) &&
        (path.Length == ancestor.Length || path[ancestor.Length] == '/');

    /// <summary>A path as names: <c>root/toolbar/save</c>, with an unnamed element as its place among its siblings (<c>#2</c>).</summary>
    internal static string Name(string path)
    {
        var names = new List<string>();
        for (string? current = path; current is not null; current = Parent(current))
        {
            string segment = current[(Parent(current)?.Length ?? 0)..];
            int colon = segment.IndexOf(':');
            names.Add(segment.StartsWith("/n", StringComparison.Ordinal) && colon > 0 ? segment[(colon + 1)..] : $"#{segment[2..]}");
        }

        names.Reverse();
        return string.Join('/', names);
    }

    private static DrawRect? Intersect(DrawRect a, DrawRect b)
    {
        float left = Math.Max(a.X, b.X), top = Math.Max(a.Y, b.Y);
        float right = Math.Min(a.Right, b.Right), bottom = Math.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top ? new DrawRect(left, top, right - left, bottom - top) : null;
    }
}
