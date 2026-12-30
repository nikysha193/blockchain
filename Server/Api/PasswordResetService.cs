using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static Server.Api.AuthService;

namespace Server.Api;

internal sealed class PasswordResetService(UserRepository users, TimeProvider clock)
{
    private sealed record Challenge(int Id, string OriginalHash, byte[] Digest, DateTimeOffset Expires, int Attempts);
    private readonly Dictionary<string, Challenge> pending = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> cooldown = new(StringComparer.OrdinalIgnoreCase);
    private readonly byte[] key = RandomNumberGenerator.GetBytes(32);
    private readonly SemaphoreSlim gate = new(1, 1);
    internal Func<string, string, Task>? Deliver { get; set; }

    private byte[] Digest(string code) => HMACSHA256.HashData(key, Encoding.ASCII.GetBytes(code));

    public async Task<string> HandleAsync(string action, JsonElement data, CancellationToken cancellation = default)
    {
        string email = Field(data, "email").Trim();
        string invalid = Reply(400, "Invalid or expired code");
        if (!ValidEmail(email)) return invalid;
        await gate.WaitAsync(cancellation);
        try
        {
            var now = clock.GetUtcNow();
            foreach (var name in cooldown.Where(p => p.Value <= now).Select(p => p.Key).ToArray()) cooldown.Remove(name);
            foreach (var name in pending.Where(p => p.Value.Expires <= now).Select(p => p.Key).ToArray()) pending.Remove(name);
            if (action == "forgot_password_request")
            {
                string accepted = Reply(200, "If eligible, a code will be sent");
                if (cooldown.ContainsKey(email) || cooldown.Count >= 256 || pending.Count >= 1024) return accepted;
                cooldown[email] = now.AddMinutes(1);
                var user = await users.ByEmailAsync(email);
                if (user == null || Deliver == null) return accepted;
                string code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                pending[email] = new(user.Id, user.Hash, Digest(code), now.AddMinutes(10), 3);
                try { await Deliver(user.Email, code); }
                catch (Exception ex)
                {
                    pending.Remove(email);
                    Console.Error.WriteLine($"Recovery delivery failed: {ex.GetType().Name}");
                }
                return accepted;
            }

            if (!pending.TryGetValue(email, out var challenge)) return invalid;
            string entered = Field(data, "code");
            if (entered.Length != 6 || !entered.All(char.IsAsciiDigit) ||
                !CryptographicOperations.FixedTimeEquals(challenge.Digest, Digest(entered)))
            {
                if (challenge.Attempts <= 1) pending.Remove(email);
                else pending[email] = challenge with { Attempts = challenge.Attempts - 1 };
                return invalid;
            }
            if (action == "forgot_password_verify") return Reply(200, "Code valid");
            string password = Field(data, "newPassword");
            if (!ValidPassword(password)) return Reply(400, "Invalid new password");
            pending.Remove(email);
            string hash = BCrypt.Net.BCrypt.HashPassword(password);
            if (clock.GetUtcNow() >= challenge.Expires ||
                !await users.ReplacePasswordAsync(challenge.Id, challenge.OriginalHash, hash)) return invalid;
            return Reply(200, "Password reset");
        }
        finally { gate.Release(); }
    }
}
