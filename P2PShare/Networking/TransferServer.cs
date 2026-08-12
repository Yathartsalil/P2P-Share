using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.Sockets;
using System.Text;
using P2PShare.Storage;

namespace P2PShare.Networking;

public sealed class TransferServer : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly CacheStore _store;
    private readonly CancellationTokenSource _cts = new();

    public TransferServer(int port, CacheStore store)
    {
        _listener = new TcpListener(IPAddress.Any, port);
        _store = store;
    }

    public int Port { get; private set; }

    public Task StartAsync()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        return Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                _ = Task.Run(() => HandleAsync(client), _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task HandleAsync(TcpClient client)
    {
        try
        {
            client.NoDelay = true;
            await using var stream = client.GetStream();
            var pipeReader = PipeReader.Create(stream);
            var request = await ReadLineAsync(pipeReader, _cts.Token);
            if (request is null) return;

            var parts = request.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !parts[0].Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                await WriteLineAsync(stream, "ERR invalid-command");
                return;
            }

            var key = parts[1].Trim();
            if (!_store.TryGet(key, out var entry) || entry is null)
            {
                await WriteLineAsync(stream, "ERR not-found");
                return;
            }

            await WriteLineAsync(stream, $"OK {entry.Length} {entry.FileName}");
            await using var file = new FileStream(_store.GetPath(key), FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await CopyWithPipelinesAsync(file, stream, _cts.Token);
        }
        catch { /* A disconnected peer is normal for a LAN transfer. */ }
        finally { client.Dispose(); }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        _listener.Stop();
        _cts.Dispose();
        await Task.CompletedTask;
    }

    private static async Task CopyWithPipelinesAsync(Stream source, Stream destination, CancellationToken ct)
    {
        var pipe = new Pipe(new PipeOptions(pauseWriterThreshold: 8 * 1024 * 1024, resumeWriterThreshold: 4 * 1024 * 1024));
        var writerTask = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var memory = pipe.Writer.GetMemory(1024 * 1024);
                    var read = await source.ReadAsync(memory, ct);
                    if (read == 0) break;
                    pipe.Writer.Advance(read);
                    var flush = await pipe.Writer.FlushAsync(ct);
                    if (flush.IsCompleted) break;
                }
            }
            finally { await pipe.Writer.CompleteAsync(); }
        }, ct);

        try
        {
            while (true)
            {
                var result = await pipe.Reader.ReadAsync(ct);
                var buffer = result.Buffer;
                foreach (var segment in buffer)
                    await destination.WriteAsync(segment, ct);
                pipe.Reader.AdvanceTo(buffer.End);
                if (result.IsCompleted && buffer.Length == 0) break;
            }
        }
        finally
        {
            await pipe.Reader.CompleteAsync();
            await writerTask;
        }
    }

    private static async Task<string?> ReadLineAsync(PipeReader reader, CancellationToken ct)
    {
        while (true)
        {
            var result = await reader.ReadAsync(ct);
            var buffer = result.Buffer;
            var position = buffer.PositionOf((byte)'\n');
            if (position is not null)
            {
                var line = buffer.Slice(0, position.Value);
                reader.AdvanceTo(buffer.GetPosition(1, position.Value));
                return Encoding.UTF8.GetString(line.ToArray()).TrimEnd('\r');
            }
            if (result.IsCompleted) { reader.AdvanceTo(buffer.End); return null; }
            reader.AdvanceTo(buffer.Start, buffer.End);
        }
    }

    private static ValueTask WriteLineAsync(Stream stream, string text, CancellationToken ct = default) =>
        stream.WriteAsync(Encoding.UTF8.GetBytes(text + "\r\n"), ct);
}
