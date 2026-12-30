using System.Runtime.InteropServices.JavaScript;

namespace ScratchGround.Designer.Web;

/// <summary>
/// The calls into wwwroot/designer-web.js: file pickers, downloads and browser storage. Every call goes from C# into
/// JavaScript; results come back as promises.
/// </summary>
internal static partial class WebFiles
{
    internal const string ModuleName = "ScratchGround.Designer.Web";

    /// <summary>Where the page puts designer-web.js, relative to .NET's <c>_framework</c> folder.</summary>
    internal const string ModuleUrl = "../designer-web.js";

    /// <summary>Asks for a file. Resolves to JSON <c>{"name": ..., "text": ...}</c>, or an empty string when the
    /// person cancels. Where the browser has the File System Access pickers (Chrome, Edge) the file can later be
    /// saved in place with <see cref="SaveAsync"/>.</summary>
    [JSImport("openFile", ModuleName)]
    internal static partial Task<string> OpenFileAsync(string accept);

    /// <summary>Saves text: back to the file last opened or saved under <paramref name="name"/> where the browser
    /// allows it, else through a save picker, else as a download. Resolves to the name saved under, or an empty string
    /// when the person cancels.</summary>
    [JSImport("saveFile", ModuleName)]
    internal static partial Task<string> SaveAsync(string name, string text, bool pickNewFile);

    /// <summary>Downloads text as a file.</summary>
    [JSImport("download", ModuleName)]
    internal static partial void Download(string name, string text);

    /// <summary>Reads a value from the Designer's browser storage (IndexedDB); an empty string when there is none.</summary>
    [JSImport("storeGet", ModuleName)]
    internal static partial Task<string> StoreGetAsync(string key);

    /// <summary>Writes a value to the Designer's browser storage, and asks once for persistent storage so the browser
    /// keeps it.</summary>
    [JSImport("storePut", ModuleName)]
    internal static partial Task StorePutAsync(string key, string value);

    /// <summary>Removes a value from the Designer's browser storage.</summary>
    [JSImport("storeDelete", ModuleName)]
    internal static partial Task StoreDeleteAsync(string key);

    /// <summary>The theme chosen on this device: <c>System</c>, <c>Light</c> or <c>Dark</c>.</summary>
    [JSImport("themeGet", ModuleName)]
    internal static partial string ThemeGet();

    /// <summary>Remembers the chosen theme on this device and puts it on the page and its dialogs.</summary>
    [JSImport("themeSet", ModuleName)]
    internal static partial void ThemeSet(string choice);

    /// <summary>Whether the page runs on an Apple platform, where shortcuts use Command.</summary>
    [JSImport("isApple", ModuleName)]
    internal static partial bool IsApple();

    /// <summary>True when the page's main pointer is a finger, so the Designer starts with touch-sized controls.</summary>
    [JSImport("isTouchFirst", ModuleName)]
    internal static partial bool IsTouchFirst();
}
