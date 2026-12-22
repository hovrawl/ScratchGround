using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ScratchGround.Designer.Sync;
using ScratchGround.Designer.Web.GitHub;

namespace ScratchGround.Designer.Web.Agent;

/// <summary>
/// Opens a project through the Designer agent on another machine (or this one) and keeps the two in step: Save writes
/// changed files through to the agent, and files changed over there come back. A file changed on both sides is a
/// conflict the person settles.
/// </summary>
internal sealed class AgentSource : IDisposable
{
    internal const string DefaultAddress = "ws://127.0.0.1:47120/designer";
    private const string SettingsKey = "agent-connection";
    private const string LocalRoot = "/work/agent";
    private static readonly TimeSpan PingEvery = TimeSpan.FromSeconds(25);

    private readonly ConcurrentDictionary<int, TaskCompletionSource<AgentMessage>> waiting = new();
    private ClientWebSocket? socket;
    private CancellationTokenSource? connection;
    private AgentConnection? settings;
    private WorkingCopy? workingCopy;
    private string? projectFile;
    private int nextId;
    private bool closing;

    /// <summary>Raised on the UI thread when the agent's files changed and the project should be read again, or the
    /// connection's state changed; the argument is a status message.</summary>
    internal event Action<string, bool>? Changed;

    internal bool IsOpen => workingCopy is not null;

    internal string? Describe() => settings is { } open ? $"{projectFile} on {open.Address}" : null;

    /// <summary>Asks for the agent's address and token, connects and copies the project in. Returns the local .csproj
    /// path to open, or null when the person cancels.</summary>
    internal async Task<string?> PickAndOpenAsync(Action<string> progress)
    {
        string stored = await WebFiles.StoreGetAsync(SettingsKey);
        AgentConnection? known = stored.Length > 0 ? JsonSerializer.Deserialize(stored, AgentStoreJson.Default.AgentConnection) : null;
        string message = "Start the agent next to your project (dotnet run --project ScratchGround.Designer.Agent -- path/to/App.csproj) " +
                         "and paste the token it prints.";
        while (true)
        {
            string answer = await WebDialogs.AskAgentAsync(message, known?.Address ?? DefaultAddress, known is not null);
            if (answer.Length == 0 || JsonSerializer.Deserialize(answer, AgentStoreJson.Default.AgentConnectAnswer) is not { } typed)
            {
                return null;
            }

            var candidate = new AgentConnection(NormalizeAddress(typed.Address), typed.Token.Length > 0 ? typed.Token : known?.Token ?? "");
            try
            {
                string project = await OpenAsync(candidate, progress);
                if (typed.Remember)
                {
                    await WebFiles.StorePutAsync(SettingsKey, JsonSerializer.Serialize(candidate, AgentStoreJson.Default.AgentConnection));
                }

                return project;
            }
            catch (Exception ex) when (ex is WebSocketException or AgentRefusedException or OperationCanceledException)
            {
                message = $"Couldn't open the project: {ex.Message} Check the agent is running and the address and token.";
            }
        }
    }

