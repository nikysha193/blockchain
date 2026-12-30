using System.Net.Security;
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClientCSharp.Auth;
using ClientCSharp.Network;
using ClientCSharp.Security;
using Npgsql;
using Server.Network;
using Server.Security;

static void Check(bool ok, string scenario)
{
    if (!ok) throw new Exception("FAIL " + scenario);
    Console.WriteLine("PASS " + scenario);
}

static JsonElement Parse(string json) => JsonSerializer.Deserialize<JsonElement>(json);
static int Status(string json) => Parse(json).GetProperty("status").GetInt32();
var ticketClock = new TestClock();
var tickets = new LoginTicketStore(ticketClock);
var ticket = tickets.CreateTicket("test", false, "en", false, Guid.NewGuid().ToString(), DateTimeOffset.UtcNow.AddMinutes(2), 1);
int consumed = 0;
Parallel.For(0, 100, i => { if (tickets.TryUseTicket(ticket, out _)) Interlocked.Increment(ref consumed); });
Check(consumed == 1, "single-use ticket");
var expired = tickets.CreateTicket("test", false, "en", false, "test", ticketClock.Now.AddHours(1), 1);
ticketClock.Now = ticketClock.Now.AddMinutes(1);
Check(!tickets.TryUseTicket(expired, out _), "login ticket expires at one minute");

var settings = new NpgsqlConnectionStringBuilder
{
    Host = "127.0.0.1", Port = int.Parse(args.Single()), Username = "sdtest",
    Database = "postgres", Password = Environment.GetEnvironmentVariable("SD_TEST_PASSWORD")
        ?? throw new Exception("Run via Tests/Run.ps1")
};
await using var db = new NpgsqlConnection(settings.ConnectionString);
await db.OpenAsync();
string migrations = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Server/Migrations"));
foreach (string path in Directory.GetFiles(migrations, "*.sql").Order())
{
    await using var migration = new NpgsqlCommand(await File.ReadAllTextAsync(path), db);
    await migration.ExecuteNonQueryAsync();
}

await RestoreChecks.CheckInitialization(settings.ConnectionString, populated: false);
var directory = Directory.CreateTempSubdirectory("sd-files-");
using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(360));
var cert = TlsChecks.Certificate();
Environment.SetEnvironmentVariable("SD_TLS_PIN", cert.GetCertHashString(HashAlgorithmName.SHA256));
byte[] testKey = RandomNumberGenerator.GetBytes(32);
var server = new ServerSocket(settings.ConnectionString, directory.FullName,
    new ServerKeyProtector(testKey), 0, TimeSpan.FromSeconds(35), cert);
