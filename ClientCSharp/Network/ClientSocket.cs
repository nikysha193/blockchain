using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace ClientCSharp.Network;

public class ClientSocket
{
    private const int Port = 6000;

    // Максимальный размер JSON-ответа от Server.
    private const int MaxMessageSize =
        1024 * 1024;

    // Размер части файла,
    // которую отправляем за один раз.
    private const int FileBufferSize =
        64 * 1024;


    // ==========================================
    // NORMAL JSON REQUEST
    // ==========================================

    public async Task<string> SendAsync(
        string message
    )
    {
        // Создаём наш TCP Socket.
        using Socket socket =
            CreateSocket();


        // Подключаемся к Server
        // на этом компьютере, порт 6000.
        await socket.ConnectAsync(
            IPAddress.Loopback,
            Port
        );


        // Отправляем обычный JSON Frame.
        await SendMessageAsync(
            socket,
            message
        );


        // Получаем JSON-ответ Server.
        string response =
            await ReceiveMessageAsync(
                socket
            );


        return response;
    }


    // ==========================================
    // SEND DOCUMENT
    // ==========================================

    public async Task<string> SendDocumentAsync(
        string metadataJson,
        Stream encryptedFileStream,
        long encryptedFileLength
    )
    {
        // Наш TCP Frame хранит длину
        // в 4 байтах Int32.
        //
        // Server сейчас разрешает максимум 100 MB,
        // поэтому этого более чем достаточно.
        if (encryptedFileLength <= 0 ||
            encryptedFileLength > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(encryptedFileLength),
                "Invalid encrypted file size."
            );
        }


        // Поток должен уметь читать данные.
        if (!encryptedFileStream.CanRead)
        {
            throw new ArgumentException(
                "Encrypted file stream must be readable.",
                nameof(encryptedFileStream)
            );
        }


        using Socket socket =
            CreateSocket();


        await socket.ConnectAsync(
            IPAddress.Loopback,
            Port
        );


        // ======================================
        // FRAME 1:
        // JSON METADATA
        // ======================================

        await SendMessageAsync(
            socket,
            metadataJson
        );


        // ======================================
        // FRAME 2:
        // ENCRYPTED FILE BYTES
        // ======================================

        await SendLengthAsync(
            socket,
            (int)encryptedFileLength
        );


        await SendStreamAsync(
            socket,
            encryptedFileStream,
            encryptedFileLength
        );


        // ======================================
        // FINAL SERVER RESPONSE
        // ======================================

        string response =
            await ReceiveMessageAsync(
                socket
            );


