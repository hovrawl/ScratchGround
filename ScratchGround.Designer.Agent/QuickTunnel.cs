using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ScratchGround.Designer.Agent;

/// <summary>
/// Starts a Cloudflare quick tunnel (<c>cloudflared tunnel --url</c>) to the agent, so another device can reach it
/// without a domain or a Cloudflare account. The address is new each time and nothing but the agent's token guards
/// it; for a fixed address behind Cloudflare Access, run a named tunnel instead (see README.md).
/// </summary>
internal sealed partial class QuickTunnel : IDisposable
{
    private readonly Process process;

    private QuickTunnel(Process process) => this.process = process;

    /// <summary>Starts cloudflared and waits for the address it prints. Null when cloudflared can't be started or no
    /// address comes within the timeout; <paramref name="problem"/> says why.</summary>
    internal static async Task<(QuickTunnel? Tunnel, string? Address, string? Problem)> StartAsync(int port, TimeSpan timeout)
    {
        var start = new ProcessStartInfo("cloudflared")
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        foreach (string argument in new[] { "tunnel", "--no-autoupdate", "--url", $"http://127.0.0.1:{port}" })
        {
            start.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return (null, null, "cloudflared isn't installed or isn't on PATH. Install it (winget install Cloudflare.cloudflared) and run again.");
        }

        var found = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Read(string? line)
        {
            if (line is not null && FindAddress(line) is { } address)
            {
                found.TrySetResult(address);
            }
        }

        process.ErrorDataReceived += (_, e) => Read(e.Data);
        process.OutputDataReceived += (_, e) => Read(e.Data);
        process.BeginErrorReadLine();
        process.BeginOutputReadLine();
        var tunnel = new QuickTunnel(process);
        try
        {
            string address = await found.Task.WaitAsync(timeout);
            return (tunnel, address, null);
        }
        catch (TimeoutException)
        {
            tunnel.Dispose();
            return (null, null, "cloudflared started but didn't print a tunnel address in time.");
        }
    }

    /// <summary>The socket address for the web Designer, from a line of cloudflared's output that holds its
    /// trycloudflare.com address.</summary>
    internal static string? FindAddress(string line) =>
        QuickTunnelAddress().Match(line) is { Success: true } match
            ? $"wss://{match.Groups["host"].Value}/designer"
            : null;

    public void Dispose()
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }

        process.Dispose();
    }

    [GeneratedRegex(@"(?<![\w/.])https://(?<host>[a-z0-9-]+\.trycloudflare\.com)(?=[\s|/]|$)")]
    private static partial Regex QuickTunnelAddress();
}
