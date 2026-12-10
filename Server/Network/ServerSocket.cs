using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Server.Api;

namespace Server.Network;

public class ServerSocket
{
    private const int Port = 6000;

    // Максимальный размер одного encrypted-документа:
    // 100 MB.
    private const int MaxFileSize =
        100 * 1024 * 1024;

    // При записи файла не создаём огромный byte[].
    // Получаем файл небольшими частями по 64 KB.
    private const int FileBufferSize =
        64 * 1024;


    private readonly Socket serverSocket;

    private readonly ApiHandler apiHandler;

    private readonly string documentsDirectory;


    public ServerSocket(
        string connectionString
    )
    {
        // ApiHandler выполняет:
        //
        // Login
        // Register
        // Forgot Password
        // get_users
        // сохранение metadata документа.
        apiHandler =
            new ApiHandler(
                connectionString
            );


        // Папка, где Server хранит
        // ТОЛЬКО encrypted-файлы.
        documentsDirectory =
            GetDocumentsDirectory();


        // Если папки ещё нет,
        // создаём её автоматически.
        Directory.CreateDirectory(
            documentsDirectory
        );


        // Создаём наш собственный TCP Socket.
        serverSocket =
            new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp
            );


        // Server принимает подключения
        // на порту 6000.
        var socketEndPoint =
            new IPEndPoint(
                IPAddress.Any,
                Port
            );


        // Привязываем Socket к порту.
        serverSocket.Bind(
            socketEndPoint
        );


