using System.Buffers;
using System.IO.Pipelines;
using System.Net.Sockets;
using System.Text;
using P2PShare.Models;
using P2PShare.Storage;

namespace P2PShare.Networking;

public sealed class TransferClient
{
    public async Task<CacheEntry> DownloadAsync(Peer peer, string key, CacheStore store, CancellationToken ct = default)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(peer.Address, peer.Port, ct);
        await using var stream = client.GetStream();
        await stream.WriteAsync(Encoding.UTF8.GetBytes($"GET {key}\r\n"), ct);

        var pipeReader = PipeReader.Create(stream);
        var header = await ReadLineAsync(pipeReader, ct) ?? throw new IOException("Peer closed connection before response.");
        if (!header.StartsWith("OK ", StringComparison.Ordinal))
            throw new FileNotFoundException($"Peer refused request: {header}");

        var parts = header.Split(' ', 3);
        if (parts.Length < 3 || !long.TryParse(parts[1], out var length))
            throw new InvalidDataException("Invalid peer response header.");

        using var limited = new LengthLimitedStream(stream, length);
        await store.AddReceivedAsync(key, parts[2], length, limited, ct);
        return store.TryGet(key, out var entry) && entry is not null ? entry : throw new InvalidOperationException("Received file was not indexed.");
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

    private sealed class LengthLimitedStream(Stream inner, long remaining) : Stream
    {
        private long _remaining = remaining;
        public override bool CanRead => inner.CanRead; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => _remaining; public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).GetAwaiter().GetResult();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_remaining <= 0) return 0;
            var toRead = (int)Math.Min(buffer.Length, _remaining);
            var read = await inner.ReadAsync(buffer[..toRead], ct);
            _remaining -= read;
            return read;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();
        public override void Flush() => throw new NotSupportedException(); public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
