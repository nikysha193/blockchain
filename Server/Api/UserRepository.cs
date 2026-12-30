using Npgsql;

namespace Server.Api;

internal sealed record StoredUser(int Id, string Name, string Email, string Hash);

internal sealed class UserRepository(string connectionString)
{
    public async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(connectionString);
        try { await connection.OpenAsync(); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    public async Task CreateAsync(string name, string email, string hash)
    {
        await using var db = await OpenAsync();
        await using var command = new NpgsqlCommand(
            "INSERT INTO users(username,email,password_hash) VALUES(@name,@email,@hash)", db);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("hash", hash);
        await command.ExecuteNonQueryAsync();
    }

    public Task<StoredUser?> ByNameAsync(string name) =>
        FindAsync("SELECT id, username, email, password_hash FROM users WHERE lower(username)=lower(@value)", name);
    public Task<StoredUser?> ByEmailAsync(string email) =>
        FindAsync("SELECT id, username, email, password_hash FROM users WHERE lower(email)=lower(@value)", email);
    public Task<StoredUser?> ByIdAsync(int id) =>
        FindAsync("SELECT id, username, email, password_hash FROM users WHERE id=@value", id);

    private async Task<StoredUser?> FindAsync(string sql, object value)
    {
        await using var db = await OpenAsync();
        await using var query = new NpgsqlCommand(sql, db);
        query.Parameters.AddWithValue("value", value);
        await using var reader = await query.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        var user = new StoredUser(reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3));
        if (await reader.ReadAsync()) throw new InvalidDataException("Ambiguous identity");
        return user;
    }

    // Sign-in also locks the user before the session. Keep that order on every account update.
    private static async Task<bool> LockAccountAsync(NpgsqlConnection db, NpgsqlTransaction tx, int id, string token)
    {
        await using var query = new NpgsqlCommand("SELECT id FROM users WHERE id=@id FOR UPDATE", db, tx);
        query.Parameters.AddWithValue("id", id);
        return await query.ExecuteScalarAsync() != null && await Server.Auth.SessionStore.LockValidAsync(db, tx, token);
    }

    public async Task<bool> ReplacePasswordAsync(int userId, string oldHash, string newHash, string? token = null)
    {
        await using var db = await OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        if (token != null && !await LockAccountAsync(db, tx, userId, token)) return false;
        await using var update = new NpgsqlCommand("""
            WITH changed AS (
                UPDATE users SET password_hash=@replacement
                WHERE id=@user AND password_hash=@expected RETURNING id
            ), revoked AS (
                DELETE FROM user_sessions WHERE user_id IN (SELECT id FROM changed)
            ) SELECT EXISTS(SELECT FROM changed)
            """, db, tx);
        update.Parameters.AddWithValue("replacement", newHash);
        update.Parameters.AddWithValue("expected", oldHash);
        update.Parameters.AddWithValue("user", userId);
        bool changed = await update.ExecuteScalarAsync() is true;
        await tx.CommitAsync();
        return changed;
    }

    public async Task<bool> UpdateSettingsAsync(int id, string token, string language, bool dark)
    {
        await using var db = await OpenAsync();
        await using var tx = await db.BeginTransactionAsync();
        if (!await LockAccountAsync(db, tx, id, token)) return false;
        await using var update = new NpgsqlCommand(
            "UPDATE users SET language=@language,dark_theme=@dark WHERE id=@id", db, tx);
        update.Parameters.AddWithValue("id", id);
        update.Parameters.AddWithValue("language", language);
        update.Parameters.AddWithValue("dark", dark);
        bool saved = await update.ExecuteNonQueryAsync() == 1;
        await tx.CommitAsync();
        return saved;
    }

    public async Task<string> RecipientsAsync(int userId)
    {
        await using var db = await OpenAsync();
        await using var query = new NpgsqlCommand("SELECT id, username FROM users WHERE id<>@id ORDER BY username", db);
        query.Parameters.AddWithValue("id", userId);
        await using var reader = await query.ExecuteReaderAsync();
        var users = new List<object>();
        while (await reader.ReadAsync()) users.Add(new { id = reader.GetInt32(0), username = reader.GetString(1) });
        return System.Text.Json.JsonSerializer.Serialize(new { success = true, status = 200, users });
    }
}
