using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace ScratchGround.Visualiser.Runtime;

internal sealed record DapEvent(string Name, JsonElement Body);

internal sealed class DapProtocolException(string message) : IOException(message);

internal sealed class DapConnection : IAsyncDisposable
{
    private const int MaximumHeaderBytes = 16 * 1024;
    private const int DefaultMaximumMessageBytes = 8 * 1024 * 1024;
    private static readonly TimeSpan DefaultRequestTimeout = TimeSpan.FromSeconds(15);
    private readonly BufferedStream input;
    private readonly Stream output;
    private readonly int maximumMessageBytes;
    private readonly TimeSpan requestTimeout;
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonElement>> requests = new();

    private readonly Channel<DapEvent> events = Channel.CreateBounded<DapEvent>(new BoundedChannelOptions(256)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = false,
        SingleWriter = false
    });

    private readonly CancellationTokenSource shutdown = new();
    private readonly Task reader;
    private int sequence;
    private int disposed;

    internal DapConnection(Stream input, Stream output, int maximumMessageBytes = DefaultMaximumMessageBytes,
        TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        if (maximumMessageBytes is < 1 or > 64 * 1024 * 1024)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumMessageBytes));
        }

        if (requestTimeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        }

        this.input = new(input, 4096);
        this.output = output;
        this.maximumMessageBytes = maximumMessageBytes;
        this.requestTimeout = requestTimeout ?? DefaultRequestTimeout;
        reader = ReadMessagesAsync(shutdown.Token);
    }

    internal async Task<JsonElement> RequestAsync(string command, object arguments,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command);
        ArgumentNullException.ThrowIfNull(arguments);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref disposed) != 0, this);

        int requestSequence = Interlocked.Increment(ref sequence);
        var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!requests.TryAdd(requestSequence, completion))
        {
            throw new InvalidOperationException("Could not register the DAP request sequence.");
        }

        try
        {
            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(new
            {
                seq = requestSequence,
                type = "request",
                command,
                arguments
            });
            if (payload.Length > maximumMessageBytes)
            {
                throw new DapProtocolException($"DAP request '{command}' exceeds the configured message limit.");
            }

            byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdown.Token);
            timeout.CancelAfter(requestTimeout);
            await writeGate.WaitAsync(timeout.Token).ConfigureAwait(false);
            try
            {
                await output.WriteAsync(header, timeout.Token).ConfigureAwait(false);
                await output.WriteAsync(payload, timeout.Token).ConfigureAwait(false);
                await output.FlushAsync(timeout.Token).ConfigureAwait(false);
            }
            finally
            {
                writeGate.Release();
            }

            try
            {
                return await completion.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested &&
                                                     !shutdown.IsCancellationRequested)
            {
                throw new TimeoutException($"DAP request '{command}' did not complete within {requestTimeout}.");
            }
        }
        finally
        {
            requests.TryRemove(requestSequence, out _);
        }
    }

    internal IAsyncEnumerable<DapEvent> ReadEventsAsync(CancellationToken cancellationToken = default) =>
        events.Reader.ReadAllAsync(cancellationToken);

    internal void ReportAdapterDiagnostic(string line)
    {
        if (Volatile.Read(ref disposed) == 0)
        {
            JsonElement body = JsonSerializer.SerializeToElement(new { output = line });
            events.Writer.TryWrite(new("adapter-stderr", body));
        }
    }

    internal void CloseOutput() => output.Dispose();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }

        shutdown.Cancel();
        try
        {
            await reader.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        catch (IOException)
        {
        }

        input.Dispose();
        output.Dispose();
        writeGate.Dispose();
        shutdown.Dispose();
    }

    private async Task ReadMessagesAsync(CancellationToken cancellationToken)
    {
        Exception? failure = null;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                JsonDocument? message = await ReadMessageAsync(cancellationToken).ConfigureAwait(false);
                if (message is null)
                {
                    break;
                }

                using (message)
                {
                    JsonElement root = message.RootElement;
                    string? type = root.TryGetProperty("type", out JsonElement typeElement)
                        ? typeElement.GetString()
                        : null;
                    if (type == "response")
                    {
                        HandleResponse(root);
                    }
                    else if (type == "event")
                    {
                        string name = root.TryGetProperty("event", out JsonElement eventElement)
                            ? eventElement.GetString() ?? string.Empty
                            : string.Empty;
                        JsonElement body = root.TryGetProperty("body", out JsonElement bodyElement)
                            ? bodyElement.Clone()
                            : JsonSerializer.SerializeToElement(new { });
                        await events.Writer.WriteAsync(new(name, body), cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        throw new DapProtocolException($"Unexpected DAP message type '{type ?? "<missing>"}'.");
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            failure = exception;
        }
        finally
        {
            Exception terminal = failure ?? new EndOfStreamException("The debugger adapter closed its DAP output.");
            foreach (TaskCompletionSource<JsonElement> pending in requests.Values)
            {
                pending.TrySetException(terminal);
            }

            events.Writer.TryComplete(failure);
        }

        if (failure is not null)
        {
            throw failure;
        }
    }

    private void HandleResponse(JsonElement root)
    {
        if (!root.TryGetProperty("request_seq", out JsonElement sequenceElement) ||
            !sequenceElement.TryGetInt32(out int requestSequence) ||
            !requests.TryGetValue(requestSequence, out TaskCompletionSource<JsonElement>? completion))
        {
            return;
        }

        bool success = root.TryGetProperty("success", out JsonElement successElement) && successElement.GetBoolean();
        if (!success)
        {
            string message = root.TryGetProperty("message", out JsonElement messageElement)
                ? messageElement.GetString() ?? "Request rejected."
                : "Request rejected.";
            completion.TrySetException(new DapProtocolException(message));
            return;
        }

        JsonElement body = root.TryGetProperty("body", out JsonElement bodyElement)
            ? bodyElement.Clone()
            : JsonSerializer.SerializeToElement(new { });
        completion.TrySetResult(body);
    }

    private async Task<JsonDocument?> ReadMessageAsync(CancellationToken cancellationToken)
    {
        int headerBytes = 0;
        int? contentLength = null;
        bool readAny = false;
        while (true)
        {
            string? line = await ReadHeaderLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
            {
                if (!readAny)
                {
                    return null;
                }

                throw new DapProtocolException("The adapter closed the output in the middle of a DAP header.");
            }

            readAny = true;
            headerBytes = checked(headerBytes + Encoding.ASCII.GetByteCount(line) + 2);
            if (headerBytes > MaximumHeaderBytes)
            {
                throw new DapProtocolException("The DAP header exceeds the configured limit.");
            }

            if (line.Length == 0)
            {
                break;
            }

            int separator = line.IndexOf(':');
            if (separator <= 0)
            {
                throw new DapProtocolException("The adapter sent a malformed DAP header.");
            }

            if (line[..separator].Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
            {
                if (contentLength is not null ||
                    !int.TryParse(line[(separator + 1)..].Trim(), out int parsedLength) || parsedLength < 1)
                {
                    throw new DapProtocolException("The adapter sent an invalid Content-Length header.");
                }

                contentLength = parsedLength;
            }
        }

        if (contentLength is null || contentLength > maximumMessageBytes)
        {
            throw new DapProtocolException(
                "The DAP message is missing Content-Length or exceeds the configured limit.");
        }

        byte[] body = new byte[contentLength.Value];
        try
        {
            await input.ReadExactlyAsync(body, cancellationToken).ConfigureAwait(false);
            return JsonDocument.Parse(body);
        }
        catch (JsonException exception)
        {
            throw new DapProtocolException($"The adapter sent invalid JSON: {exception.Message}");
        }
        catch (EndOfStreamException exception)
        {
            throw new DapProtocolException(
                $"The adapter closed the output in the middle of a DAP message: {exception.Message}");
        }
    }

    private async Task<string?> ReadHeaderLineAsync(CancellationToken cancellationToken)
    {
        var line = new List<byte>();
        byte[] value = new byte[1];
        while (true)
        {
            int count = await input.ReadAsync(value, cancellationToken).ConfigureAwait(false);
            if (count == 0)
            {
                return line.Count == 0
                    ? null
                    : throw new DapProtocolException("The adapter sent an incomplete DAP header line.");
            }

            if (value[0] == (byte)'\n')
            {
                if (line.Count == 0 || line[^1] != (byte)'\r')
                {
                    throw new DapProtocolException("The adapter sent a DAP header without CRLF termination.");
                }

                line.RemoveAt(line.Count - 1);
                return Encoding.ASCII.GetString(line.ToArray());
            }

            line.Add(value[0]);
            if (line.Count > MaximumHeaderBytes)
            {
                throw new DapProtocolException("The DAP header line exceeds the configured limit.");
            }
        }
    }
}