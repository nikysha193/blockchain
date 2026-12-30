using System.Security.Cryptography;
using SecureDocuments.Network;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using Server.Auth;
using Server.Security;
using static Server.Api.AuthService;

namespace Server.Api;

internal sealed class DocumentRepository(string connectionString, SessionStore sessions, ServerKeyProtector protector, DocumentStorage storage)
{
    internal Func<NpgsqlTransaction, Task> CommitUpload { get; set; } = tx => tx.CommitAsync();

    public async Task<bool> CanSendToAsync(string token, int receiverId, CancellationToken cancellation)
    {
        var sender = await sessions.FindAsync(token);
        if (sender == null || sender.UserId == receiverId) return false;
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(cancellation);
        await using var query = new NpgsqlCommand("SELECT id FROM users WHERE id=@id", db);
        query.Parameters.AddWithValue("id", receiverId);
        return await query.ExecuteScalarAsync(cancellation) != null;
    }

    public async Task<int?> ResolveUploadAsync(string storedName)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(timeout.Token);
        await using var tx = await db.BeginTransactionAsync(timeout.Token);
        // Wait until a possibly unacknowledged INSERT has reached its final state.
        await using var barrier = new NpgsqlCommand("LOCK TABLE document_transfers IN SHARE MODE", db, tx);
        await barrier.ExecuteNonQueryAsync(timeout.Token);
        await using var query = new NpgsqlCommand(
            "SELECT id FROM document_transfers WHERE stored_file_name = @name", db, tx);
        query.Parameters.AddWithValue("name", storedName);
        return await query.ExecuteScalarAsync(timeout.Token) as int?;
    }

    public async Task<string> CreateDocumentTransferAsync(string token, int receiverId, string original,
        string stored, long size, string hash, string key, string nonce, string tag, Analysis analysis,
        Action onCommitStarting, CancellationToken cancellation)
    {
        var sender = await sessions.FindAsync(token);
        if (sender == null) return Reply(401, "Session expired");
        if (receiverId == sender.UserId) return Reply(400, "Invalid receiver");
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO document_transfers(sender_id,receiver_id,original_file_name,stored_file_name,
                file_size,document_hash,encrypted_aes_key,aes_nonce,aes_tag,status,analysis_status,document_type,sensitivity,categories)
            VALUES(@sender,@receiver,@original,@stored,@size,@hash,@key,@nonce,@tag,'Sent',@state,@type,@level,@categories)
            RETURNING id
            """, db, tx);
        insert.Parameters.AddWithValue("sender", sender.UserId);
        insert.Parameters.AddWithValue("receiver", receiverId);
        insert.Parameters.AddWithValue("original", original);
        insert.Parameters.AddWithValue("stored", stored);
        insert.Parameters.AddWithValue("size", size);
        insert.Parameters.AddWithValue("hash", hash);
        insert.Parameters.AddWithValue("key", protector.ProtectKey(key));
        insert.Parameters.AddWithValue("nonce", nonce);
        insert.Parameters.AddWithValue("tag", tag);
        insert.Parameters.AddWithValue("state", analysis.Status);
        insert.Parameters.AddWithValue("type", analysis.DocumentType);
        insert.Parameters.AddWithValue("level", analysis.Sensitivity);
        insert.Parameters.AddWithValue("categories", analysis.Categories);
        int id = (int)(await insert.ExecuteScalarAsync(cancellation))!;
        await using var snapshot = new NpgsqlCommand("""
            INSERT INTO transfer_audit(id,sender_id,receiver_id,original_file_name)
            SELECT id,sender_id,receiver_id,original_file_name FROM document_transfers WHERE id=@id
            """, db, tx);
        snapshot.Parameters.AddWithValue("id", id);
        await snapshot.ExecuteNonQueryAsync(cancellation);
        await BlockchainService.AddBlockchainBlockAsync(db, tx, id, hash, "SENT");
        if (!await SessionStore.LockValidAsync(db, tx, token)) return Reply(401, "Session expired");
        cancellation.ThrowIfCancellationRequested();
        onCommitStarting();
        try { await CommitUpload(tx); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Upload commit unconfirmed: {ex.GetType().Name}");
            return Reply(503, "Upload not confirmed. Check Sent before retrying.");
        }
        return JsonSerializer.Serialize(new { success = true, status = 200, message = "Document saved", transferId = id });
    }

    public async Task<string> ListAsync(int userId, bool inbox)
    {
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync();
        const string fields = """
            SELECT dt.id,u.username,dt.original_file_name,dt.file_size,dt.status,dt.created_at,dt.analysis_status,dt.document_type,dt.sensitivity,dt.categories
            FROM document_transfers dt JOIN users u ON
            """;
        string predicate = inbox
            ? " u.id=dt.sender_id WHERE dt.receiver_id=@user"
            : " u.id=dt.receiver_id WHERE dt.sender_id=@user";
        await using var query = new NpgsqlCommand(fields + predicate + " ORDER BY dt.created_at DESC,dt.id DESC", db);
        query.Parameters.AddWithValue("user", userId);
        var documents = new List<object>();
        await using var reader = await query.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            documents.Add(new
            {
                id = reader.GetInt32(0), senderUsername = inbox ? reader.GetString(1) : "",
                receiverUsername = inbox ? "" : reader.GetString(1), originalFileName = reader.GetString(2),
                fileSize = reader.GetInt64(3), status = reader.GetString(4),
                analysisStatus = reader.GetString(6), documentType = reader.GetString(7),
                sensitivity = reader.GetString(8), categories = reader.GetFieldValue<string[]>(9),
                createdAt = reader.GetDateTime(5).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
            });
        }
        return JsonSerializer.Serialize(new { success = true, status = 200, documents });
    }

    public async Task<DocumentDownloadResult> GetDocumentDownloadAsync(string token, int id)
    {
        var user = await sessions.FindAsync(token);
        if (user == null) return new() { Status = 401, Message = "Session expired" };
        if (id <= 0) return new() { Status = 400, Message = "Invalid id" };
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT original_file_name,stored_file_name,file_size,document_hash,encrypted_aes_key,aes_nonce,aes_tag
            FROM document_transfers WHERE id=@id AND receiver_id=@user
            """, db);
        query.Parameters.AddWithValue("id", id);
        query.Parameters.AddWithValue("user", user.UserId);
        await using var reader = await query.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return new() { Status = 404, Message = "Document not found" };
        return new()
        {
            Success = true, Status = 200, TransferId = id, OriginalFileName = reader.GetString(0),
            StoredFileName = reader.GetString(1), FileSize = reader.GetInt64(2), DocumentHash = reader.GetString(3),
            AesKey = protector.UnprotectKey(reader.GetString(4)), AesNonce = reader.GetString(5), AesTag = reader.GetString(6)
        };
    }

    public async Task MarkDocumentDownloadedAsync(string token, int id)
    {
        var user = await sessions.FindAsync(token);
        if (user == null) return;
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync();
        await using var update = new NpgsqlCommand("""
            UPDATE document_transfers SET status='Downloaded'
            WHERE id=@id AND receiver_id=@user AND status='Sent'
            """, db);
        update.Parameters.AddWithValue("id", id);
        update.Parameters.AddWithValue("user", user.UserId);
        await update.ExecuteNonQueryAsync();
    }

    private readonly SemaphoreSlim verificationSlots = new(2, 2);

    private async Task<bool> CheckContentAsync(string stored, long size, string hash, string protectedKey,
        string nonce, string tag, CancellationToken token)
    {
        if (size is <= 0 or > FrameConnection.DownloadLimit) return false;
        await verificationSlots.WaitAsync(token);
        byte[]? plain = null;
        byte[]? key = null;
        try
        {
            await using var file = File.OpenRead(storage.PathFor(stored));
            if (file.Length != size) return false;
            byte[] ciphertext = new byte[(int)size];
            await file.ReadExactlyAsync(ciphertext, token);
            key = Convert.FromBase64String(protector.UnprotectKey(protectedKey));
            plain = new byte[ciphertext.Length];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(Convert.FromBase64String(nonce), ciphertext, Convert.FromBase64String(tag), plain);
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(plain), Convert.FromHexString(hash));
        }
        catch (Exception ex) when (ex is IOException or CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }
        finally
        {
            if (key != null) CryptographicOperations.ZeroMemory(key);
            if (plain != null) CryptographicOperations.ZeroMemory(plain);
            verificationSlots.Release();
        }
    }

    public async Task<string> DeleteAsync(string token, int id, int user, CancellationToken cancellation)
    {
        if (id <= 0) return Reply(400, "Invalid id");
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        if (!await SessionStore.LockValidAsync(db, tx, token)) return Reply(401, "Session expired");
        await using var delete = new NpgsqlCommand("""
            DELETE FROM document_transfers WHERE id=@id AND receiver_id=@user
            RETURNING stored_file_name,document_hash
            """, db, tx);
        delete.Parameters.AddWithValue("id", id);
        delete.Parameters.AddWithValue("user", user);
        await using var row = await delete.ExecuteReaderAsync(cancellation);
        if (!await row.ReadAsync(cancellation)) return Reply(404, "Document not found");
        string stored = row.GetString(0);
        string hash = row.GetString(1);
        await row.CloseAsync();
        storage.PathFor(stored);
        await using var enqueue = new NpgsqlCommand(
            "INSERT INTO file_deletions(stored_file_name) VALUES(@file)", db, tx);
        enqueue.Parameters.AddWithValue("file", stored);
        await enqueue.ExecuteNonQueryAsync(cancellation);
        await BlockchainService.AddBlockchainBlockAsync(db, tx, id, hash, "DELETED");
        cancellation.ThrowIfCancellationRequested();
        await tx.CommitAsync();
        bool removed = await storage.TryRemoveAsync(stored, cancellation);
        return JsonSerializer.Serialize(new { success = true, status = 200, cleanupPending = !removed });
    }

    public async Task<string> VerifyAsync(string token, int id, int user, CancellationToken cancellation)
    {
        if (id <= 0) return Reply(400, "Invalid id");
        await using var db = new NpgsqlConnection(connectionString);
        await db.OpenAsync(cancellation);
        await using var tx = await db.BeginTransactionAsync(cancellation);
        if (!await SessionStore.LockValidAsync(db, tx, token)) return Reply(401, "Session expired");
        await using var select = new NpgsqlCommand("""
            SELECT status,document_hash,stored_file_name,file_size,encrypted_aes_key,aes_nonce,aes_tag FROM document_transfers WHERE id=@id AND receiver_id=@user FOR UPDATE
            """, db, tx);
        select.Parameters.AddWithValue("id", id);
        select.Parameters.AddWithValue("user", user);
        await using var reader = await select.ExecuteReaderAsync(cancellation);
        if (!await reader.ReadAsync(cancellation)) return Reply(404, "Document not found");
        string hash = reader.GetString(1);
        if (!await CheckContentAsync(reader.GetString(2), reader.GetInt64(3), hash, reader.GetString(4),
            reader.GetString(5), reader.GetString(6), cancellation))
            return Reply(422, "Document integrity check failed");
        if (reader.GetString(0) == "Verified") return Reply(200, "Already verified");
        await reader.CloseAsync();
        await using var update = new NpgsqlCommand("UPDATE document_transfers SET status='Verified' WHERE id=@id", db, tx);
        update.Parameters.AddWithValue("id", id);
        await update.ExecuteNonQueryAsync(cancellation);
        await BlockchainService.AddBlockchainBlockAsync(db, tx, id, hash, "VERIFIED");
        cancellation.ThrowIfCancellationRequested();
        await tx.CommitAsync();
        return Reply(200, "Document verified");
    }
}

public class DocumentDownloadResult
{
    public bool Success { get; set; }

    public int Status { get; set; }

    public string Message { get; set; } = "";

    public int TransferId { get; set; }

    public string OriginalFileName { get; set; } = "";

    public string StoredFileName { get; set; } = "";

    public long FileSize { get; set; }

    public string DocumentHash { get; set; } = "";

    public string AesKey { get; set; } = "";

    public string AesNonce { get; set; } = "";

    public string AesTag { get; set; } = "";
}
