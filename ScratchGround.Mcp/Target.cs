using System.Globalization;
using ScratchGround.Testing;

namespace ScratchGround.Mcp;

/// <summary>
/// How an assistant names an element in one string: an id (<c>save</c>), <c>text=Save</c> or <c>action=pick:3</c>, one
/// inside another with <c>&gt;</c> (<c>list &gt; remove</c>), and one of several with a number from 0
/// (<c>remove[1]</c>).
/// </summary>
internal static class Target
{
    internal static UiElement Find(UiApp app, string target)
    {
        UiElement? found = null;
        foreach (string part in target.Split(" > ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            string name = part;
            int? index = null;
            if (name.EndsWith(']') && name.LastIndexOf('[') is > 0 and var open &&
                int.TryParse(name.AsSpan(open + 1, name.Length - open - 2), NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                (name, index) = (name[..open], number);
            }

            found = name switch
            {
                _ when Value("text=") is { } text => found?.GetByText(text) ?? app.GetByText(text),
                _ when Value("text~") is { } text => found?.GetByText(text, exact: false) ?? app.GetByText(text, exact: false),
                _ when Value("action=") is { } action => found?.GetByAction(action) ?? app.GetByAction(action),
                _ => found?.Get(name) ?? app.Get(name)
            };
            found = index is { } nth ? found.Nth(nth) : found;

            string? Value(string kind) => name.StartsWith(kind, StringComparison.Ordinal) && name.Length > kind.Length ? name[kind.Length..] : null;
        }

        return found ?? throw new UiTestException("Say which element.");
    }
}