        return response;
    }



    // ==========================================
    // DOWNLOAD DOCUMENT
    // ==========================================

    public async Task<DownloadedDocumentPacket>
        DownloadDocumentAsync(
            string requestJson
        )
    {
        using Socket socket =
            CreateSocket();


        await socket.ConnectAsync(
            IPAddress.Loopback,
            Port
        );


        // Request:
        // action = download_document
        await SendMessageAsync(
            socket,
            requestJson
        );


        // FRAME 1:
        // Server metadata / error JSON.
        string metadataJson =
            await ReceiveMessageAsync(
                socket
            );


        bool success =
            false;


        try
        {
            using JsonDocument document =
                JsonDocument.Parse(
                    metadataJson
                );


            success =
                document.RootElement
                    .TryGetProperty(
                        "success",
                        out JsonElement successProperty
                    )
                &&
                successProperty.ValueKind ==
                    JsonValueKind.True;
        }
        catch
        {
            success =
                false;
        }


        // Если Server вернул ошибку,
        // второго binary frame не будет.
        if (!success)
        {
            return new DownloadedDocumentPacket
            {
                MetadataJson =
                    metadataJson
            };
        }


        // FRAME 2:
        // encrypted bytes.
        int encryptedFileLength =
            await ReceiveFrameLengthAsync(
                socket
            );


        const int maxFileSize =
            100 * 1024 * 1024;


        if (encryptedFileLength <= 0 ||
            encryptedFileLength > maxFileSize)
        {
            throw new InvalidDataException(
                "Invalid encrypted file size."
            );
        }


        byte[] encryptedBytes =
            new byte[
                encryptedFileLength
            ];


        await ReceiveExactAsync(
            socket,
            encryptedBytes
        );


        return new DownloadedDocumentPacket
        {
            MetadataJson =
                metadataJson,

            EncryptedBytes =
                encryptedBytes
        };
    }


    // ==========================================
    // CREATE SOCKET
    // ==========================================

    private static Socket CreateSocket()
    {
        return new Socket(
            AddressFamily.InterNetwork,
            SocketType.Stream,
            ProtocolType.Tcp
        );
    }


    // ==========================================
    // SEND TEXT FRAME
    // ==========================================

    private static async Task SendMessageAsync(
        Socket socket,
        string message
    )
    {
        // Text -> UTF-8 bytes.
        byte[] messageBytes =
            Encoding.UTF8.GetBytes(
                message
            );


        // Frame:
        //
        // [4 bytes length]
        // [message bytes]
        await SendLengthAsync(
            socket,
            messageBytes.Length
        );


        await SendAllAsync(
            socket,
            messageBytes
        );
    }


    // ==========================================
    // RECEIVE TEXT FRAME
    // ==========================================

    private static async Task<string> ReceiveMessageAsync(
        Socket socket
    )
    {
        int messageLength =
            await ReceiveFrameLengthAsync(
                socket
            );


        // Защита от неправильной
        // или слишком большой длины.
        if (messageLength <= 0 ||
            messageLength > MaxMessageSize)
        {
            throw new InvalidDataException(
                "Invalid server response size."
            );
        }


        byte[] messageBytes =
            new byte[messageLength];


        await ReceiveExactAsync(
            socket,
            messageBytes
        );


        return Encoding.UTF8.GetString(
            messageBytes
        );
    }


    // ==========================================
    // SEND FILE STREAM
    // ==========================================

    private static async Task SendStreamAsync(
        Socket socket,
        Stream sourceStream,
        long bytesToSend
    )
    {
        byte[] buffer =
            new byte[FileBufferSize];


        long remainingBytes =
            bytesToSend;


        while (remainingBytes > 0)
        {
            int bytesToRead =
                (int)Math.Min(
                    buffer.Length,
                    remainingBytes
                );


            int read =
                await sourceStream.ReadAsync(
                    buffer.AsMemory(
                        0,
                        bytesToRead
                    )
                );


            if (read == 0)
            {
                throw new EndOfStreamException(
                    "Encrypted file stream ended before all bytes were sent."
                );
            }


            await SendAllAsync(
                socket,
                buffer,
                read
            );


            remainingBytes -=
                read;
        }
    }


    // ==========================================
    // FRAME LENGTH
    // ==========================================

    private static async Task SendLengthAsync(
        Socket socket,
        int length
    )
    {
        byte[] lengthBytes =
            BitConverter.GetBytes(
                length
            );


        // Network Byte Order =
        // Big Endian.
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(
                lengthBytes
            );
        }


        await SendAllAsync(
            socket,
            lengthBytes
        );
    }


    private static async Task<int> ReceiveFrameLengthAsync(
        Socket socket
    )
    {
        byte[] lengthBytes =
            new byte[4];


        await ReceiveExactAsync(
            socket,
            lengthBytes
        );


        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(
                lengthBytes
            );
        }


        return BitConverter.ToInt32(
            lengthBytes,
            0
        );
    }


    // ==========================================
    // SEND ALL BYTES
    // ==========================================

    private static async Task SendAllAsync(
        Socket socket,
        byte[] data
    )
    {
        await SendAllAsync(
            socket,
            data,
            data.Length
        );
    }


    private static async Task SendAllAsync(
        Socket socket,
        byte[] data,
        int count
    )
    {
        int totalSent =
            0;


        while (totalSent < count)
        {
            int sent =
                await socket.SendAsync(
                    data.AsMemory(
                        totalSent,
                        count - totalSent
                    ),
                    SocketFlags.None
                );


            if (sent == 0)
            {
                throw new SocketException(
                    (int)SocketError.ConnectionReset
                );
            }


            totalSent +=
                sent;
        }
    }


    // ==========================================
    // RECEIVE EXACT BYTES
    // ==========================================

    private static async Task ReceiveExactAsync(
        Socket socket,
        byte[] buffer
    )
    {
        int totalReceived =
            0;


        while (totalReceived <
               buffer.Length)
        {
            int received =
                await socket.ReceiveAsync(
                    buffer.AsMemory(
                        totalReceived
                    ),
                    SocketFlags.None
                );


            if (received == 0)
            {
                throw new SocketException(
                    (int)SocketError.ConnectionReset
                );
            }


            totalReceived +=
                received;
        }
    }
}

public class DownloadedDocumentPacket
{
    public string MetadataJson { get; set; } =
        "";

    public byte[] EncryptedBytes { get; set; } =
        Array.Empty<byte>();
}

