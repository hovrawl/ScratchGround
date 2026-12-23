using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround.Designer.Web;

/// <summary>The calls into wwwroot/dialogs.js: the browser Designer's own HTML dialogs. Each resolves to the answer,
/// or an empty string when the person cancels.</summary>
internal static partial class WebDialogs
{
    /// <summary>Called just before a dialog opens, so a loader for the work before it doesn't sit under the dialog
    /// while the person answers.</summary>
    internal static Action? Opening { get; set; }

    internal const string ModuleName = "ScratchGround.Designer.Web.Dialogs";

    internal const string ModuleUrl = "../dialogs.js";

    /// <summary>Asks for a GitHub token. Resolves to JSON <c>{"Token": ..., "Remember": ...}</c>.</summary>
    [JSImport("askToken", ModuleName)]
    private static partial Task<string> AskTokenJs(string message, bool remember);

    internal static Task<string> AskTokenAsync(string message, bool remember)
    {
        Opening?.Invoke();
        return AskTokenJs(message, remember);
    }

    /// <summary>Asks for the Designer agent's address and token. Resolves to JSON
    /// <c>{"Address": ..., "Token": ..., "Remember": ...}</c>; Token is empty to keep the saved one.</summary>
    [JSImport("askAgent", ModuleName)]
    private static partial Task<string> AskAgentJs(string message, string address, bool hasSavedToken);

    internal static Task<string> AskAgentAsync(string message, string address, bool hasSavedToken)
    {
        Opening?.Invoke();
        return AskAgentJs(message, address, hasSavedToken);
    }

    /// <summary>A filterable list to pick one item from. <paramref name="itemsJson"/> is an array of
    /// <c>{"Id", "Label", "Detail"}</c>; resolves to the chosen Id.</summary>
    [JSImport("chooseItem", ModuleName)]
    private static partial Task<string> ChooseJs(string title, string intro, string itemsJson, string selectedId);

    internal static Task<string> ChooseAsync(string title, string intro, string itemsJson, string selectedId)
    {
        Opening?.Invoke();
        return ChooseJs(title, intro, itemsJson, selectedId);
    }

    /// <summary>Shows the changed files with their diffs, and asks for a message and a branch. Resolves to JSON
    /// <c>{"Message": ..., "Branch": ...}</c>.</summary>
    [JSImport("reviewCommit", ModuleName)]
    private static partial Task<string> ReviewCommitJs(string reviewJson);

    internal static Task<string> ReviewCommitAsync(string reviewJson)
    {
        Opening?.Invoke();
        return ReviewCommitJs(reviewJson);
    }
}
