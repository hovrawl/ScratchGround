using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround.Designer.Web;

/// <summary>The calls into wwwroot/dialogs.js: the browser Designer's own HTML dialogs. Each resolves to the answer,
/// or an empty string when the person cancels.</summary>
internal static partial class WebDialogs
{
    internal const string ModuleName = "ScratchGround.Designer.Web.Dialogs";

    internal const string ModuleUrl = "../dialogs.js";

    /// <summary>Asks for a GitHub token. Resolves to JSON <c>{"Token": ..., "Remember": ...}</c>.</summary>
    [JSImport("askToken", ModuleName)]
    internal static partial Task<string> AskTokenAsync(string message, bool remember);

    /// <summary>Asks for the Designer agent's address and token. Resolves to JSON
    /// <c>{"Address": ..., "Token": ..., "Remember": ...}</c>; Token is empty to keep the saved one.</summary>
    [JSImport("askAgent", ModuleName)]
    internal static partial Task<string> AskAgentAsync(string message, string address, bool hasSavedToken);

    /// <summary>A filterable list to pick one item from. <paramref name="itemsJson"/> is an array of
    /// <c>{"Id", "Label", "Detail"}</c>; resolves to the chosen Id.</summary>
    [JSImport("chooseItem", ModuleName)]
    internal static partial Task<string> ChooseAsync(string title, string intro, string itemsJson, string selectedId);

    /// <summary>Shows the changed files with their diffs, and asks for a message and a branch. Resolves to JSON
    /// <c>{"Message": ..., "Branch": ...}</c>.</summary>
    [JSImport("reviewCommit", ModuleName)]
    internal static partial Task<string> ReviewCommitAsync(string reviewJson);
}
