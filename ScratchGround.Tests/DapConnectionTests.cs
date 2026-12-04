using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ScratchGround.Visualiser.Runtime;

namespace ScratchGround.Tests;

public sealed class DapConnectionTests
{
    [Fact]
    public async Task CorrelatesOutOfOrderResponsesAndPreservesEvents()
    {
        var pipe = new TestDapPipe();
        await using var connection = new DapConnection(pipe.ClientInput, pipe.ClientOutput);
        Task<JsonElement> first = connection.RequestAsync("first", new { value = 1 });
        Task<JsonElement> second = connection.RequestAsync("second", new { value = 2 });

        JsonElement[] requests =
        [
            await pipe.ReadClientMessageAsync(),
            await pipe.ReadClientMessageAsync()
        ];
        JsonElement firstRequest =
            Assert.Single(requests, message => message.GetProperty("command").GetString() == "first");
        JsonElement secondRequest =
            Assert.Single(requests, message => message.GetProperty("command").GetString() == "second");
        await pipe.SendServerMessageAsync(new
        {
            seq = 20,
            type = "event",
            @event = "initialized",
            body = new { }
        });
        await pipe.SendResponseAsync(secondRequest.GetProperty("seq").GetInt32(), new { result = "second" });
        await pipe.SendResponseAsync(firstRequest.GetProperty("seq").GetInt32(), new { result = "first" });

        Assert.Equal("first", (await first).GetProperty("result").GetString());
        Assert.Equal("second", (await second).GetProperty("result").GetString());
        DapEvent initialized = await ReadEventAsync(connection);
        Assert.Equal("initialized", initialized.Name);
    }

    [Fact]
    public async Task FailedResponseAndRequestTimeoutAreReported()
    {
        var pipe = new TestDapPipe();
        await using var connection = new DapConnection(pipe.ClientInput, pipe.ClientOutput,
            requestTimeout: TimeSpan.FromMilliseconds(100));
        Task<JsonElement> failed = connection.RequestAsync("reject", new { });
        JsonElement rejectedRequest = await pipe.ReadClientMessageAsync();
        await pipe.SendServerMessageAsync(new
        {
            seq = 1,
            type = "response",
            request_seq = rejectedRequest.GetProperty("seq").GetInt32(),
            command = "reject",
            success = false,
            message = "not supported"
        });
        DapProtocolException rejected = await Assert.ThrowsAsync<DapProtocolException>(async () => await failed);
        Assert.Contains("not supported", rejected.Message, StringComparison.Ordinal);

        Task<JsonElement> timedOut = connection.RequestAsync("slow", new { });
        await pipe.ReadClientMessageAsync();
        await Assert.ThrowsAsync<TimeoutException>(async () => await timedOut);
    }