Task running = server.StartAsync(stop.Token);
var client = new ClientSocket(server.Port);
Task<string> Send(object request) => client.SendAsync(JsonSerializer.Serialize(request), stop.Token);
async Task<SslStream> Connect()
{
    var tcp = new TcpClient();
    await tcp.ConnectAsync(IPAddress.Loopback, server.Port, stop.Token);
    return await TlsChecks.Connect(tcp, stop.Token);
}
async Task Write(Stream stream, int length, byte[] body)
{
    byte[] header = new byte[4];
    BinaryPrimitives.WriteInt32BigEndian(header, length);
    await stream.WriteAsync(header.AsMemory(0, 1), stop.Token);
    await stream.WriteAsync(header.AsMemory(1), stop.Token);
    if (body.Length > 0) await stream.WriteAsync(body, stop.Token);
}
async Task<int> ReadStatus(Stream stream)
{
    byte[] header = new byte[4];
    await stream.ReadExactlyAsync(header, stop.Token);
    int length = BinaryPrimitives.ReadInt32BigEndian(header);
    if (length is <= 0 or > 1048576) throw new Exception("Bad response");
    byte[] body = new byte[length];
    await stream.ReadExactlyAsync(body, stop.Token);
    return Status(Encoding.UTF8.GetString(body));
}
try
{
    await TlsChecks.Run(server.Port, stop.Token);
    using var idle = await Connect();
    var watch = System.Diagnostics.Stopwatch.StartNew();
    async Task<bool> Trickle()
    {
        using var slow = await Connect();
        var stream = slow;
        await Write(stream, 100, [32]);
        var read = stream.ReadAsync(new byte[1], stop.Token).AsTask();
        while (await Task.WhenAny(read, Task.Delay(5000, stop.Token)) != read)
            await stream.WriteAsync(new byte[] { 32 }, stop.Token);
        return await read == 0 && watch.Elapsed.TotalSeconds is >= 33 and < 43;
    }
    var trickle = Trickle();
    async Task<bool> Idle()
    {
        int read = await idle.ReadAsync(new byte[1], stop.Token);
        return read == 0 && watch.Elapsed.TotalSeconds is >= 28 and < 34;
    }
    var idleRead = Idle();
    var replies = await Task.WhenAll(Enumerable.Range(0, 60).Select(i => Send(new { action = "get_users" })));
    Check(replies.All(r => Status(r) == 401) && !idleRead.IsCompleted, "60 concurrent requests alongside idle client");
    foreach (int length in new[] { -1, 0, 1048577 })
    {
        using var bad = await Connect();
        await Write(bad, length, []);
        Check(await ReadStatus(bad) == 400, "invalid length " + length);
    }
    foreach (string json in new[] { "[]", "{", "{}", """{"action":1}""" })
        Check(Status(await client.SendAsync(json)) == 400, "invalid JSON or action");

    string password = Guid.NewGuid().ToString("N");
    async Task<string> Account(string username)
    {
        var request = new { action = "register", username, email = username + "@example.invalid", password };
        var results = await Task.WhenAll(Send(request), Send(request));
        Check(results.Select(Status).Order().SequenceEqual(new[] { 200, 409 }), "concurrent registration");
        return Parse(await Send(new { action = "login", username, password })).GetProperty("sessionToken").GetString()!;
    }
    string sender = await Account("alpha");
    string receiver = await Account("bravo");
    int receiverId = Parse(await Send(new { action = "get_users", sessionToken = sender }))
        .GetProperty("users")[0].GetProperty("id").GetInt32();
    byte[] plain = RandomNumberGenerator.GetBytes(150001);
    var encrypted = DocumentCrypto.Encrypt(plain);
    string Metadata(string sessionToken, string name = "test.bin") => JsonSerializer.Serialize(new
    {
        action = "send_document", sessionToken, receiverId, analysis = new { Status = "ANALYZED", DocumentType = "GENERAL", Sensitivity = "LOW", Categories = new[] { "PASSPORT" } }, confirmed = true, originalFileName = name, fileSize = plain.Length,
        documentHash = encrypted.DocumentHash, aesKey = encrypted.AesKeyBase64,
        aesNonce = encrypted.NonceBase64, aesTag = encrypted.TagBase64
    });
    using var source = new MemoryStream(encrypted.EncryptedBytes);
    Check(Status(await client.SendDocumentAsync(Metadata(""), source, plain.Length)) == 401 &&
        source.Position == 0, "unauthorized upload reads no body");
    foreach (var name in new[] { "../test", "CON.txt" })
        Check(Status(await client.SendDocumentAsync(Metadata(sender, name), source, plain.Length)) == 400 &&
            source.Position == 0, "unsafe name");

    foreach (var (key, value) in new (string, object)[] {
        ("fileSize", 0), ("fileSize", 25*1024*1024 + 1), ("fileSize", 100*1024*1024 + 1),
        ("aesKey", "not-base64"), ("aesTag", "bad"), ("aesNonce", "bad"),
        ("documentHash", new string('Z', 64)), ("receiverId", -1), ("confirmed", false)
    })
    {
        var bad = System.Text.Json.Nodes.JsonNode.Parse(Metadata(sender))!;
        bad[key] = System.Text.Json.Nodes.JsonValue.Create(value);
        Check(Status(await client.SendDocumentAsync(bad.ToJsonString(), source, plain.Length)) == 400 &&
            source.Position == 0, "preflight rejects invalid " + key);
    }

    byte[] RawMetadata() => Encoding.UTF8.GetBytes(ClientSocket.Stamp(Metadata(sender)));
    foreach (int size in new[] { plain.Length - 1, plain.Length })
    {
        using var tcp = await Connect();
        var stream = tcp;
        byte[] metadata = RawMetadata();
        await Write(stream, metadata.Length, metadata);
        Check(await ReadStatus(stream) == 100, "upload ready");
        await Write(stream, size, size == plain.Length ? encrypted.EncryptedBytes[..70000] : []);
        if (size != plain.Length) Check(await ReadStatus(stream) == 400, "length mismatch");
    }
    await Task.Delay(500);
    Check(directory.GetFiles().Length == 0, "interrupted upload cleanup");

    async Task<int> Upload()
    {
        using var body = new MemoryStream(encrypted.EncryptedBytes);
        var response = Parse(await client.SendDocumentAsync(Metadata(sender), body, plain.Length));
        return response.GetProperty("transferId").GetInt32();
    }
    var ids = await Task.WhenAll(Upload(), Upload(), Upload());
    Check(ids.Distinct().Count() == 3 && directory.GetFiles().Length == 3, "concurrent uploads");
    var classified = Parse(await Send(new { action = "get_inbox", sessionToken = receiver })).GetProperty("documents")[0];
    Check(classified.GetProperty("sensitivity").GetString() == "HIGH" &&
        classified.GetProperty("categories")[0].GetString() == "PASSPORT", "safe metadata persisted and visible");
    int transferId = ids[0];
    Task<DownloadedDocumentPacket> Download(string sessionToken) => client.DownloadDocumentAsync(
        JsonSerializer.Serialize(new { action = "download_document", sessionToken, transferId }));
    Check((await Download(sender)).EncryptedBytes.Length == 0, "sender cannot download");
    var packet = await Download(receiver);
    var info = Parse(packet.MetadataJson);
    string Field(string name) => info.GetProperty(name).GetString()!;
    Check(DocumentCrypto.Decrypt(packet.EncryptedBytes, Field("aesKey"), Field("aesNonce"), Field("aesTag"))
        .SequenceEqual(plain) && Field("documentHash") == encrypted.DocumentHash, "byte-identical download");
    Task<string> Verify(string sessionToken) => Send(new { action = "mark_verified", sessionToken, transferId });
    Check(Status(await Verify(sender)) == 404, "sender cannot verify");
    var verifies = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Verify(receiver)));
    var history = Parse(await Send(new { action = "get_history", sessionToken = receiver }));
    Check(verifies.All(v => Status(v) == 200) && history.GetProperty("chainValid").GetBoolean() &&
        history.GetProperty("blocks").GetArrayLength() == 4, "16 verifies produce one VERIFIED and valid chain");
    using (var lost = await Connect())
    {
        var stream = lost;
        byte[] metadata = RawMetadata();
        await Write(stream, metadata.Length, metadata);
        Check(await ReadStatus(stream) == 100, "ready before disconnect");
        await Write(stream, plain.Length, encrypted.EncryptedBytes);
        await lost.ShutdownAsync();
        // Close without consuming the final response.
    }
    await using var count = new NpgsqlCommand("SELECT count(*) FROM document_transfers", db);
    for (int i = 0; i < 50 && (long)(await count.ExecuteScalarAsync())! < 4; i++)
        await Task.Delay(100);
    Check((long)(await count.ExecuteScalarAsync())! == 4 && directory.GetFiles().Length == 4,
        "committed file survives unread response");
    Check(Status(await Send(new { action = "get_sent", sessionToken = sender })) == 200, "sent list");
    Check(await idleRead, "30 second idle timeout");
    Check(await trickle, "35 second test deadline despite progress");
    Check(Status(await Send(new { action = "get_inbox", sessionToken = receiver })) == 200, "listener remains live");
    var commit = server.Handler.Documents.CommitUpload;
    server.Handler.Documents.CommitUpload = async tx => { await tx.RollbackAsync(); throw new IOException(); };
    using var rollbackBody = new MemoryStream(encrypted.EncryptedBytes);
    Check(Status(await client.SendDocumentAsync(Metadata(sender), rollbackBody, plain.Length)) == 503 &&
        directory.GetFiles().Length == 4, "lost acknowledgement after rollback removes only uncommitted file");
    server.Handler.Documents.CommitUpload = async tx => { await tx.CommitAsync(); throw new IOException(); };
    int confirmed = await Upload();
    Check(confirmed > 0 && directory.GetFiles().Length == 5 && (long)(await count.ExecuteScalarAsync())! == 5,
        "lost COMMIT acknowledgement resolved against PostgreSQL");
    server.Handler.Documents.CommitUpload = commit;
    string? reset = null;
    server.Handler.recovery.Deliver = (_, code) => { reset = code; return Task.CompletedTask; };
    var charlie = await Account("charlie");
    string email = "charlie@example.invalid";
    await Send(new { action = "forgot_password_request", email });
    var resetRequest = new { action = "forgot_password_reset", email, code = reset, newPassword = Guid.NewGuid().ToString("N") };
    var attempts = await Task.WhenAll(Send(resetRequest), Send(resetRequest));
    Check(reset != null && attempts.Count(x => Status(x) == 200) == 1, "reset code consumed once");
    Check(Status(await Send(new { action = "session", sessionToken = charlie })) == 401, "reset revokes session");
    using var downloads = new DownloadTicketStore(ticketClock);
    var link = downloads.CreateTicket(plain, "file.bin", "1", sender, transferId);
    Check(!downloads.TryTakeTicket(link, "2", receiver, out _) && !downloads.TryTakeTicket(link, "1", receiver, out _) &&
        downloads.TryTakeTicket(link, "1", sender, out _) && !downloads.TryTakeTicket(link, "1", sender, out _), "download ticket ownership");
    var oldLink = downloads.CreateTicket(plain, "file.bin", "1", sender, transferId);
    ticketClock.Now = ticketClock.Now.AddMinutes(5);
    Check(!downloads.TryTakeTicket(oldLink, "1", sender, out _), "download expires at five minutes");
    for (int i = 0; i < 10; i++) downloads.CreateTicket([1], "file.bin", "1", sender, transferId);
    try { downloads.CreateTicket([1], "file.bin", "1", sender, transferId); throw new Exception("Owner limit exceeded"); }
    catch (InvalidOperationException) { }
    downloads.Discard("1", transferId);
    var fresh = downloads.CreateTicket([1], "file.bin", "1", sender, transferId);
    Check(downloads.TryTakeTicket(fresh, "1", sender, out _), "per-owner ticket quota and deletion cleanup");
    var retry = new { action = "mark_verified", sessionToken = receiver, transferId, requestId = Guid.NewGuid(),
        timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
    Check(Status(await Send(retry)) == 200 && Status(await Send(retry)) == 409 &&
        Status(await Send(retry with { timestamp = retry.timestamp - 120 })) == 400, "replay and expired request");
    async Task<string> Stored(int id)
    {
        await using var query = new NpgsqlCommand("SELECT stored_file_name FROM document_transfers WHERE id=@id", db);
        query.Parameters.AddWithValue("id", id);
        return Path.Combine(directory.FullName, (string)(await query.ExecuteScalarAsync())!);
    }
    Task<string> Delete(string sessionToken, int id) =>
        Send(new { action = "delete_document", sessionToken, transferId = id });
    var outsider = Parse(await Send(new { action = "login", username = "charlie", password = resetRequest.newPassword }))
        .GetProperty("sessionToken").GetString()!;
    Check(Status(await Verify(outsider)) == 404 && Status((await Download(outsider)).MetadataJson) == 404,
        "unrelated user cannot download or verify");
    Check(Status(await Send(new { action = "get_account", sessionToken = "invalid" })) == 401 &&
        Parse(await Send(new { action = "get_account", sessionToken = outsider, userId = receiverId }))
            .GetProperty("username").GetString() == "charlie", "account identity comes from session");
    Check(Status(await Send(new { action = "login", username = "quote'--", password })) == 401,
        "SQL metacharacters handled as data");
    Check(Status(await Delete(sender, transferId)) == 404 && Status(await Delete(outsider, transferId)) == 404,
        "sender and unrelated user cannot delete");
    string damaged = await Stored(ids[1]);
    var copy = await File.ReadAllBytesAsync(damaged);
    copy[0] ^= 1;
    await File.WriteAllBytesAsync(damaged, copy);
    Check(Status(await Send(new { action = "mark_verified", sessionToken = receiver, transferId = ids[1] })) == 422,
        "server rejects corrupted ciphertext");
    copy[0] ^= 1;
    await File.WriteAllBytesAsync(damaged, copy);
    string target = await Stored(transferId);
    using (File.Open(target, FileMode.Open, FileAccess.Read, FileShare.None))
    {
        var result = Parse(await Delete(receiver, transferId));
        Check(result.GetProperty("success").GetBoolean() && result.GetProperty("cleanupPending").GetBoolean(),
            "locked storage queues deletion");
    }
    await server.Handler.Storage.RetryAsync(stop.Token);
    Check(!File.Exists(target) && (long)(await count.ExecuteScalarAsync())! == 4 &&
        Status(await Delete(receiver, transferId)) == 404 && (await Download(receiver)).EncryptedBytes.Length == 0,
        "SQL DELETE and retry after releasing file");
    var inFlight = client.DownloadDocumentAsync(JsonSerializer.Serialize(new {
        action = "download_document", sessionToken = receiver, transferId = ids[2]
    }), stop.Token);
    var race = await Task.WhenAll(Delete(receiver, ids[2]), Delete(receiver, ids[2]),
        Send(new { action = "mark_verified", sessionToken = receiver, transferId = ids[2] }));
    Check(race.Take(2).Select(Status).Order().SequenceEqual(new[] { 200, 404 }) && Status(race[2]) is 200 or 404,
        "concurrent deletion and verification");
    var competingDownload = await inFlight;
    Check(Status(competingDownload.MetadataJson) switch {
        200 => competingDownload.EncryptedBytes.SequenceEqual(encrypted.EncryptedBytes),
        404 => competingDownload.EncryptedBytes.Length == 0,
        _ => false
    }, "concurrent download and deletion");
    await server.Handler.Storage.RetryAsync(stop.Token);
    foreach (string participant in new[] { sender, receiver, outsider })
    {
        var events = Parse(await Send(new { action = "get_history", sessionToken = participant }));
        Check(events.GetProperty("chainValid").GetBoolean() &&
            events.GetProperty("blocks").EnumerateArray().Count(x => x.GetProperty("action").GetString() == "DELETED")
                == (participant == outsider ? 0 : 2), "valid chain and private deletion history");
    }
    await using var tamper = new NpgsqlCommand("UPDATE blockchain_blocks SET document_hash=@bad WHERE transfer_id=@id", db);
    tamper.Parameters.AddWithValue("bad", new string('0', 64));
    tamper.Parameters.AddWithValue("id", transferId);
    await tamper.ExecuteNonQueryAsync();
    Check(!Parse(await Send(new { action = "get_history", sessionToken = receiver })).GetProperty("chainValid").GetBoolean(),
        "global validation detects altered test block");
    tamper.Parameters["bad"].Value = encrypted.DocumentHash;
    await tamper.ExecuteNonQueryAsync();
    var newToken = Parse(await Send(new { action = "login", username = "alpha", password, rememberMe = true }))
        .GetProperty("sessionToken").GetString()!;
    Check(Status(await Send(new { action = "session", sessionToken = sender })) == 401 &&
        await new Server.Auth.SessionStore(settings.ConnectionString).FindAsync(newToken) != null,
        "one durable session after store restart");
    Check(Status(await Send(new { action = "logout", sessionToken = newToken })) == 200 &&
        Status(await Send(new { action = "session", sessionToken = newToken })) == 401, "logout revocation");
    await AuthChecks.Run(settings.ConnectionString, password);
    await AiChecks.Run();
    var change = new { action = "change_password", sessionToken = outsider, password = resetRequest.newPassword,
        newPassword = Guid.NewGuid().ToString("N") };
    Check(Status(await Send(change with { password = password })) == 403 && Status(await Send(change)) == 200 &&
        Status(await Send(new { action = "session", sessionToken = outsider })) == 401, "change password verifies and revokes");
    await BrowserFlow.Run(server.Port, password, stop.Token);
    var durable = Parse(await Send(new { action = "login", username = "alpha", password })).GetProperty("sessionToken").GetString()!;
    var recipient = Parse(await Send(new { action = "login", username = "bravo", password })).GetProperty("sessionToken").GetString()!;
    foreach (int size in new[] { 1, 25 * 1024 * 1024 })
    {
        byte[] input = RandomNumberGenerator.GetBytes(size);
        var body = DocumentCrypto.Encrypt(input);
        var header = JsonSerializer.Serialize(new {
            action = "send_document", sessionToken = durable, receiverId, originalFileName = "boundary.bin",
            fileSize = size, confirmed = true, documentHash = body.DocumentHash, aesKey = body.AesKeyBase64,
            aesNonce = body.NonceBase64, aesTag = body.TagBase64
        });
        using var stream = new MemoryStream(body.EncryptedBytes);
        var uploaded = Parse(await client.SendDocumentAsync(header, stream, size, stop.Token));
        var id = uploaded.GetProperty("transferId").GetInt32();
        var downloaded = await client.DownloadDocumentAsync(JsonSerializer.Serialize(new {
            action = "download_document", sessionToken = recipient, transferId = id
        }), stop.Token);
        Check(body.EncryptedBytes.SequenceEqual(downloaded.EncryptedBytes) &&
            Status(await Send(new { action = "mark_verified", sessionToken = recipient, transferId = id })) == 200,
            $"upload, download and verify {size} bytes");
    }
    await RestoreChecks.CheckInitialization(settings.ConnectionString, populated: true);
    await RestoreChecks.Run(settings, migrations, directory, testKey, durable, stop.Token);
}
finally
{
    stop.Cancel();
    await running.WaitAsync(TimeSpan.FromSeconds(10));
    directory.Delete(true);
}
