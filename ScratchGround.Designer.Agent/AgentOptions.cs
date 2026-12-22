namespace ScratchGround.Designer.Agent;

/// <summary>How the agent runs: which project, on which port, and which pages may connect.</summary>
/// <param name="ProjectPath">The project's .csproj, or its folder.</param>
/// <param name="Port">The loopback port to listen on.</param>
/// <param name="AllowedOrigins">Page origins allowed to open the socket. An entry ending in <c>:*</c> allows any port
/// on that scheme and host.</param>
/// <param name="QuickTunnel">Whether to start a Cloudflare quick tunnel to the agent.</param>
internal sealed record AgentOptions(string ProjectPath, int Port, IReadOnlyList<string> AllowedOrigins, bool QuickTunnel = false)
{
    internal const int DefaultPort = 47120;

    /// <summary>The deployed web Designer and local runs.</summary>
    internal static readonly string[] DefaultOrigins =
    [
        "https://scratchground-designer.hovrawl.workers.dev",
        "http://localhost:*",
        "http://127.0.0.1:*"
    ];

    /// <summary>Whether a page at <paramref name="origin"/> may connect. Browsers always send Origin on a WebSocket
    /// handshake, so a missing one (another program) is refused too; it would still need the token.</summary>
    internal bool AllowsOrigin(string? origin)
    {
        if (string.IsNullOrEmpty(origin))
        {
            return false;
        }

        foreach (string allowed in AllowedOrigins)
        {
            if (allowed.EndsWith(":*", StringComparison.Ordinal))
            {
                string prefix = allowed[..^1];
                if (origin.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    origin[prefix.Length..].All(char.IsAsciiDigit) && origin.Length > prefix.Length)
                {
                    return true;
                }
            }
            else if (string.Equals(origin, allowed.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    internal static AgentOptions Parse(string[] args)
    {
        string? project = null;
        int port = DefaultPort;
        bool tunnel = false;
        var origins = new List<string>(DefaultOrigins);
        for (int index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--port" when index + 1 < args.Length:
                    port = int.Parse(args[++index], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--tunnel":
                    tunnel = true;
                    break;
                case "--origin" when index + 1 < args.Length:
                    origins.Add(args[++index].TrimEnd('/'));
                    break;
                default:
                    project ??= args[index];
                    break;
            }
        }

        return new AgentOptions(project ?? Directory.GetCurrentDirectory(), port, origins, tunnel);
    }
}
