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
    private readonly DocumentService documents;
    private readonly X509Certificate2 certificate;
    private readonly TimeSpan deadline;
    internal ApiHandler Handler => apiHandler;
    internal int Port => ((IPEndPoint)listener.LocalEndPoint!).Port;

    public ServerSocket(string connectionString)
        : this(connectionString, GetDocumentsDirectory(), new ServerKeyProtector(), int.Parse(Environment.GetEnvironmentVariable("SD_PORT") ?? "6000"), FrameConnection.Deadline, Transport.LoadServerCertificate()) { }

    internal ServerSocket(string connectionString, string directory, ServerKeyProtector protector,
        int port, TimeSpan deadline, X509Certificate2 certificate)
    {
        apiHandler = new ApiHandler(connectionString, protector, directory);
        documents = new DocumentService(apiHandler.Documents, apiHandler.Storage);
        this.deadline = deadline;
        this.certificate = certificate;
        Directory.CreateDirectory(directory);
        listener.Bind(new IPEndPoint(IPAddress.Loopback, port));
        listener.Listen(MaxConcurrentClients);
    }

    public async Task StartAsync(CancellationToken stopping = default)
    {
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        var cleanup = apiHandler.Storage.RunAsync(shutdown.Token);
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
                        await tls.ShutdownAsync().WaitAsync(lifetime.Token);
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
            await cleanup;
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
            if (action is "send_document" or "mark_verified" or "download_document" or "delete_document" or "change_password" or "save_settings" or "logout")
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
                response = await documents.UploadAsync(wire, root, token);
            else if (action == "download_document")
            {
                await documents.DownloadAsync(wire, root, () => downloadStarted = true);
                return;
            }
            else if (action is "login" or "register" or "change_password" or "forgot_password_reset")
            {
                await passwordSlots.WaitAsync(token);
                try { response = await apiHandler.HandleAsync(action, root, token); }
                finally { passwordSlots.Release(); }
            }
            else response = await apiHandler.HandleAsync(action, root, token);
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

    internal static string GetDocumentsDirectory()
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
