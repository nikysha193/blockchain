using System.Security.Cryptography.X509Certificates;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SecureDocuments.Network;
using Server.Api;
using Server.Security;

namespace Server.Network;

public class ServerSocket
{
    private const int MaxConcurrentClients = 50;
    private readonly SemaphoreSlim clientSlots = new(MaxConcurrentClients, MaxConcurrentClients);
    private readonly SemaphoreSlim passwordSlots = new(2, 2);
    private readonly Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
    private readonly ApiHandler apiHandler;
    private readonly string documentsDirectory;
    private readonly X509Certificate2 certificate;
    private readonly TimeSpan deadline;
    internal ApiHandler Handler => apiHandler;
    internal int Port => ((IPEndPoint)listener.LocalEndPoint!).Port;

    public ServerSocket(string connectionString)
        : this(connectionString, GetDocumentsDirectory(), new ServerKeyProtector(), int.Parse(Environment.GetEnvironmentVariable("SD_PORT") ?? "6000"), FrameConnection.Deadline, Transport.LoadServerCertificate()) { }

    internal ServerSocket(string connectionString, string directory, ServerKeyProtector protector,
        int port, TimeSpan deadline, X509Certificate2 certificate)
    {
        apiHandler = new ApiHandler(connectionString, protector);
        documentsDirectory = directory;
        this.deadline = deadline;
        this.certificate = certificate;
        Directory.CreateDirectory(directory);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, port));
        listener.Listen(MaxConcurrentClients);
    }

    public async Task StartAsync(CancellationToken stopping = default)
    {
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        try
        {
            while (true)
            {
                await clientSlots.WaitAsync(stopping);
                Socket socket;
                try
                {
                    socket = await listener.AcceptAsync(stopping);
                }
                catch (SocketException error)
                {
                    clientSlots.Release();
                    Console.Error.WriteLine($"Accept failed: {error.SocketErrorCode}");
                    await Task.Delay(250, stopping);
                    continue;
                }
                catch
                {
                    clientSlots.Release();
                    throw;
                }

                // Never cancel scheduling: the worker owns the socket and the slot.
                _ = Task.Run(async () =>
                {
                    try
                    {
                        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(shutdown.Token);
                        lifetime.CancelAfter(deadline);
                        using var stream = new NetworkStream(socket);
                        using var tls = await Transport.ServerAsync(stream, certificate, lifetime.Token);
                        await HandleAsync(new FrameConnection(tls, lifetime.Token), lifetime.Token);
                    }
                    catch (Exception ex) when (ex is OperationCanceledException or EndOfStreamException or SocketException) { }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine($"Client failed: {ex.GetType().Name}");
                    }
                    finally
                    {
                        socket.Dispose();
                        clientSlots.Release();
                    }
                });
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
        finally
        {
            listener.Dispose();
            shutdown.Cancel();
            // Drain active handlers, including file cleanup and pending commits.
            for (int i = 0; i < MaxConcurrentClients; i++) await clientSlots.WaitAsync();
            certificate.Dispose();
        }
    }

    private static string Error(int status, string message) =>
        JsonSerializer.Serialize(new { success = false, status, message });

    private async Task HandleAsync(FrameConnection wire, CancellationToken token)
    {
        string response;
        bool downloadStarted = false;
        try
        {
            using var document = JsonDocument.Parse(await wire.ReadJsonAsync());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("action", out var field) || field.ValueKind != JsonValueKind.String)
                throw new InvalidDataException();

            string action = field.GetString()!;
            if (action is "send_document" or "mark_verified" or "download_document" or "delete_document" or "change_password" or "logout")
            {
                string session = root.TryGetProperty("sessionToken", out var credential) ? credential.GetString() ?? "" : "";
                int status = await apiHandler.sessionStore.ReserveAsync(session,
                    root.TryGetProperty("requestId", out var id) && id.TryGetGuid(out var guid) ? guid : Guid.Empty,
                    root.TryGetProperty("timestamp", out var time) ? time.GetInt64() : 0, token);
                if (status != 200)
                {
                    await wire.WriteJsonAsync(Error(status, "Session or request rejected"));
                    return;
                }
            }
            if (action == "send_document")
                response = await UploadAsync(wire, root, token);
            else if (action == "download_document")
            {
                await DownloadAsync(wire, root, () => downloadStarted = true);
                return;
            }
            else if (action is "login" or "register" or "forgot_password_reset")
            {
                await passwordSlots.WaitAsync(token);
                try { response = await apiHandler.HandleAsync(action, root); }
                finally { passwordSlots.Release(); }
            }
            else response = await apiHandler.HandleAsync(action, root);
        }
        catch (Exception ex) when (!downloadStarted && ex is JsonException or InvalidDataException
            or DecoderFallbackException or KeyNotFoundException or FormatException or InvalidOperationException)
        {
            response = Error(400, "Invalid request");
        }
        catch (Exception ex) when (!downloadStarted && ex is not (OperationCanceledException or IOException or SocketException))
        {
            Console.Error.WriteLine($"Request failed: {ex.GetType().Name}");
            response = Error(500, "Server error");
        }
        await wire.WriteJsonAsync(response);
    }

    private static bool IsBase64(string value, int size)
    {
        Span<byte> buffer = stackalloc byte[32];
        return value.Length == (size + 2) / 3 * 4 &&
            Convert.TryFromBase64String(value, buffer, out int count) && count == size;
    }

    private static bool SafeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.EndsWith('.') ||
            name.EndsWith(' ') || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            name.IndexOfAny(['/', '\\', ':']) >= 0 || name.Any(char.IsControl)) return false;

        string stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL") &&
            !(stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) &&
              "123456789¹²³".Contains(stem[3]));
    }

    private async Task<string> UploadAsync(FrameConnection wire, JsonElement data, CancellationToken token)
    {
        string Field(string key) => data.TryGetProperty(key, out var value) ? value.GetString() ?? "" : "";
        string session = Field("sessionToken");


        int receiver = data.GetProperty("receiverId").GetInt32();
        long size = data.GetProperty("fileSize").GetInt64();
        string name = Field("originalFileName");
        string hash = Field("documentHash");
        string key = Field("aesKey");
        string nonce = Field("aesNonce");
        string tag = Field("aesTag");
        if (receiver <= 0 || size is <= 0 or > FrameConnection.UploadLimit || !SafeName(name) ||
            hash.Length != 64 || !hash.All(Uri.IsHexDigit) ||
            !IsBase64(key, 32) || !IsBase64(nonce, 12) || !IsBase64(tag, 16))
            return Error(400, "Invalid document metadata");

        if (!await apiHandler.CanSendToAsync(session, receiver, token))
            return Error(404, "Receiver unavailable");

        await wire.WriteJsonAsync(JsonSerializer.Serialize(new { success = true, status = 100, fileSize = size }));
        int length = await wire.ReadLengthAsync(FrameConnection.UploadLimit);
        if (length != size) return Error(400, "Inconsistent file size");

        string stored = Guid.NewGuid().ToString("N") + ".enc";
        string path = Path.Combine(documentsDirectory, stored);
        bool owned = false;
        bool committing = false;
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 65536, useAsync: true))
            {
                owned = true;
                await wire.ReceiveFileAsync(file, length);
            }
            token.ThrowIfCancellationRequested();
            var response = await apiHandler.CreateDocumentTransferAsync(session, receiver, name, stored,
                size, hash, key, nonce, tag, () => committing = true, token);
            if (!committing || JsonSerializer.Deserialize<JsonElement>(response).GetProperty("success").GetBoolean())
                return response;

            try
            {
                int? id = await apiHandler.ResolveUploadAsync(stored);
                if (id.HasValue)
                    return JsonSerializer.Serialize(new { success = true, status = 200, transferId = id, message = "Upload confirmed" });

                committing = false;
                return Error(503, "Upload was rolled back");
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Storage reconciliation pending: {ex.GetType().Name}");
                return response;
            }
        }
        finally
        {
            // Once COMMIT starts, preserve the file even if the acknowledgement is lost.
            if (owned && !committing)
            {
                try { File.Delete(path); }
                catch (Exception ex) { Console.Error.WriteLine($"Upload cleanup failed: {ex.GetType().Name}"); }
            }
        }
    }

    private async Task DownloadAsync(FrameConnection wire, JsonElement data, Action beginResponse)
    {
        string session = data.GetProperty("sessionToken").GetString() ?? "";
        int id = data.GetProperty("transferId").GetInt32();
        var result = await apiHandler.GetDocumentDownloadAsync(session, id);
        if (!result.Success)
        {
            await wire.WriteJsonAsync(Error(result.Status, result.Message));
            return;
        }

        string path = Path.Combine(documentsDirectory, Path.GetFileName(result.StoredFileName));
        if (!File.Exists(path))
        {
            await wire.WriteJsonAsync(Error(404, "Encrypted file not found"));
            return;
        }
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, true);
        if (file.Length is <= 0 or > FrameConnection.DownloadLimit || file.Length != result.FileSize)
        {
            await wire.WriteJsonAsync(Error(500, "Invalid stored file size"));
            return;
        }

        beginResponse();
        await wire.WriteJsonAsync(JsonSerializer.Serialize(new
        {
            success = true, status = 200, message = "Document ready",
            transferId = id, originalFileName = result.OriginalFileName, fileSize = result.FileSize,
            documentHash = result.DocumentHash, aesKey = result.AesKey,
            aesNonce = result.AesNonce, aesTag = result.AesTag
        }));
        await wire.SendFileAsync(file, (int)file.Length);
        await apiHandler.MarkDocumentDownloadedAsync(session, id);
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