    [Fact]
    public async Task RejectsMalformedAndOversizedDapFrames()
    {
        var malformedPipe = new TestDapPipe();
        await using var malformedConnection = new DapConnection(malformedPipe.ClientInput,
            malformedPipe.ClientOutput);
        await malformedPipe.SendRawServerBytesAsync(Encoding.ASCII.GetBytes("Content-Length: nope\r\n\r\n{}"));
        DapProtocolException malformed = await Assert.ThrowsAsync<DapProtocolException>(async () =>
            await ReadEventAsync(malformedConnection));
        Assert.Contains("Content-Length", malformed.Message, StringComparison.Ordinal);

        var oversizedPipe = new TestDapPipe();
        await using var oversizedConnection = new DapConnection(oversizedPipe.ClientInput,
            oversizedPipe.ClientOutput, maximumMessageBytes: 32);
        await oversizedPipe.SendRawServerBytesAsync(Encoding.ASCII.GetBytes("Content-Length: 100\r\n\r\n"));
        DapProtocolException oversized = await Assert.ThrowsAsync<DapProtocolException>(async () =>
            await ReadEventAsync(oversizedConnection));
        Assert.Contains("exceeds", oversized.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndOfStreamFailsPendingRequestsAndCancellationRemainsDistinct()
    {
        var pipe = new TestDapPipe();
        await using var connection = new DapConnection(pipe.ClientInput, pipe.ClientOutput);
        Task<JsonElement> pending = connection.RequestAsync("pending", new { });
        await pipe.ReadClientMessageAsync();
        pipe.CompleteServerOutput();
        await Assert.ThrowsAsync<EndOfStreamException>(async () => await pending);

        var canceledPipe = new TestDapPipe();
        await using var canceledConnection = new DapConnection(canceledPipe.ClientInput,
            canceledPipe.ClientOutput, requestTimeout: TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource();
        Task<JsonElement> canceled = canceledConnection.RequestAsync("cancel", new { }, cancellation.Token);
        await canceledPipe.ReadClientMessageAsync();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await canceled);
    }

    private static async Task<DapEvent> ReadEventAsync(DapConnection connection)
    {
        await foreach (DapEvent dapEvent in connection.ReadEventsAsync())
        {
            return dapEvent;
        }

        throw new EndOfStreamException("No DAP event was received.");
    }

    private sealed class TestDapPipe
    {
        private readonly ChannelByteStream serverToClient = new();
        private readonly ChannelByteStream clientToServer = new();

        internal Stream ClientInput => serverToClient;

        internal Stream ClientOutput => clientToServer;

        internal async Task<JsonElement> ReadClientMessageAsync()
        {
            string contentLengthLine = await ReadLineAsync(clientToServer);
            Assert.StartsWith("Content-Length:", contentLengthLine, StringComparison.OrdinalIgnoreCase);
            int length = int.Parse(contentLengthLine[(contentLengthLine.IndexOf(':') + 1)..].Trim());
            Assert.Equal(string.Empty, await ReadLineAsync(clientToServer));
            byte[] body = new byte[length];
            await clientToServer.ReadExactlyAsync(body);
            using JsonDocument document = JsonDocument.Parse(body);
            return document.RootElement.Clone();
        }

        internal async Task SendResponseAsync(int requestSequence, object body) =>
            await SendServerMessageAsync(new
            {
                seq = 50 + requestSequence,
                type = "response",
                request_seq = requestSequence,
                success = true,
                body
            });

        internal async Task SendServerMessageAsync(object message)
        {
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(message);
            byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
            await serverToClient.WriteAsync(header);
            await serverToClient.WriteAsync(body);
        }

        internal async Task SendRawServerBytesAsync(byte[] bytes) => await serverToClient.WriteAsync(bytes);

        internal void CompleteServerOutput() => serverToClient.CompleteWrites();

        private static async Task<string> ReadLineAsync(Stream stream)
        {
            var bytes = new List<byte>();
            byte[] current = new byte[1];
            while (true)
            {
                int count = await stream.ReadAsync(current);
                if (count == 0)
                {
                    throw new EndOfStreamException();
                }

                if (current[0] == (byte)'\n')
                {
                    Assert.NotEmpty(bytes);
                    Assert.Equal((byte)'\r', bytes[^1]);
                    bytes.RemoveAt(bytes.Count - 1);
                    return Encoding.ASCII.GetString(bytes.ToArray());
                }

                bytes.Add(current[0]);
            }
        }
    }

    private sealed class ChannelByteStream : Stream
    {
        private readonly Channel<byte[]> chunks = Channel.CreateUnbounded<byte[]>();
        private byte[]? current;
        private int currentOffset;
        private bool disposed;

        public override bool CanRead => !disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => !disposed;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,
            CancellationToken cancellationToken = default)
        {
            if (buffer.Length == 0)
            {
                return 0;
            }

            while (current is null || currentOffset == current.Length)
            {
                if (!await chunks.Reader.WaitToReadAsync(cancellationToken))
                {
                    return 0;
                }

                if (!chunks.Reader.TryRead(out current))
                {
                    continue;
                }

                currentOffset = 0;
            }

            int count = Math.Min(buffer.Length, current.Length - currentOffset);
            current.AsMemory(currentOffset, count).CopyTo(buffer);
            currentOffset += count;
            return count;
        }

        public override void Write(byte[] buffer, int offset, int count) =>
            WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return chunks.Writer.WriteAsync(buffer.ToArray(), cancellationToken);
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true;
                chunks.Writer.TryComplete();
            }

            base.Dispose(disposing);
        }

        internal void CompleteWrites() => chunks.Writer.TryComplete();
    }
}