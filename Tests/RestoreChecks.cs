using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using ClientCSharp.Security;
using Npgsql;
using Server.Api;
using Server.Auth;
using Server.Security;

internal static class RestoreChecks
{
    internal static async Task CheckInitialization(string connectionString, bool populated)
    {
        var temp = Directory.CreateTempSubdirectory("sd-init-");
        string path = Path.Combine(temp.FullName, "server-master.key");
        Task Initialize() => ServerKeyProtector.InitializeAsync(connectionString, temp.FullName, path);
        try
        {
            if (!populated)
            {
                using (File.Create(Path.Combine(temp.FullName, "existing.enc"))) { }
                try { await Initialize(); throw new Exception("Initialized over existing storage"); }
                catch (InvalidOperationException) when (!File.Exists(path)) { }
                File.Delete(Path.Combine(temp.FullName, "existing.enc"));
                await Initialize();
                var key = await File.ReadAllBytesAsync(path);
                try { await Initialize(); throw new Exception("Overwrote key"); }
                catch (IOException) { }
                if (key.Length != 32 || !key.SequenceEqual(await File.ReadAllBytesAsync(path)))
                    throw new Exception("Temporary key mismatch");
                CryptographicOperations.ZeroMemory(key);
                Console.WriteLine("PASS new key only for empty storage and no replacement");
            }
            else
            {
                try { await Initialize(); throw new Exception("Initialized over existing database"); }
                catch (InvalidOperationException) when (!File.Exists(path)) { }
                Console.WriteLine("PASS no new key over existing transfers");
            }
        }
        finally { temp.Delete(true); }
    }

    // Only the short-lived, freshly initialized cluster created by Tests/Run.ps1.
    internal static async Task Run(NpgsqlConnectionStringBuilder settings, string migrations,
        DirectoryInfo documents, byte[] key, string sessionToken, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("sd-restore-");
        var bin = Environment.GetEnvironmentVariable("SD_TEST_PG_BIN") ?? throw new Exception("PostgreSQL tools missing");
        async Task Tool(string name, params string[] args)
        {
            var start = new ProcessStartInfo(Path.Combine(bin, name + ".exe"))
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
            };
            foreach (string arg in new[] { "-h", "127.0.0.1", "-p", settings.Port.ToString(), "-U", "sdtest", "-w" }.Concat(args))
                start.ArgumentList.Add(arg);
            start.Environment["PGPASSWORD"] = settings.Password;
            using var child = Process.Start(start)!;
            var errors = child.StandardError.ReadToEndAsync(token);
            try { await child.WaitForExitAsync(token); }
            finally { if (!child.HasExited) child.Kill(true); }
            await errors;
            if (child.ExitCode != 0) throw new Exception(name + " failed");
        }

        async Task<string> Restore(string file, string db)
        {
            await Tool("createdb", db);
            await Tool("pg_restore", "-x", "-O", "--exit-on-error", "-d", db, file);
            var target = new NpgsqlConnectionStringBuilder(settings.ConnectionString) { Database = db };
            await using var connection = new NpgsqlConnection(target.ConnectionString);
            await connection.OpenAsync(token);
            foreach (string path in Directory.GetFiles(migrations, "*.sql").Order())
            {
                await using var migration = new NpgsqlCommand(await File.ReadAllTextAsync(path, token), connection);
                await migration.ExecuteNonQueryAsync(token);
            }
            var history = await BlockchainService.HistoryAsync(target.ConnectionString, 0);
            if (!JsonSerializer.Deserialize<JsonElement>(history).GetProperty("chainValid").GetBoolean())
                throw new Exception("Invalid restored chain");
            return target.ConnectionString;
        }

        try
        {
            string file = Path.Combine(root.FullName, "fixture.backup");
            await Tool("pg_dump", "-Fc", "-f", file, "postgres");
            foreach (var encrypted in documents.GetFiles("*.enc"))
                encrypted.CopyTo(Path.Combine(root.FullName, encrypted.Name));
            string restored = await Restore(file, "synthetic_restore");
            var sessions = new SessionStore(restored);
            if (await sessions.FindAsync(sessionToken) == null) throw new Exception("Session lost after restore");
            await using var copy = new NpgsqlConnection(restored);
            await copy.OpenAsync(token);
            await using var query = new NpgsqlCommand("""
                SELECT stored_file_name,encrypted_aes_key,aes_nonce,aes_tag,document_hash
                FROM document_transfers
                """, copy);
            await using var reader = await query.ExecuteReaderAsync(token);
            var protector = new ServerKeyProtector(key.ToArray());
            int verified = 0;
            while (await reader.ReadAsync(token))
            {
                string path = new DocumentStorage(restored, root.FullName).PathFor(reader.GetString(0));
                var ciphertext = await File.ReadAllBytesAsync(path, token);
                byte[] plain = DocumentCrypto.Decrypt(ciphertext, protector.UnprotectKey(reader.GetString(1)),
                    reader.GetString(2), reader.GetString(3));
                if (Convert.ToHexString(SHA256.HashData(plain)) != reader.GetString(4)) throw new Exception("Restored content mismatch");
                CryptographicOperations.ZeroMemory(plain);
                verified++;
            }
            if (verified == 0 || verified != documents.GetFiles("*.enc").Length)
                throw new Exception("Storage count mismatch");
            Console.WriteLine("PASS isolated pg_dump, pg_restore, migration rerun, durable session, chain and AES-GCM files");

            string? backup = Environment.GetEnvironmentVariable("SD_TEST_ARCHIVE");
            if (string.IsNullOrEmpty(backup)) return;
            string legacy = await Restore(backup, "legacy_restore");
            var folder = new DirectoryInfo(Path.ChangeExtension(backup, null));
            var entries = folder.GetFiles("*.enc", SearchOption.AllDirectories).ToDictionary(f => f.Name, f => f.Length);
            var master = folder.GetFiles("server-master.key", SearchOption.AllDirectories);
            if (master.Length != 1 || master[0].Length != 32) throw new Exception("Missing backup key or wrong key size");
            await using var original = new NpgsqlConnection(legacy);
            await original.OpenAsync(token);
            await using var sizes = new NpgsqlCommand("SELECT stored_file_name,file_size FROM document_transfers", original);
            await using var records = await sizes.ExecuteReaderAsync(token);
            while (await records.ReadAsync(token))
            {
                var stored = records.GetString(0);
                _ = new DocumentStorage(legacy, folder.FullName).PathFor(stored);
                if (!entries.Remove(stored, out var length) || length != records.GetInt64(1))
                    throw new Exception("Backup metadata mismatch");
            }
            if (entries.Count != 0) throw new Exception("Unmatched backup files");
            Console.WriteLine("PASS earlier DB backup restored and upgraded, chain valid, names and sizes match, key size only");
        }
        finally { root.Delete(true); }
    }
}
