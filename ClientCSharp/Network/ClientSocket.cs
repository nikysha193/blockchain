using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SecureDocuments.Network;

namespace ClientCSharp.Network;

public class ClientSocket
{
    private readonly int port;
    public ClientSocket() : this(int.Parse(Environment.GetEnvironmentVariable("SD_PORT") ?? "6000")) { }
    internal ClientSocket(int port) => this.port = port;

    private async Task<T> RequestAsync<T>(string json, Func<FrameConnection, Task<T>> receive,
        CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(FrameConnection.Deadline);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using (var connect = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token))
        {
            connect.CancelAfter(FrameConnection.Idle);
            await socket.ConnectAsync(IPAddress.Loopback, port, connect.Token);
        }

        using var stream = new NetworkStream(socket);
        using var tls = await Transport.ClientAsync(stream, Transport.Pin(), deadline.Token);
        var connection = new FrameConnection(tls, deadline.Token);
        await connection.WriteJsonAsync(Stamp(json));
        return await receive(connection);
    }

    internal static string Stamp(string json)
    {
        // Preserve caller-provided IDs for explicit retries.
        try
        {
            if (System.Text.Json.Nodes.JsonNode.Parse(json) is System.Text.Json.Nodes.JsonObject request &&
                request.ContainsKey("sessionToken"))
            {
                request["requestId"] ??= Guid.NewGuid();
                request["timestamp"] ??= DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                return request.ToJsonString();
            }
        }
        catch (JsonException) { }
        return json;
    }

    public Task<string> SendAsync(string message, CancellationToken cancellationToken = default) =>
        RequestAsync(message, connection => connection.ReadJsonAsync(), cancellationToken);

    public Task<string> SendDocumentAsync(string metadataJson, Stream encryptedFileStream,
        long encryptedFileLength, CancellationToken cancellationToken = default)
    {
        if (encryptedFileLength is <= 0 or > FrameConnection.UploadLimit)
            throw new ArgumentOutOfRangeException(nameof(encryptedFileLength));
        if (!encryptedFileStream.CanRead)
            throw new ArgumentException("Unreadable stream", nameof(encryptedFileStream));

        return RequestAsync(metadataJson, async connection =>
        {
            string response = await connection.ReadJsonAsync();
            using var document = JsonDocument.Parse(response);
            var root = document.RootElement;
            if (!root.GetProperty("success").GetBoolean()) return response;
            if (root.GetProperty("status").GetInt32() != 100 ||
                root.GetProperty("fileSize").GetInt64() != encryptedFileLength)
                throw new InvalidDataException("Unexpected upload acknowledgement");

            await connection.SendFileAsync(encryptedFileStream, (int)encryptedFileLength);
            return await connection.ReadJsonAsync();
        }, cancellationToken);
    }

    public Task<DownloadedDocumentPacket> DownloadDocumentAsync(string requestJson,
        CancellationToken cancellationToken = default) =>
        RequestAsync(requestJson, async connection =>
        {
            string json = await connection.ReadJsonAsync();
            using var document = JsonDocument.Parse(json);
            var packet = new DownloadedDocumentPacket { MetadataJson = json };
            if (!document.RootElement.GetProperty("success").GetBoolean()) return packet;

            int length = await connection.ReadLengthAsync(FrameConnection.DownloadLimit);
            if (length != document.RootElement.GetProperty("fileSize").GetInt64())
                throw new InvalidDataException("Inconsistent download size");
            packet.EncryptedBytes = new byte[length];
            using var destination = new MemoryStream(packet.EncryptedBytes);
            await connection.ReceiveFileAsync(destination, length);
            return packet;
        }, cancellationToken);
}

public class DownloadedDocumentPacket
{
    public string MetadataJson { get; set; } = "";
    public byte[] EncryptedBytes { get; set; } = [];
}
