using System.Security.Cryptography;
using System.Text;

namespace ScratchGround.Designer.Agent;

/// <summary>The agent's secret: made once, kept in the agent's own settings folder, and typed into the web Designer
/// once. Without it the agent closes the socket.</summary>
internal static class AgentToken
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScratchGround.Designer.Agent", "token.txt");

    /// <summary>Reads the token, making and saving one on first use.</summary>
    internal static string LoadOrCreate(string path)
    {
        if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: >= 32 } existing)
        {
            return existing;
        }

        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, token);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        return token;
    }

    internal static bool Matches(string expected, string? offered) =>
        offered is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(offered));
}
