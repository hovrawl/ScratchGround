using Microsoft.Win32;

namespace ScratchGround.Kit;

/// <summary>Where <see cref="KitStartupRegistration"/> reads and writes its value; the current user's registry
/// unless a test gives another.</summary>
public interface IKitRegistryStore
{
    /// <summary>The string value, or null when there is none.</summary>
    string? Read(string keyPath, string valueName);

    /// <summary>Writes a string value, creating the key.</summary>
    void Write(string keyPath, string valueName, string value);

    /// <summary>Deletes a value if it is there.</summary>
    void Delete(string keyPath, string valueName);
}

/// <summary>
/// Starts an app when the user signs in to Windows, through the current user's Run key. The Bar and the Dock had this
/// same code.
/// </summary>
/// <remarks>
/// The registered command is the app's own .exe in quotes. A path that isn't a full path to an existing .exe, is
/// dotnet.exe, holds quotes or shell characters, or is longer than 260 characters is refused, so a debug run can't
/// register itself by mistake.
/// </remarks>
public sealed class KitStartupRegistration
{
    /// <summary>The current user's Run key.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const int MaxCommandLength = 260;
    private static readonly char[] Forbidden = ['"', '\'', '&', ';', '|', '^', '%', '`', '*', '?', '<', '>'];

    private readonly string name;
    private readonly IKitRegistryStore store;
    private readonly Func<string?> executablePath;
    private readonly Func<string, bool> fileExists;

    /// <summary>Creates the registration for an app.</summary>
    /// <param name="name">The value's name under the Run key, such as the app's name.</param>
    /// <param name="store">Where to read and write; the current user's registry when not given.</param>
    /// <param name="executablePath">The .exe to start; <see cref="Environment.ProcessPath"/> when not given.</param>
    /// <param name="fileExists">Checks that the .exe exists; <see cref="File.Exists"/> when not given.</param>
    public KitStartupRegistration(string name, IKitRegistryStore? store = null, Func<string?>? executablePath = null,
        Func<string, bool>? fileExists = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        this.name = name;
        this.store = store ?? new CurrentUserRegistry();
        this.executablePath = executablePath ?? (() => Environment.ProcessPath);
        this.fileExists = fileExists ?? File.Exists;
    }

    /// <summary>True when the Run key starts this .exe; true too for any registration when this .exe's path can't
    /// be checked.</summary>
    public bool IsEnabled()
    {
        string? stored = store.Read(RunKeyPath, name);
        if (string.IsNullOrWhiteSpace(stored))
        {
            return false;
        }

        return !TryCommand(executablePath(), fileExists, out string expected)
               || string.Equals(stored.Trim(), expected, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Adds or removes the registration.</summary>
    /// <exception cref="ArgumentException">Turning it on with an .exe path that is refused.</exception>
    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            store.Delete(RunKeyPath, name);
            return;
        }

        store.Write(RunKeyPath, name, Command(executablePath(), fileExists));
    }

    /// <summary>The quoted command for an .exe path, or an exception that says why the path is refused.</summary>
    public static string Command(string? path, Func<string, bool>? fileExists = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException("The .exe path is required.", nameof(path));
        }

        string trimmed = path.Trim();
        if (trimmed.IndexOfAny(Forbidden) >= 0 || trimmed.Any(char.IsControl))
        {
            throw new ArgumentException("The .exe path holds quotes, shell or control characters.", nameof(path));
        }

        if (!Path.IsPathFullyQualified(trimmed))
        {
            throw new ArgumentException("The .exe path must be a full path.", nameof(path));
        }

        string full = Path.GetFullPath(trimmed);
        if (!full.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The path must point to an .exe file.", nameof(path));
        }

        if (string.Equals(Path.GetFileName(full), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("dotnet.exe can't be registered to start with Windows; publish the app first.", nameof(path));
        }

        string command = $"\"{full}\"";
        if (command.Length > MaxCommandLength)
        {
            throw new ArgumentException($"The command is longer than {MaxCommandLength} characters.", nameof(path));
        }

        if (!(fileExists ?? File.Exists)(full))
        {
            throw new ArgumentException($"There is no file at '{full}'.", nameof(path));
        }

        return command;
    }

    private static bool TryCommand(string? path, Func<string, bool> fileExists, out string command)
    {
        try
        {
            command = Command(path, fileExists);
            return true;
        }
        catch (ArgumentException)
        {
            command = string.Empty;
            return false;
        }
    }

    private sealed class CurrentUserRegistry : IKitRegistryStore
    {
        public string? Read(string keyPath, string valueName)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            return key?.GetValue(valueName) as string;
        }

        public void Write(string keyPath, string valueName, string value)
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true)
                ?? throw new InvalidOperationException($"The registry key '{keyPath}' couldn't be opened.");
            key.SetValue(valueName, value, RegistryValueKind.String);
        }

        public void Delete(string keyPath, string valueName)
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            key?.DeleteValue(valueName, throwOnMissingValue: false);
        }
    }
}
