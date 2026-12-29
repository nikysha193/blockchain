using Npgsql;

namespace Server.Api;

internal sealed class DocumentStorage(string connectionString, string directory)
{
    public string PathFor(string stored)
    {
        if (!stored.EndsWith(".enc", StringComparison.Ordinal) || stored.Length != 36 ||
            !Guid.TryParseExact(stored[..32], "N", out _)) throw new InvalidDataException("Invalid storage name");
        return Path.Combine(directory, stored);
    }

    public async Task<bool> TryRemoveAsync(string stored, CancellationToken token)
    {
        try
        {
            string path = PathFor(stored);
            await using var db = new NpgsqlConnection(connectionString);
            await db.OpenAsync(token);
            await using var tx = await db.BeginTransactionAsync(token);
            await using var check = new NpgsqlCommand("""
                SELECT stored_file_name FROM file_deletions WHERE stored_file_name=@file
                AND NOT EXISTS(SELECT 1 FROM document_transfers WHERE stored_file_name=@file)
                FOR UPDATE
                """, db, tx);
            check.Parameters.AddWithValue("file", stored);
            if (await check.ExecuteScalarAsync(token) == null) return false;
            File.Delete(path);
            await using var done = new NpgsqlCommand("DELETE FROM file_deletions WHERE stored_file_name=@file", db, tx);
            done.Parameters.AddWithValue("file", stored);
            await done.ExecuteNonQueryAsync(token);
            await tx.CommitAsync(token);
            return true;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Storage removal pending: {ex.GetType().Name}");
            return false;
        }
    }

    public async Task RetryAsync(CancellationToken token)
    {
        var names = new List<string>();
        await using (var db = new NpgsqlConnection(connectionString))
        {
            await db.OpenAsync(token);
            await using var cmd = new NpgsqlCommand(
                "SELECT stored_file_name FROM file_deletions ORDER BY queued_at LIMIT 100", db);
            await using var rows = await cmd.ExecuteReaderAsync(token);
            while (await rows.ReadAsync(token)) names.Add(rows.GetString(0));
        }
        foreach (var name in names)
        {
            token.ThrowIfCancellationRequested();
            await TryRemoveAsync(name, token);
        }
    }

    public async Task RunAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        try
        {
            do
            {
                try { await RetryAsync(token); }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    Console.Error.WriteLine($"Storage queue unavailable: {ex.GetType().Name}");
                }
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
