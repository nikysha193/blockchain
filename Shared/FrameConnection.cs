using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

namespace SecureDocuments.Network;

internal sealed class FrameConnection(Stream stream, CancellationToken lifetime)
{
    public const int UploadLimit = 25 * 1024 * 1024;
    public const int DownloadLimit = 100 * 1024 * 1024; // Existing documents
    private const int JsonLimit = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    public static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    private async Task ReadAsync(Memory<byte> remaining)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        while (!remaining.IsEmpty)
        {
            timeout.CancelAfter(Idle);
            int count = await stream.ReadAsync(remaining, timeout.Token);
            if (count == 0) throw new EndOfStreamException();
            remaining = remaining[count..];
        }
    }

    private async Task WriteAsync(ReadOnlyMemory<byte> bytes)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        timeout.CancelAfter(Idle);
        await stream.WriteAsync(bytes, timeout.Token);
    }

    private async Task WriteLengthAsync(int length)
    {
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, length);
        await WriteAsync(header);
    }

    public async Task<int> ReadLengthAsync(int limit)
    {
        byte[] header = new byte[4];
        await ReadAsync(header);
        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > limit) throw new InvalidDataException();
        return length;
    }

    public async Task<string> ReadJsonAsync()
    {
        byte[] bytes = new byte[await ReadLengthAsync(JsonLimit)];
        await ReadAsync(bytes);
        return Utf8.GetString(bytes);
    }

    public async Task WriteJsonAsync(string json)
    {
        if (Utf8.GetByteCount(json) is <= 0 or > JsonLimit) throw new InvalidDataException();
        byte[] bytes = Utf8.GetBytes(json);
        await WriteLengthAsync(bytes.Length);
        await WriteAsync(bytes);
    }

    public async Task SendFileAsync(Stream source, int length)
    {
        await WriteLengthAsync(length);
        byte[] buffer = new byte[65536];
        while (length > 0)
        {
            int count = await source.ReadAsync(buffer.AsMemory(0, Math.Min(length, buffer.Length)), lifetime);
            if (count == 0) throw new EndOfStreamException();
            await WriteAsync(buffer.AsMemory(0, count));
            length -= count;
        }
    }

    public async Task ReceiveFileAsync(Stream destination, int length)
    {
        byte[] buffer = new byte[65536];
        while (length > 0)
        {
            Memory<byte> chunk = buffer.AsMemory(0, Math.Min(length, buffer.Length));
            await ReadAsync(chunk);
            await destination.WriteAsync(chunk, lifetime);
            length -= chunk.Length;
        }
        await destination.FlushAsync(lifetime);
    }
}
