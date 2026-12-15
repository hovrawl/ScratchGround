using System.Diagnostics;
using System.Text.Json;

namespace ScratchGround.Visualiser.Runtime;

internal interface IDebugAdapterClient : IAsyncDisposable
{
    bool HasExited { get; }

    event Action<string>? DiagnosticReceived;

    Task<JsonElement> RequestAsync(string command, object arguments, CancellationToken cancellationToken);

    IAsyncEnumerable<DapEvent> ReadEventsAsync(CancellationToken cancellationToken);

    Task WaitForExitAsync(CancellationToken cancellationToken);

    void CloseRequestStream();

    Task KillOwnedProcessTreeAsync(CancellationToken cancellationToken);
}

internal interface IDebugAdapterClientFactory
{
    Task<IDebugAdapterClient> StartAsync(string adapterPath, CancellationToken cancellationToken);
}

internal sealed class DebugAdapterClientFactory : IDebugAdapterClientFactory
{
    public Task<IDebugAdapterClient> StartAsync(string adapterPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(adapterPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("--interpreter=vscode");
        var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        try
        {
            if (!process.Start())
            {
                process.Dispose();
                throw new InvalidOperationException("The selected debugger adapter did not start.");
            }

            return Task.FromResult<IDebugAdapterClient>(new DebugAdapterClient(process));
        }
        catch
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
            throw;
        }
    }
}

internal sealed class DebugAdapterClient : IDebugAdapterClient
{
    private const int MaximumDiagnosticCharacters = 8192;
    private readonly Process process;
    private readonly DapConnection connection;
    private bool disposed;

    internal DebugAdapterClient(Process process)
    {
        this.process = process;
        connection = new(process.StandardOutput.BaseStream, process.StandardInput.BaseStream);
        process.ErrorDataReceived += OnErrorDataReceived;
        process.BeginErrorReadLine();
    }

    public bool HasExited
    {
        get
        {
            try
            {
                return process.HasExited;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    public event Action<string>? DiagnosticReceived;

    public Task<JsonElement> RequestAsync(string command, object arguments, CancellationToken cancellationToken) =>
        connection.RequestAsync(command, arguments, cancellationToken);

    public IAsyncEnumerable<DapEvent> ReadEventsAsync(CancellationToken cancellationToken) =>
        connection.ReadEventsAsync(cancellationToken);

    public Task WaitForExitAsync(CancellationToken cancellationToken) => process.WaitForExitAsync(cancellationToken);

    public void CloseRequestStream() => connection.CloseOutput();

    public async Task KillOwnedProcessTreeAsync(CancellationToken cancellationToken)
    {
        if (!HasExited)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        process.ErrorDataReceived -= OnErrorDataReceived;
        try
        {
            process.CancelErrorRead();
        }
        catch (InvalidOperationException)
        {
        }

        await connection.DisposeAsync().ConfigureAwait(false);
        process.Dispose();
    }

    private void OnErrorDataReceived(object sender, DataReceivedEventArgs args)
    {
        if (args.Data is not null)
        {
            string line = args.Data.Length <= MaximumDiagnosticCharacters
                ? args.Data
                : args.Data[..MaximumDiagnosticCharacters] + " … [truncated]";
            DiagnosticReceived?.Invoke(line);
        }
    }
}