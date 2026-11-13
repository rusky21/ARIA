using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;

namespace Aria.Additive.Mcp;

public enum McpWireMessage { Other, Initialize, Initialized, List, Call, Progress, Cancelled, Response }

// A private, one-writer/one-reader stream. No socket, filesystem, payload logging or unbounded queue.
public sealed class BoundedMcpStream(Action<McpWireMessage>? observe = null) : Stream
{
    public const int MaximumMessageBytes = 64 * 1024;
    public const int MaximumSessionBytes = 512 * 1024;
    public const int MaximumMessages = 64;
    private readonly Channel<byte[]> _frames = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(8) {
        SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait
    });
    private readonly MemoryStream _line = new(MaximumMessageBytes);
    private readonly CancellationTokenSource _closed = new();
    private readonly SemaphoreSlim _writer = new(1, 1);
    private byte[]? _current;
    private int _offset;
    private int _bytes;
    private int _messages;
    private int _disposed;
    public int Messages => Volatile.Read(ref _messages);
    public int Bytes => Volatile.Read(ref _bytes);
    public override bool CanRead => _disposed == 0;
    public override bool CanWrite => _disposed == 0;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed != 0, this);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
        await _writer.WaitAsync(linked.Token).ConfigureAwait(false);
        try
        {
            if (buffer.Length > MaximumSessionBytes - _bytes) throw new IOException("MCP_SESSION_LIMIT");
            _bytes += buffer.Length;
            // Inspect before SDK ReadLineAsync can allocate an oversized string.
            for (var index = 0; index < buffer.Length; index++)
            {
                var value = buffer.Span[index];
                if (value != (byte)'\n')
                {
                    if (_line.Length >= MaximumMessageBytes) throw new IOException("MCP_MESSAGE_LIMIT");
                    _line.WriteByte(value);
                    continue;
                }
                if (++_messages > MaximumMessages || _line.Length == 0) throw new IOException("MCP_FRAME_LIMIT");
                byte[]? frame = _line.ToArray();
                try
                {
                    Validate(frame);
                    var newlineFrame = new byte[frame.Length + 1];
                    frame.CopyTo(newlineFrame, 0);
                    newlineFrame[^1] = (byte)'\n';
                    try { await _frames.Writer.WriteAsync(newlineFrame, linked.Token).ConfigureAwait(false); }
                    catch { CryptographicOperations.ZeroMemory(newlineFrame); throw; }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(frame);
                    CryptographicOperations.ZeroMemory(_line.GetBuffer());
                    _line.SetLength(0);
                }
            }
        }
        catch
        {
            _closed.Cancel();
            _frames.Writer.TryComplete();
            throw;
        }
        finally { _writer.Release(); }
    }

    private void Validate(byte[] frame)
    {
        try
        {
            using var document = JsonDocument.Parse(frame, new() { MaxDepth = 16 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
            Unique(document.RootElement);
            var method = document.RootElement.TryGetProperty("method", out var value) ? value.GetString() : null;
            observe?.Invoke(method switch {
                "initialize" => McpWireMessage.Initialize, "notifications/initialized" => McpWireMessage.Initialized,
                "tools/list" => McpWireMessage.List, "tools/call" => McpWireMessage.Call,
                "notifications/progress" => McpWireMessage.Progress, "notifications/cancelled" => McpWireMessage.Cancelled,
                null => McpWireMessage.Response, _ => McpWireMessage.Other
            });
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        { throw new IOException("MCP_INVALID_FRAME"); }
    }

    private static void Unique(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in value.EnumerateObject()) { if (!names.Add(item.Name)) throw new JsonException(); Unique(item.Value); }
        }
        else if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) Unique(item);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.Length == 0) return 0;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
        if (_current is null)
        {
            if (!await _frames.Reader.WaitToReadAsync(linked.Token).ConfigureAwait(false)) return 0;
            if (!_frames.Reader.TryRead(out _current)) return 0;
            _offset = 0;
        }
        var count = Math.Min(buffer.Length, _current.Length - _offset);
        _current.AsMemory(_offset, count).CopyTo(buffer);
        _offset += count;
        if (_offset == _current.Length) { CryptographicOperations.ZeroMemory(_current); _current = null; }
        return count;
    }

    protected override void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _closed.Cancel(); _frames.Writer.TryComplete();
        if (_current is not null) CryptographicOperations.ZeroMemory(_current);
        while (_frames.Reader.TryRead(out var frame)) CryptographicOperations.ZeroMemory(frame);
        CryptographicOperations.ZeroMemory(_line.GetBuffer());
        base.Dispose(disposing);
    }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();
    public override void Flush() { }
    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