    /// <summary>Reconnects to the agent from the last visit, when it's remembered and running.</summary>
    internal async Task<string?> RestoreAsync(Action<string> progress)
    {
        string stored = await WebFiles.StoreGetAsync(SettingsKey);
        if (stored.Length == 0 || JsonSerializer.Deserialize(stored, AgentStoreJson.Default.AgentConnection) is not { } known)
        {
            return null;
        }

        try
        {
            return await OpenAsync(known, progress);
        }
        catch (Exception ex) when (ex is WebSocketException or AgentRefusedException or OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>Sends every file changed here to the agent. Returns a status message.</summary>
    internal async Task<string> SendChangesAsync()
    {
        if (workingCopy is null)
        {
            return "Not connected to an agent.";
        }

        IReadOnlyList<WorkingCopyChange> changes = workingCopy.Changes();
        if (changes.Count == 0)
        {
            return "Saved. The project on the agent's machine was already up to date.";
        }

        var conflicts = new List<WorkingCopyChange>();
        int sent = 0;
        foreach (WorkingCopyChange change in changes)
        {
            AgentMessage reply = await SendFileAsync(change, workingCopy.BaseIds.GetValueOrDefault(change.Path));
            if (reply.Type == "error" && reply.Code == "conflict")
            {
                conflicts.Add(change);
                continue;
            }

            if (reply.Type == "error")
            {
                return $"The agent refused {change.Path}: {reply.Message}";
            }

            workingCopy.Accept([change]);
            sent++;
        }

        if (conflicts.Count == 0)
        {
            return $"Saved {sent} file(s) to {settings?.Address}.";
        }

        string names = string.Join(", ", conflicts.Select(change => Path.GetFileName(change.Path)));
        string choice = await WebDialogs.ChooseAsync(
            "Changed on both sides",
            $"{names} also changed on the agent's machine since the Designer read it.",
            JsonSerializer.Serialize(new[]
            {
                new PickItem("theirs", "Use the version on the agent's machine", "Your edits to these files here are dropped."),
                new PickItem("mine", "Overwrite it with yours", "The other change on the agent's machine is lost.")
            }, GitHubSessionJson.Default.PickItemArray),
            "theirs");
        if (choice == "mine")
        {
            foreach (WorkingCopyChange change in conflicts)
            {
                AgentMessage current = await RequestAsync(new AgentMessage { Type = "read", Paths = [change.Path] });
                AgentMessage reply = await SendFileAsync(change, current.Files?.FirstOrDefault()?.FileId);
                if (reply.Type != "error")
                {
                    workingCopy.Accept([change]);
                }
            }

            return $"Saved {sent + conflicts.Count} file(s), overwriting {names} on the agent's machine.";
        }

        if (choice == "theirs")
        {
            await PullAsync(conflicts.Select(change => change.Path), force: true);
            Changed?.Invoke($"Took {names} from the agent's machine.", true);
            return $"Saved {sent} file(s); took {names} from the agent's machine.";
        }

        return $"Saved {sent} file(s). {names} weren't saved: they changed on both sides.";
    }

    /// <summary>Accepts the address as the agent or a tunnel prints it: https:// and http:// become wss:// and ws://,
    /// and a bare host gets the agent's /designer path.</summary>
    internal static string NormalizeAddress(string address)
    {
        string trimmed = address.Trim();
        if (trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "wss://" + trimmed["https://".Length..];
        }
        else if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "ws://" + trimmed["http://".Length..];
        }
        else if (!trimmed.Contains("://", StringComparison.Ordinal))
        {
            trimmed = "wss://" + trimmed;
        }

        var uri = new Uri(trimmed);
        return uri.AbsolutePath is "" or "/" ? new UriBuilder(uri) { Path = "/designer" }.Uri.ToString().TrimEnd('/') : uri.ToString();
    }

    public void Dispose()
    {
        closing = true;
        connection?.Cancel();
        socket?.Dispose();
    }

    private async Task<string> OpenAsync(AgentConnection target, Action<string> progress)
    {
        progress($"Connecting to {target.Address}…");
        AgentMessage welcome = await ConnectAsync(target);
        string localRoot = $"{LocalRoot}/{welcome.Project}";
        if (Directory.Exists(localRoot))
        {
            Directory.Delete(localRoot, recursive: true);
        }

        AgentFile[] files = welcome.Files ?? [];
        progress($"Copying {files.Length} files from {welcome.Project}…");
        workingCopy = new WorkingCopy(localRoot, "", new Dictionary<string, string>(StringComparer.Ordinal));
        AgentMessage contents = await RequestAsync(new AgentMessage { Type = "read", Paths = files.Select(file => file.Path).ToArray() });
        var baseIds = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (AgentFile file in contents.Files ?? [])
        {
            if (file.FileId is null || file.Text is null)
            {
                continue;
            }

            string local = workingCopy.LocalPath(file.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(local)!);
            await File.WriteAllTextAsync(local, file.Text);
            baseIds[file.Path] = WorkingCopy.BlobId(await File.ReadAllBytesAsync(local));
        }

        workingCopy = new WorkingCopy(localRoot, "", baseIds);
        projectFile = welcome.ProjectFile;
        settings = target;
        return workingCopy.LocalPath(welcome.ProjectFile!);
    }

    private async Task<AgentMessage> ConnectAsync(AgentConnection target)
    {
        connection?.Cancel();
        socket?.Dispose();
        connection = new CancellationTokenSource();
        socket = new ClientWebSocket();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri(target.Address), timeout.Token);
        await SendAsync(new AgentMessage { Type = "hello", Token = target.Token });
        AgentMessage? welcome = await ReceiveAsync(socket, timeout.Token);
        if (welcome is not { Type: "welcome", ProjectFile: not null })
        {
            throw new AgentRefusedException(welcome?.Message ?? "The agent closed the connection.");
        }

        _ = ReceiveLoopAsync(socket, connection.Token);
        _ = PingLoopAsync(connection.Token);
        return welcome;
    }

