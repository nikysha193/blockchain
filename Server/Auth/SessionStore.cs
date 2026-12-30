using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Server.Auth;

public sealed record UserSession(int UserId, string Username, string? Language, bool Dark);

public sealed class SessionStore(string connectionString)
{
    private static byte[] Digest(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    public async Task<(string Token, DateTime Expires)?> IssueAsync(NpgsqlConnection connection, int userId,
        string verifiedHash, bool remember)
    {
        await using var tx = await connection.BeginTransactionAsync();
        // Serialize sign-ins and reject a password changed while BCrypt ran.
        await using var check = new NpgsqlCommand(
            "SELECT id FROM users WHERE id=@user AND password_hash=@hash FOR UPDATE", connection, tx);
        check.Parameters.AddWithValue("user", userId);
        check.Parameters.AddWithValue("hash", verifiedHash);
        if (await check.ExecuteScalarAsync() == null) return null;
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var expires = DateTime.UtcNow.AddMinutes(remember ? 7 * 24 * 60 : 30);
        await using var issue = new NpgsqlCommand("""
            DELETE FROM user_sessions WHERE user_id=@user;
            INSERT INTO user_sessions(user_id, token_hash, expires_at) VALUES(@user, @digest, @expires);
            """, connection, tx);
        issue.Parameters.AddWithValue("user", userId);
        issue.Parameters.AddWithValue("digest", Digest(token));
        issue.Parameters.AddWithValue("expires", expires);
        await issue.ExecuteNonQueryAsync();
        await tx.CommitAsync();
        return (token, expires);
    }

    public async Task<UserSession?> FindAsync(string token)
    {
        if (token.Length != 64) return null;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var query = new NpgsqlCommand("""
            SELECT user_id, username, language, dark_theme FROM user_sessions JOIN users ON users.id=user_id
            WHERE token_hash=@hash AND expires_at > clock_timestamp()
            """, connection);
        query.Parameters.AddWithValue("hash", Digest(token));
        await using var reader = await query.ExecuteReaderAsync();
        return await reader.ReadAsync() ? new UserSession(reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.GetBoolean(3)) : null;
    }

    public static async Task<bool> LockValidAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string token)
    {
        await using var check = new NpgsqlCommand("""
            SELECT user_id FROM user_sessions WHERE token_hash=@hash AND expires_at>clock_timestamp() FOR SHARE
            """, connection, tx);
        check.Parameters.AddWithValue("hash", Digest(token));
        return await check.ExecuteScalarAsync() != null;
    }

    public async Task RevokeAsync(string token)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("DELETE FROM user_sessions WHERE token_hash=@hash", connection);
        command.Parameters.AddWithValue("hash", Digest(token));
        await command.ExecuteNonQueryAsync();
    }

    public async Task<int> ReserveAsync(string token, Guid id, long timestamp, CancellationToken cancellation)
    {
        if (token.Length != 64) return 401;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellation);
        await using var tx = await connection.BeginTransactionAsync(cancellation);
        var hash = Digest(token);
        await using var gate = new NpgsqlCommand("""
            SELECT user_id FROM user_sessions WHERE token_hash=@hash AND expires_at>clock_timestamp() FOR UPDATE
            """, connection, tx);
        gate.Parameters.AddWithValue("hash", hash);
        if (await gate.ExecuteScalarAsync(cancellation) == null) return 401;
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (timestamp < now - 30 || timestamp > now + 30 || id == Guid.Empty) return 400;
        await using var cleanup = new NpgsqlCommand(
            "DELETE FROM session_requests WHERE token_hash=@hash AND expires_at <= clock_timestamp()", connection, tx);
        cleanup.Parameters.AddWithValue("hash", hash);
        await cleanup.ExecuteNonQueryAsync(cancellation);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO session_requests(token_hash, request_id, expires_at)
            SELECT @hash, @id, clock_timestamp() + interval '65 seconds'
            WHERE (SELECT count(*) FROM session_requests WHERE token_hash=@hash) < 1024
            ON CONFLICT DO NOTHING
            """, connection, tx);
        insert.Parameters.AddWithValue("hash", hash);
        insert.Parameters.AddWithValue("id", id);
        if (await insert.ExecuteNonQueryAsync(cancellation) != 1) return 409;
        await tx.CommitAsync(cancellation);
        return 200;
    }
}
