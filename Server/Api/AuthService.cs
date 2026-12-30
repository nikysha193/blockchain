using System.Net.Mail;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Npgsql;
using Server.Auth;
using BCryptNet = BCrypt.Net.BCrypt;

namespace Server.Api;

internal sealed class AuthService(UserRepository users, SessionStore sessions, TimeProvider clock)
{
    // Cap both the work queue per identity and the number of retained identities.
    private readonly Dictionary<string, (int Failures, DateTimeOffset Until)> failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<DateTimeOffset> recent = new();
    private readonly SemaphoreSlim[] stripes = Enumerable.Range(0, 32).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly string dummy = BCryptNet.HashPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));

    internal static string Reply(int status, string message) =>
        JsonSerializer.Serialize(new { success = status == 200, status, message });

    internal static string Field(JsonElement data, string key) =>
        data.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    internal static bool ValidPassword(string password) => password.Length >= 8 &&
        password.EnumerateRunes().Count() >= 8 && !string.IsNullOrWhiteSpace(password) &&
        !password.Contains('\0') && Encoding.UTF8.GetByteCount(password) <= 72;

    internal static bool ValidEmail(string email) => email.Length is > 2 and <= 100 &&
        !email.Any(char.IsControl) && MailAddress.TryCreate(email, out var address) &&
        address.Address == email && address.Host.Contains('.');

    public async Task<string> RegisterAsync(JsonElement data)
    {
        string username = Field(data, "username").Trim();
        string email = Field(data, "email").Trim();
        string password = Field(data, "password");
        if (username.Length is 0 or > 50 || username.Any(char.IsControl) || !ValidEmail(email) || !ValidPassword(password))
            return Reply(400, "Invalid registration details");
        try
        {
            await users.CreateAsync(username, email, BCryptNet.HashPassword(password));
            return Reply(200, "Registration successful");
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return Reply(409, "Registration unavailable for these details");
        }
    }

    public async Task<string> LoginAsync(JsonElement data, CancellationToken token = default)
    {
        string name = Field(data, "username").Trim();
        string password = Field(data, "password");
        string denied = Reply(401, "Incorrect username or password");
        if (name.Length is 0 or > 50 || name.Any(char.IsControl) || string.IsNullOrWhiteSpace(password) ||
            password.Contains('\0') || Encoding.UTF8.GetByteCount(password) > 72) return denied;
        var gate = stripes[StringComparer.OrdinalIgnoreCase.GetHashCode(name) & 31];
        await gate.WaitAsync(token);
        try
        {
            lock (failures)
            {
                var now = clock.GetUtcNow();
                // Blazor is the only network peer. Bound attempts across different names too.
                while (recent.TryPeek(out var time) && time <= now.AddMinutes(-1)) recent.Dequeue();
                if (recent.Count >= 120) return Reply(429, "Please try again later");
                recent.Enqueue(now);
                foreach (var expired in failures.Where(x => x.Value.Until <= now).Select(x => x.Key).ToArray())
                    failures.Remove(expired);
                if (failures.TryGetValue(name, out var record) ? record.Failures >= 5 : failures.Count >= 4096)
                    return Reply(429, "Please try again later");
            }

            var user = await users.ByNameAsync(name);
            if (!BCryptNet.Verify(password, user?.Hash ?? dummy) || user == null)
            {
                lock (failures)
                {
                    failures.TryGetValue(name, out var record);
                    failures[name] = (record.Failures + 1, clock.GetUtcNow().AddMinutes(5));
                }
                return denied;
            }
            lock (failures) failures.Remove(name);
            token.ThrowIfCancellationRequested();
            bool remember = data.TryGetProperty("rememberMe", out var flag) && flag.ValueKind == JsonValueKind.True;
            await using var connection = await users.OpenAsync();
            var issued = await sessions.IssueAsync(connection, user.Id, user.Hash, remember);
            if (!issued.HasValue) return denied;
            return JsonSerializer.Serialize(new
            {
                success = true, status = 200, message = "Login successful", username = user.Name,
                sessionToken = issued.Value.Token, expires = issued.Value.Expires, userId = user.Id
            });
        }
        finally { gate.Release(); }
    }
}