    private async Task ReceiveLoopAsync(ClientWebSocket current, CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                AgentMessage? message = await ReceiveAsync(current, cancellation);
                if (message is null)
                {
                    break;
                }

                if (message.Id is { } id && waiting.TryRemove(id, out TaskCompletionSource<AgentMessage>? pending))
                {
                    pending.SetResult(message);
                }
                else if (message.Type == "changed")
                {
                    // Not awaited: pulling sends requests whose answers arrive through this same loop.
                    _ = PullQuietlyAsync((message.Files ?? []).Select(file => file.Path).ToArray());
                }
            }
        }
        catch (Exception ex) when (ex is WebSocketException or OperationCanceledException or JsonException)
        {
        }

        foreach (TaskCompletionSource<AgentMessage> pending in waiting.Values)
        {
            pending.TrySetException(new WebSocketException("The connection to the agent closed."));
        }

        waiting.Clear();
        if (!closing && !cancellation.IsCancellationRequested && settings is not null)
        {
            await ReconnectAsync();
        }
    }

    // Reconnects with a growing pause, then catches up with whatever changed over there meanwhile.
    private async Task ReconnectAsync()
    {
        Changed?.Invoke("Lost the connection to the agent. Reconnecting…", false);
        TimeSpan pause = TimeSpan.FromSeconds(2);
        while (!closing && settings is not null)
        {
            await Task.Delay(pause);
            try
            {
                AgentMessage welcome = await ConnectAsync(settings);
                await PullAsync((welcome.Files ?? []).Select(file => file.Path)
                    .Concat(workingCopy?.BaseIds.Keys ?? []).Distinct(), force: false);
                Changed?.Invoke($"Reconnected to {settings.Address}.", true);
                return;
            }
            catch (Exception ex) when (ex is WebSocketException or AgentRefusedException or OperationCanceledException)
            {
                pause = TimeSpan.FromSeconds(Math.Min(30, pause.TotalSeconds * 2));
            }
        }
    }

    // Brings in files changed on the agent's machine, unless they also changed here (then the next save settles it),
    // or always when forced.
    private async Task PullAsync(IEnumerable<string> paths, bool force)
    {
        if (workingCopy is null)
        {
            return;
        }

        string[] wanted = paths.ToArray();
        if (wanted.Length == 0)
        {
            return;
        }

        HashSet<string> changedHere = workingCopy.Changes().Select(change => change.Path).ToHashSet(StringComparer.Ordinal);
        AgentMessage contents = await RequestAsync(new AgentMessage { Type = "read", Paths = wanted });
        var accepted = new List<WorkingCopyChange>();
        foreach (AgentFile file in contents.Files ?? [])
        {
            string? baseId = workingCopy.BaseIds.GetValueOrDefault(file.Path);
            if (string.Equals(baseId, file.FileId, StringComparison.Ordinal) || (!force && changedHere.Contains(file.Path)))
            {
                continue;
            }

            string local = workingCopy.LocalPath(file.Path);
            if (file.FileId is null)
            {
                File.Delete(local);
                accepted.Add(new WorkingCopyChange(file.Path, WorkingCopyChangeKind.Deleted, null));
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(local)!);
                await File.WriteAllTextAsync(local, file.Text ?? string.Empty);
                accepted.Add(new WorkingCopyChange(file.Path, WorkingCopyChangeKind.Modified, file.Text));
            }
        }

        if (accepted.Count > 0)
        {
            workingCopy.Accept(accepted);
            if (!force)
            {
                Changed?.Invoke($"{string.Join(", ", accepted.Select(change => Path.GetFileName(change.Path)))} changed on the agent's machine.", true);
            }
        }
    }

    private async Task PullQuietlyAsync(string[] paths)
    {
        try
        {
            await PullAsync(paths, force: false);
        }
        catch (Exception ex) when (ex is WebSocketException or TimeoutException or IOException)
        {
        }
    }

    private Task<AgentMessage> SendFileAsync(WorkingCopyChange change, string? baseId) =>
        RequestAsync(change.Kind == WorkingCopyChangeKind.Deleted
            ? new AgentMessage { Type = "delete", Path = change.Path, BaseId = baseId }
            : new AgentMessage { Type = "write", Path = change.Path, Text = change.Text, BaseId = baseId });

    private async Task<AgentMessage> RequestAsync(AgentMessage request)
    {
        int id = Interlocked.Increment(ref nextId);
        var pending = new TaskCompletionSource<AgentMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[id] = pending;
        await SendAsync(request with { Id = id });
        return await pending.Task.WaitAsync(TimeSpan.FromSeconds(60));
    }

    private async Task PingLoopAsync(CancellationToken cancellation)
    {
        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                await Task.Delay(PingEvery, cancellation);
                await RequestAsync(new AgentMessage { Type = "ping" });
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or TimeoutException)
        {
        }
    }

    private async Task SendAsync(AgentMessage message)
    {
        if (socket is not { State: WebSocketState.Open } open)
        {
            throw new WebSocketException("Not connected to the agent.");
        }

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(message, AgentSourceJson.Default.AgentMessage);
        await open.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
    }

    private static async Task<AgentMessage?> ReceiveAsync(ClientWebSocket from, CancellationToken cancellation)
    {
        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result = await from.ReceiveAsync(buffer, cancellation);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return JsonSerializer.Deserialize(message.ToArray(), AgentSourceJson.Default.AgentMessage);
            }
        }
    }
}

internal sealed class AgentRefusedException(string message) : Exception(message);

/// <summary>The agent's protocol messages, as ScratchGround.Designer.Agent's AgentProtocol.cs defines them.</summary>
internal sealed record AgentMessage
{
    public required string Type { get; init; }

    public int? Id { get; init; }

    public string? Token { get; init; }

    public string? Project { get; init; }

    public string? ProjectFile { get; init; }

    public string[]? Paths { get; init; }

    public string? Path { get; init; }

    public string? Text { get; init; }

    public string? BaseId { get; init; }

    public AgentFile[]? Files { get; init; }

    public string? Code { get; init; }

    public string? Message { get; init; }
}

internal sealed record AgentFile(string Path, string? FileId, string? Text = null);

internal sealed record AgentConnection(string Address, string Token);

internal sealed record AgentConnectAnswer(string Address, string Token, bool Remember);

[JsonSerializable(typeof(AgentMessage))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal sealed partial class AgentSourceJson : JsonSerializerContext;

[JsonSerializable(typeof(AgentConnection))]
[JsonSerializable(typeof(AgentConnectAnswer))]
internal sealed partial class AgentStoreJson : JsonSerializerContext;
