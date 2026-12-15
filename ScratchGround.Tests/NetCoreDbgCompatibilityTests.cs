using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Tests;

public sealed class NetCoreDbgCompatibilityFactAttribute : FactAttribute
{
    public NetCoreDbgCompatibilityFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SCRATCHGROUND_NETCOREDBG")))
        {
            Skip =
                "Set SCRATCHGROUND_NETCOREDBG to an approved netcoredbg executable to run the real-adapter compatibility spike.";
        }
    }
}

public sealed class NetCoreDbgCompatibilityTests
{
    [NetCoreDbgCompatibilityFact]
    public async Task InstalledAdapterLaunchesNet11PortablePdbAndSupportsBreakpointsSteppingAndShutdown()
    {
        string adapterPath = Environment.GetEnvironmentVariable("SCRATCHGROUND_NETCOREDBG")!;
        Assert.True(File.Exists(adapterPath), $"Adapter not found at '{adapterPath}'.");
        string repositoryRoot = RepositoryRoot();
        string configuration = Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))?.Name
                               ?? "Debug";
        string output = Path.Combine(repositoryRoot, "Apps", "ScratchGround.Consumer", "bin", configuration,
            "net11.0-windows");
        string program = Path.Combine(output, "ScratchGround.Consumer.dll");
        string symbols = Path.Combine(output, "ScratchGround.Consumer.pdb");
        string source = Path.Combine(repositoryRoot, "Apps", "ScratchGround.Consumer", "Program.cs");

        Assert.True(File.Exists(program), $"The prebuilt target was not found at '{program}'.");
        Assert.True(File.Exists(symbols), $"The portable PDB was not found at '{symbols}'.");

        var startInfo = new ProcessStartInfo(adapterPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("--interpreter=vscode");
        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        var diagnosticOutput = new StringBuilder();
        process.ErrorDataReceived += (_, args) =>
        {
            if (args.Data is not null && diagnosticOutput.Length < 4096)
            {
                lock (diagnosticOutput)
                {
                    if (diagnosticOutput.Length < 4096)
                    {
                        diagnosticOutput.AppendLine(args.Data);
                    }
                }
            }
        };

        Assert.True(process.Start(), "The debugger adapter did not start.");
        process.BeginErrorReadLine();
        using var client = new DapTestClient(process);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        bool disconnected = false;
        try
        {
            await client.RequestAsync("initialize", new
            {
                clientID = "ScratchGround",
                adapterID = "coreclr",
                pathFormat = "path",
                linesStartAt1 = true,
                columnsStartAt1 = true,
                supportsRunInTerminalRequest = false,
                supportsVariableType = true,
                supportsVariablePaging = false,
                locale = "en-US"
            }, timeout.Token);

            await client.RequestAsync("launch", new
            {
                program,
                cwd = Path.GetDirectoryName(program),
                args = Array.Empty<string>(),
                stopAtEntry = false,
                console = "internalConsole"
            }, timeout.Token);
            await client.WaitForEventAsync("initialized", timeout.Token);

            JsonElement breakpointResponse = await client.RequestAsync("setBreakpoints", new
            {
                source = new { path = source },
                breakpoints = new[] { new { line = 21 }, new { line = 22 } },
                sourceModified = false
            }, timeout.Token);
            JsonElement[] breakpoints = breakpointResponse.GetProperty("breakpoints").EnumerateArray()
                .Select(element => element.Clone()).ToArray();
            Assert.Equal(2, breakpoints.Length);

            await client.RequestAsync("configurationDone", new { }, timeout.Token);
            JsonElement firstStop = await client.WaitForEventAsync("stopped", timeout.Token);
            Assert.Equal("breakpoint", firstStop.GetProperty("body").GetProperty("reason").GetString());
            int threadId = await GetThreadIdAsync(client, timeout.Token);
            JsonElement[] initialFrames = await GetFramesAsync(client, threadId, timeout.Token);
            Assert.Contains(initialFrames, frame =>
                PathMatches(frame, source) && frame.GetProperty("line").GetInt32() == 21);

            await client.RequestAsync("stepIn", new { threadId }, timeout.Token);
            await client.WaitForEventAsync("stopped", timeout.Token);
            JsonElement[] enteredFrames = await GetFramesAsync(client, threadId, timeout.Token);
            Assert.Contains(enteredFrames, frame =>
                frame.GetProperty("name").GetString()?.Contains("AddItemGroup", StringComparison.Ordinal) == true);

            await client.RequestAsync("next", new { threadId, granularity = "line" }, timeout.Token);
            await client.WaitForEventAsync("stopped", timeout.Token);
            JsonElement[] steppedFrames = await GetFramesAsync(client, threadId, timeout.Token);
            Assert.Contains(steppedFrames, frame =>
                frame.GetProperty("name").GetString()?.Contains("AddItemGroup", StringComparison.Ordinal) == true);

            await client.RequestAsync("stepOut", new { threadId }, timeout.Token);
            await client.WaitForEventAsync("stopped", timeout.Token);
            JsonElement[] returnedFrames = await GetFramesAsync(client, threadId, timeout.Token);
            Assert.Contains(returnedFrames, frame =>
                frame.GetProperty("name").GetString()?.Contains("Main", StringComparison.Ordinal) == true);

            JsonElement clearedBreakpointResponse = await client.RequestAsync("setBreakpoints", new
            {
                source = new { path = source },
                breakpoints = new[] { new { line = 21 } },
                sourceModified = false
            }, timeout.Token);
            Assert.Single(clearedBreakpointResponse.GetProperty("breakpoints").EnumerateArray());

            await client.RequestAsync("continue", new { threadId }, timeout.Token);
            using (var completionTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(8)))
            {
                try
                {
                    await client.WaitForAnyEventAsync(completionTimeout.Token, "terminated", "exited");
                }
                catch (OperationCanceledException) when (!process.HasExited)
                {
                    throw new InvalidOperationException(
                        $"The adapter did not report target exit after continue. Events: {client.EventSummary}");
                }
            }

            if (!process.HasExited)
            {
                await client.RequestAsync("disconnect", new { terminateDebuggee = true, restart = false },
                    timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
            }

            disconnected = true;
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(
                $"netcoredbg compatibility spike failed: {exception.Message}\nDAP events: {client.EventSummary}\n{diagnosticOutput}",
                exception);
        }
        finally
        {
            if (!disconnected && !process.HasExited)
            {
                try
                {
                    using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await client.RequestAsync("disconnect", new { terminateDebuggee = true, restart = false },
                        shutdownTimeout.Token);
                }
                catch
                {
                }
            }

            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
    }

    [NetCoreDbgCompatibilityFact]
    public async Task ProductionRuntimeSessionCapturesVerifiedConsumerBreakpointAndCleansUp()
    {
        string adapterPath = Environment.GetEnvironmentVariable("SCRATCHGROUND_NETCOREDBG")!;
        string repositoryRoot = RepositoryRoot();
        string configuration = Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))?.Name
                               ?? "Debug";
        string output = Path.Combine(repositoryRoot, "Apps", "ScratchGround.Consumer", "bin", configuration,
            "net11.0-windows");
        string program = Path.Combine(output, "ScratchGround.Consumer.dll");
        string source = Path.Combine(repositoryRoot, "Apps", "ScratchGround.Consumer", "Program.cs");
        var request = new RuntimeLaunchRequest(adapterPath, program, output, source, 21,
            "ScratchGround.Consumer/" + configuration + "/net11.0-windows");
        await using var session = new RuntimeSession();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));

        await session.LaunchAsync(request, userConsented: true, cancellationToken: timeout.Token);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Failed ||
                                   session.Snapshot.State == RuntimeState.Paused &&
                                   session.Snapshot.Breakpoints.Any(breakpoint => breakpoint.Verified),
            timeout.Token);

        Assert.Equal(RuntimeState.Paused, session.Snapshot.State);
        Assert.Null(session.Snapshot.Error);
        RuntimeBreakpointSnapshot breakpoint = Assert.Single(session.Snapshot.Breakpoints);
        Assert.True(breakpoint.Verified,
            $"requested={breakpoint.RequestedLine}, actual={breakpoint.ActualLine}, message={breakpoint.Message}");
        RuntimeStopSnapshot stop = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.True(stop.ThreadId > 0);
        Assert.Contains(stop.Frames, frame =>
            frame.SourcePath is not null &&
            string.Equals(Path.GetFullPath(frame.SourcePath), Path.GetFullPath(source),
                StringComparison.OrdinalIgnoreCase) && frame.Line == 21);
        Assert.Contains("has not been verified", stop.SourceMatchDiagnostic, StringComparison.Ordinal);

        await session.ControlAsync("stepIn", stop.StopId, timeout.Token);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Failed ||
                                   session.Snapshot.State == RuntimeState.Paused &&
                                   session.Snapshot.Stop?.StopId > stop.StopId,
            timeout.Token);
        Assert.Equal(RuntimeState.Paused, session.Snapshot.State);
        RuntimeStopSnapshot entered = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.Contains(entered.Frames, frame => frame.Name.Contains("AddItemGroup", StringComparison.Ordinal));

        await session.ControlAsync("next", entered.StopId, timeout.Token);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Failed ||
                                   session.Snapshot.State == RuntimeState.Paused &&
                                   session.Snapshot.Stop?.StopId > entered.StopId,
            timeout.Token);
        Assert.Equal(RuntimeState.Paused, session.Snapshot.State);
        RuntimeStopSnapshot stepped = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.Contains(stepped.Frames, frame => frame.Name.Contains("AddItemGroup", StringComparison.Ordinal));

        await session.ControlAsync("stepOut", stepped.StopId, timeout.Token);
        await WaitUntilAsync(() => session.Snapshot.State == RuntimeState.Failed ||
                                   session.Snapshot.State == RuntimeState.Paused &&
                                   session.Snapshot.Stop?.StopId > stepped.StopId,
            timeout.Token);
        Assert.Equal(RuntimeState.Paused, session.Snapshot.State);
        RuntimeStopSnapshot returned = Assert.IsType<RuntimeStopSnapshot>(session.Snapshot.Stop);
        Assert.Contains(returned.Frames, frame => frame.Name.Contains("Main", StringComparison.Ordinal));

        await session.ControlAsync("continue", returned.StopId, timeout.Token);
        await WaitUntilAsync(() => session.Snapshot.State is RuntimeState.Ended or RuntimeState.Failed,
            timeout.Token);
        Assert.Equal(RuntimeState.Ended, session.Snapshot.State);
        await session.StopAsync();
        Assert.Equal(RuntimeState.Ended, session.Snapshot.State);
    }

    private static async Task<int> GetThreadIdAsync(DapTestClient client, CancellationToken cancellationToken)
    {
        JsonElement response = await client.RequestAsync("threads", new { }, cancellationToken);
        JsonElement[] threads = response.GetProperty("threads").EnumerateArray().Select(thread => thread.Clone())
            .ToArray();
        Assert.NotEmpty(threads);
        return threads[0].GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement[]> GetFramesAsync(DapTestClient client, int threadId,
        CancellationToken cancellationToken)
    {
        JsonElement response = await client.RequestAsync("stackTrace", new { threadId, startFrame = 0, levels = 16 },
            cancellationToken);
        return response.GetProperty("stackFrames").EnumerateArray().Select(frame => frame.Clone()).ToArray();
    }

    private static bool PathMatches(JsonElement frame, string source) =>
        frame.TryGetProperty("source", out JsonElement sourceElement) &&
        sourceElement.TryGetProperty("path", out JsonElement pathElement) &&
        string.Equals(Path.GetFullPath(pathElement.GetString() ?? string.Empty), Path.GetFullPath(source),
            StringComparison.OrdinalIgnoreCase);

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ScratchGround.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Could not find the ScratchGround solution root.");
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        while (!condition())
        {
            await Task.Delay(10, cancellationToken);
        }
    }

    private sealed class DapTestClient(Process process) : IDisposable
    {
        private readonly Stream input = process.StandardInput.BaseStream;
        private readonly Stream output = process.StandardOutput.BaseStream;
        private readonly List<JsonElement> events = [];
        private int sequence;
        private int eventCursor;

        internal string EventSummary => string.Join(", ", events.Select(message =>
            message.TryGetProperty("event", out JsonElement eventName) ? eventName.GetString() : "unknown"));

        public async Task<JsonElement> RequestAsync(string command, object arguments,
            CancellationToken cancellationToken)
        {
            int requestSequence = Interlocked.Increment(ref sequence);
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                seq = requestSequence,
                type = "request",
                command,
                arguments
            });
            byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
            await input.WriteAsync(header, cancellationToken);
            await input.WriteAsync(payload, cancellationToken);
            await input.FlushAsync(cancellationToken);

            while (true)
            {
                using JsonDocument message = await ReadMessageAsync(cancellationToken);
                JsonElement root = message.RootElement;
                if (root.GetProperty("type").GetString() == "event")
                {
                    events.Add(root.Clone());
                    continue;
                }

                if (root.GetProperty("type").GetString() != "response" ||
                    root.GetProperty("request_seq").GetInt32() != requestSequence)
                {
                    continue;
                }

                if (!root.GetProperty("success").GetBoolean())
                {
                    throw new InvalidOperationException(root.TryGetProperty("message", out JsonElement error)
                        ? error.GetString()
                        : $"DAP request '{command}' failed.");
                }

                return root.TryGetProperty("body", out JsonElement body) ? body.Clone() : default;
            }
        }

        public Task<JsonElement> WaitForEventAsync(string name, CancellationToken cancellationToken) =>
            WaitForAnyEventAsync(cancellationToken, name);

        public async Task<JsonElement> WaitForAnyEventAsync(CancellationToken cancellationToken,
            params string[] names)
        {
            while (true)
            {
                for (int index = eventCursor; index < events.Count; index++)
                {
                    JsonElement current = events[index];
                    if (names.Contains(current.GetProperty("event").GetString(), StringComparer.Ordinal))
                    {
                        eventCursor = index + 1;
                        return current;
                    }
                }

                eventCursor = events.Count;
                using JsonDocument message = await ReadMessageAsync(cancellationToken);
                if (message.RootElement.GetProperty("type").GetString() == "event")
                {
                    events.Add(message.RootElement.Clone());
                }
            }
        }

        public void Dispose()
        {
            input.Dispose();
            output.Dispose();
        }

        private async Task<JsonDocument> ReadMessageAsync(CancellationToken cancellationToken)
        {
            var header = new List<byte>();
            byte[] singleByte = new byte[1];
            while (true)
            {
                int count = await output.ReadAsync(singleByte.AsMemory(), cancellationToken);
                if (count == 0)
                {
                    throw new EndOfStreamException("The debugger adapter closed its DAP output.");
                }

                header.Add(singleByte[0]);
                int length = header.Count;
                if (length >= 4 && header[length - 4] == 13 && header[length - 3] == 10 &&
                    header[length - 2] == 13 && header[length - 1] == 10)
                {
                    break;
                }

                if (header.Count > 8192)
                {
                    throw new InvalidDataException("The DAP response header exceeded 8 KiB.");
                }
            }

            string headerText = Encoding.ASCII.GetString(header.ToArray());
            int contentLength = -1;
            foreach (string line in headerText.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(line["Content-Length:".Length..].Trim(), out int parsed))
                {
                    contentLength = parsed;
                    break;
                }
            }

            if (contentLength < 0 || contentLength > 16 * 1024 * 1024)
            {
                throw new InvalidDataException($"Invalid DAP content length: {contentLength}.");
            }

            byte[] payload = new byte[contentLength];
            int offset = 0;
            while (offset < payload.Length)
            {
                int count = await output.ReadAsync(payload.AsMemory(offset), cancellationToken);
                if (count == 0)
                {
                    throw new EndOfStreamException("The debugger adapter closed during a DAP response.");
                }

                offset += count;
            }

            return JsonDocument.Parse(payload);
        }
    }
}