        // Начинаем ждать подключения Client.
        serverSocket.Listen();
    }


    // ==========================================
    // START SERVER
    // ==========================================

    public async Task StartAsync()
    {
        while (true)
        {
            // Ждём подключения Client.
            Socket clientSocket =
                await serverSocket.AcceptAsync();


            // Пока обрабатываем Client по одному.
            //
            // Для школьного проекта этого достаточно,
            // а позже при необходимости можно
            // добавить параллельную обработку.
            await HandleClientAsync(
                clientSocket
            );
        }
    }


    // ==========================================
    // HANDLE CLIENT
    // ==========================================

    private async Task HandleClientAsync(
        Socket clientSocket
    )
    {
        using (clientSocket)
        {
            try
            {
                // ==================================
                // FRAME 1:
                // JSON COMMAND / METADATA
                // ==================================

                string message =
                    await ReceiveMessageAsync(
                        clientSocket
                    );


                using JsonDocument document =
                    JsonDocument.Parse(
                        message
                    );


                JsonElement root =
                    document.RootElement;


                string action =
                    GetStringProperty(
                        root,
                        "action"
                    );


                // ==================================
                // SPECIAL BINARY COMMAND
                // ==================================

                // send_document отличается от
                // login/register/get_users.
                //
                // После JSON metadata Client
                // отправляет ещё один Frame:
                //
                // [4 bytes length]
                // [encrypted file bytes]
                if (action == "send_document")
                {
                    await HandleSendDocumentAsync(
                        clientSocket,
                        root
                    );

                    return;
                }


                if (action == "download_document")
                {
                    await HandleDownloadDocumentAsync(
                        clientSocket,
                        root
                    );

                    return;
                }


                // ==================================
                // NORMAL JSON COMMAND
                // ==================================

                string response =
                    await apiHandler.HandleAsync(
                        action,
                        root
                    );


                await SendMessageAsync(
                    clientSocket,
                    response
                );
            }

            catch (JsonException)
            {
                await TrySendErrorAsync(
                    clientSocket,
                    400,
                    "Invalid JSON"
                );
            }

            catch (InvalidDataException exception)
            {
                await TrySendErrorAsync(
                    clientSocket,
                    400,
                    exception.Message
                );
            }

            catch
            {
                await TrySendErrorAsync(
                    clientSocket,
                    500,
                    "Server error"
                );
            }
        }
    }


    // ==========================================
    // SEND DOCUMENT
    // ==========================================

    private async Task HandleSendDocumentAsync(
        Socket clientSocket,
        JsonElement data
    )
    {
        // ======================================
        // 1. READ METADATA
        // ======================================

        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        int receiverId =
            GetInt32Property(
                data,
                "receiverId"
            );


        string originalFileName =
            GetStringProperty(
                data,
                "originalFileName"
            );


        long originalFileSize =
            GetInt64Property(
                data,
                "fileSize"
            );


        string documentHash =
            GetStringProperty(
                data,
                "documentHash"
            );


        string aesKey =
            GetStringProperty(
                data,
                "aesKey"
            );


        string aesNonce =
            GetStringProperty(
                data,
                "aesNonce"
            );


        string aesTag =
            GetStringProperty(
                data,
                "aesTag"
            );


        // Никогда не доверяем пути,
        // который может прислать Client.
        //
        // Например:
        // C:\Users\Sandro\secret.pdf
        //
        // превращаем просто в:
        // secret.pdf
        originalFileName =
            Path.GetFileName(
                originalFileName
            );


        // ======================================
        // 2. BASIC METADATA VALIDATION
        // ======================================

        if (string.IsNullOrWhiteSpace(
                sessionToken
            ))
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    401,
                    "Session token is required"
                )
            );

            return;
        }


        if (receiverId <= 0)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "Receiver is required"
                )
            );

            return;
        }


        if (string.IsNullOrWhiteSpace(
                originalFileName
            ))
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "File name is required"
                )
            );

            return;
        }


        // В PostgreSQL:
        // original_file_name VARCHAR(255).
        if (originalFileName.Length > 255)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "File name is too long"
                )
            );

            return;
        }


        if (originalFileSize <= 0 ||
            originalFileSize > MaxFileSize)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "Invalid file size"
                )
            );

            return;
        }


        if (string.IsNullOrWhiteSpace(
                documentHash
            ) ||
            string.IsNullOrWhiteSpace(
                aesKey
            ) ||
            string.IsNullOrWhiteSpace(
                aesNonce
            ) ||
            string.IsNullOrWhiteSpace(
                aesTag
            ))
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "Encryption metadata is incomplete"
                )
            );

            return;
        }


        // ======================================
        // 3. READ BINARY FRAME LENGTH
        // ======================================

        int encryptedFileLength =
            await ReceiveFrameLengthAsync(
                clientSocket
            );


        if (encryptedFileLength <= 0 ||
            encryptedFileLength > MaxFileSize)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    400,
                    "Invalid encrypted file size"
                )
            );

            return;
        }


        // ======================================
        // 4. CREATE SAFE SERVER FILE NAME
        // ======================================

        // Реальное имя пользователя
        // НЕ используется как имя файла.
        //
        // Например:
        // contract.pdf
        //
        // на Server становится:
        // 0f37ab...c91.enc
        string storedFileName =
            Guid.NewGuid()
                .ToString("N")
            + ".enc";


        string fullFilePath =
            Path.Combine(
                documentsDirectory,
                storedFileName
            );


        bool fileCreated =
            false;


        try
        {
            // ==================================
            // 5. RECEIVE ENCRYPTED FILE
            // ==================================

            await ReceiveFileAsync(
                clientSocket,
                fullFilePath,
                encryptedFileLength
            );


            fileCreated =
                true;


            // ==================================
            // 6. SAVE METADATA IN POSTGRESQL
            // ==================================

            string response =
                await apiHandler
                    .CreateDocumentTransferAsync(
                        sessionToken,
                        receiverId,
                        originalFileName,
                        storedFileName,
                        originalFileSize,
                        documentHash,
                        aesKey,
                        aesNonce,
                        aesTag
                    );


            // Если PostgreSQL / validation
            // отказали, encrypted-файл
            // тоже нельзя оставлять на диске.
            bool success =
                ResponseIsSuccessful(
                    response
                );


            if (!success)
            {
                DeleteFileIfExists(
                    fullFilePath
                );

                fileCreated =
                    false;
            }


            // ==================================
            // 7. FINAL RESPONSE
            // ==================================

            await SendMessageAsync(
                clientSocket,
                response
            );
        }

        catch
        {
            // Если ошибка произошла после
            // создания файла, удаляем
            // незавершённый файл.
            if (fileCreated ||
                File.Exists(fullFilePath))
            {
                DeleteFileIfExists(
                    fullFilePath
                );
            }


            throw;
        }
    }



    // ==========================================
    // DOWNLOAD DOCUMENT
    // ==========================================

    private async Task HandleDownloadDocumentAsync(
        Socket clientSocket,
        JsonElement data
    )
    {
        string sessionToken =
            GetStringProperty(
                data,
                "sessionToken"
            );


        int transferId =
            GetInt32Property(
                data,
                "transferId"
            );


        DocumentDownloadResult result =
            await apiHandler
                .GetDocumentDownloadAsync(
                    sessionToken,
                    transferId
                );


        if (!result.Success)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    result.Status,
                    result.Message
                )
            );

            return;
        }


        // stored_file_name был создан самим Server,
        // но всё равно убираем любой возможный путь.
        string safeStoredFileName =
            Path.GetFileName(
                result.StoredFileName
            );


        string fullFilePath =
            Path.Combine(
                documentsDirectory,
                safeStoredFileName
            );


        if (!File.Exists(
                fullFilePath
            ))
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    404,
                    "Encrypted file not found"
                )
            );

            return;
        }


        var fileInfo =
            new FileInfo(
                fullFilePath
            );


        if (fileInfo.Length <= 0 ||
            fileInfo.Length > MaxFileSize ||
            fileInfo.Length > int.MaxValue)
        {
            await SendMessageAsync(
                clientSocket,
                CreateErrorResponse(
                    500,
                    "Stored file size is invalid"
                )
            );

            return;
        }


        // FRAME 1:
        // metadata + AES data.
        string metadataResponse =
            JsonSerializer.Serialize(
                new
                {
                    success = true,
                    status = 200,
                    message = "Document ready",
                    transferId =
                        result.TransferId,
                    originalFileName =
                        result.OriginalFileName,
                    fileSize =
                        result.FileSize,
                    documentHash =
                        result.DocumentHash,
                    aesKey =
                        result.AesKey,
                    aesNonce =
                        result.AesNonce,
                    aesTag =
                        result.AesTag
                }
            );


        await SendMessageAsync(
            clientSocket,
            metadataResponse
        );


        // FRAME 2:
        // encrypted bytes.
        await SendLengthAsync(
            clientSocket,
            (int)fileInfo.Length
        );


        await SendFileAsync(
            clientSocket,
            fullFilePath
        );


        // После успешной передачи encrypted bytes
        // меняем Sent -> Downloaded.
        try
        {
            await apiHandler
                .MarkDocumentDownloadedAsync(
                    sessionToken,
                    transferId
                );
        }
        catch
        {
            // Сам файл уже успешно передан.
            // Ошибка status не должна ломать download.
        }
    }


    // ==========================================
    // SEND FILE
    // ==========================================

    private static async Task SendFileAsync(
        Socket socket,
        string filePath
    )
    {
        await using var fileStream =
            new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                FileBufferSize,
                useAsync: true
            );


        byte[] buffer =
            new byte[FileBufferSize];


        while (true)
        {
            int read =
                await fileStream.ReadAsync(
                    buffer.AsMemory(
                        0,
                        buffer.Length
                    )
                );


            if (read == 0)
            {
                break;
            }


            await SendAllAsync(
                socket,
                buffer,
                read
            );
        }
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


        // Наш Frame:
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


        // JSON-команды у нас маленькие.
        //
        // Не разрешаем Client объявить,
        // например, JSON размером 500 MB.
        const int maxJsonSize =
            1024 * 1024;


        if (messageLength <= 0 ||
            messageLength > maxJsonSize)
        {
            throw new InvalidDataException(
                "Invalid message size"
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
    // RECEIVE BINARY FILE FRAME
    // ==========================================

    private static async Task ReceiveFileAsync(
        Socket socket,
        string filePath,
        int fileLength
    )
    {
        await using var fileStream =
            new FileStream(
                filePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                FileBufferSize,
                useAsync: true
            );


        byte[] buffer =
            new byte[FileBufferSize];


        int remainingBytes =
            fileLength;


        while (remainingBytes > 0)
        {
            int bytesToReceive =
                Math.Min(
                    buffer.Length,
                    remainingBytes
                );


            int received =
                await socket.ReceiveAsync(
                    buffer.AsMemory(
                        0,
                        bytesToReceive
                    ),
                    SocketFlags.None
                );


            if (received == 0)
            {
                throw new SocketException(
                    (int)SocketError.ConnectionReset
                );
            }


            await fileStream.WriteAsync(
                buffer.AsMemory(
                    0,
                    received
                )
            );


            remainingBytes -=
                received;
        }


        await fileStream.FlushAsync();
    }


    // ==========================================
    // FRAME LENGTH
    // ==========================================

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


        // Мы передаём длину
        // в Network / Big Endian порядке.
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


    private static async Task SendLengthAsync(
        Socket socket,
        int length
    )
    {
        byte[] lengthBytes =
            BitConverter.GetBytes(
                length
            );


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


    // ==========================================
    // JSON PROPERTY HELPERS
    // ==========================================

    private static string GetStringProperty(
        JsonElement data,
        string propertyName
    )
    {
        if (data.TryGetProperty(
                propertyName,
                out JsonElement property
            ))
        {
            return property.GetString()
                ?? "";
        }


        return "";
    }


    private static int GetInt32Property(
        JsonElement data,
        string propertyName
    )
    {
        if (data.TryGetProperty(
                propertyName,
                out JsonElement property
            ) &&
            property.TryGetInt32(
                out int value
            ))
        {
            return value;
        }


        return 0;
    }


    private static long GetInt64Property(
        JsonElement data,
        string propertyName
    )
    {
        if (data.TryGetProperty(
                propertyName,
                out JsonElement property
            ) &&
            property.TryGetInt64(
                out long value
            ))
        {
            return value;
        }


        return 0;
    }


    // ==========================================
    // RESPONSE HELPERS
    // ==========================================

    private static string CreateErrorResponse(
        int status,
        string message
    )
    {
        return JsonSerializer.Serialize(
            new
            {
                success = false,
                status = status,
                message = message
            }
        );
    }


    private static bool ResponseIsSuccessful(
        string response
    )
    {
        try
        {
            using JsonDocument document =
                JsonDocument.Parse(
                    response
                );


            JsonElement root =
                document.RootElement;


            return
                root.TryGetProperty(
                    "success",
                    out JsonElement successProperty
                )
                &&
                successProperty.ValueKind ==
                    JsonValueKind.True;
        }

        catch
        {
            return false;
        }
    }


    private static async Task TrySendErrorAsync(
        Socket socket,
        int status,
        string message
    )
    {
        try
        {
            await SendMessageAsync(
                socket,
                CreateErrorResponse(
                    status,
                    message
                )
            );
        }

        catch
        {
            // Connection уже закрыто.
        }
    }


    // ==========================================
    // FILE HELPERS
    // ==========================================

    private static void DeleteFileIfExists(
        string filePath
    )
    {
        try
        {
            if (File.Exists(
                    filePath
                ))
            {
                File.Delete(
                    filePath
                );
            }
        }

        catch
        {
            // Cleanup не должен скрыть
            // основную ошибку.
        }
    }


    private static string GetDocumentsDirectory()
    {
        // В development пытаемся найти
        // реальную папку проекта Server,
        // чтобы Storage не создавался
        // внутри bin/Debug/netX.
        DirectoryInfo? currentDirectory =
            new DirectoryInfo(
                AppContext.BaseDirectory
            );


        while (currentDirectory != null)
        {
            string projectFile =
                Path.Combine(
                    currentDirectory.FullName,
                    "Server.csproj"
                );


            if (File.Exists(
                    projectFile
                ))
            {
                return Path.Combine(
                    currentDirectory.FullName,
                    "Storage",
                    "Documents"
                );
            }


            currentDirectory =
                currentDirectory.Parent;
        }


        // Fallback для publish.
        return Path.Combine(
            AppContext.BaseDirectory,
            "Storage",
            "Documents"
        );
    }
}
