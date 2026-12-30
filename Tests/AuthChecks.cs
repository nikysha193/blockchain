using System.Text.Json;
using Server.Api;
using Server.Auth;

internal sealed class TestClock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}

internal static class AuthChecks
{
    internal static async Task Run(string connectionString, string password)
    {
        var clock = new TestClock();
        var users = new UserRepository(connectionString);
        var auth = new AuthService(users, new SessionStore(connectionString), clock);
        var reset = new PasswordResetService(users, clock);
        string? code = null;
        int deliveries = 0;
        reset.Deliver = (_, value) => { code = value; deliveries++; return Task.CompletedTask; };
        const string email = "case@example.invalid";
        const string username = "TestCase";
        static int Status(string json) => JsonSerializer.Deserialize<JsonElement>(json).GetProperty("status").GetInt32();
        static void Expect(bool ok, string step)
        {
            if (!ok) throw new Exception("Auth failure: " + step);
            Console.WriteLine("PASS " + step);
        }
        Task<string> Register(string name, string secret) =>
            auth.RegisterAsync(JsonSerializer.SerializeToElement(new { username = name, email, password = secret }));
        Task<string> Login(string secret) =>
            auth.LoginAsync(JsonSerializer.SerializeToElement(new { username, password = secret }));
        Task<string> Recovery(string action, string? entered = null, string? newPassword = null) =>
            reset.HandleAsync("forgot_password_" + action, JsonSerializer.SerializeToElement(new { email, code = entered, newPassword }));
        var pickup = Directory.CreateTempSubdirectory("sd-mail-");
        try
        {
            await RecoveryMail.TestPickupAsync(pickup.FullName);
            string message = await File.ReadAllTextAsync(pickup.GetFiles("*.eml").Single().FullName);
            Expect(message.Contains("mailbox@example.invalid") && message.Contains("Secure Documents"),
                "local mail transport (no external delivery)");
        }
        finally { pickup.Delete(true); }
        Expect(Status(await Register(username, "short")) == 400 &&
            Status(await Register(username, new string('א', 37))) == 400, "registration boundaries");
        Expect(Status(await Register(username, password)) == 200 &&
            Status(await Register(username.ToLowerInvariant(), password)) == 409, "duplicate identity");
        var failures = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Login(Guid.NewGuid().ToString())));
        Expect(failures.Count(x => Status(x) == 401) == 5 && Status(await Login(password)) == 429, "login lockout");
        clock.Now = clock.Now.AddMinutes(6);
        Expect(Status(await Login(password)) == 200, "lockout expiration");
        var unknown = await reset.HandleAsync("forgot_password_request",
            JsonSerializer.SerializeToElement(new { email = "absent@example.invalid" }));
        Expect(unknown == await Recovery("request"), "neutral reset response");
        await Recovery("request");
        await Recovery("request");
        Expect(deliveries == 1, "reset issuance cooldown");
        string wrong = code == "000000" ? "000001" : "000000";
        await Recovery("verify", wrong);
        await Recovery("reset", wrong, password);
        await Recovery("verify", wrong);
        Expect(Status(await Recovery("verify", code)) == 400, "three shared attempts");
        clock.Now = clock.Now.AddMinutes(2);
        await Recovery("request");
        clock.Now = clock.Now.AddMinutes(11);
        Expect(Status(await Recovery("verify", code)) == 400, "reset expiry");
        await Recovery("request");
        string next = Guid.NewGuid().ToString("N");
        Expect(Status(await Recovery("verify", code)) == 200 &&
            Status(await Recovery("reset", code, next)) == 200 &&
            Status(await Recovery("reset", code, password)) == 400 &&
            Status(await Login(password)) == 401 && Status(await Login(next)) == 200, "single reset and new password");
        var sessions = new SessionStore(connectionString);
        var ordinary = JsonSerializer.Deserialize<JsonElement>(await Login(next));
        var duration = ordinary.GetProperty("expires").GetDateTime() - DateTime.UtcNow;
        Expect(duration.TotalMinutes is > 29 and <= 30, "ordinary login expires after 30 minutes");
        string first = ordinary.GetProperty("sessionToken").GetString()!;
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => auth.LoginAsync(
            JsonSerializer.SerializeToElement(new { username, password = next, rememberMe = true }))));
        string[] issued = concurrent.Select(json => JsonSerializer.Deserialize<JsonElement>(json))
            .Where(x => (x.GetProperty("expires").GetDateTime() - DateTime.UtcNow).TotalMinutes is > 10079 and <= 10080)
            .Select(x => x.GetProperty("sessionToken").GetString()!).ToArray();
        var valid = await Task.WhenAll(issued.Select(sessions.FindAsync));
        Expect(issued.Length == 3 && valid.Count(x => x != null) == 1 && await sessions.FindAsync(first) == null,
            "one active seven-day login after concurrent reauthentication");
        var active = issued[Array.FindIndex(valid, x => x != null)];
        await using var db = await users.OpenAsync();
        await using var expire = new Npgsql.NpgsqlCommand("""
            UPDATE user_sessions SET expires_at = clock_timestamp() - interval '1 second'
            WHERE user_id = (SELECT id FROM users WHERE username = @name)
            """, db);
        expire.Parameters.AddWithValue("name", username);
        Expect(await expire.ExecuteNonQueryAsync() == 1 && await sessions.FindAsync(active) == null,
            "expired session rejected by PostgreSQL");
        await Task.WhenAll(sessions.RevokeAsync(active), sessions.RevokeAsync(active), sessions.FindAsync(active));
        Expect(await sessions.FindAsync(active) == null, "concurrent lookup and revocation");
        reset.Deliver = (_, value) => { code = value; throw new IOException("synthetic delivery failure"); };
        clock.Now = clock.Now.AddMinutes(2);
        Expect(await Recovery("request") == unknown && Status(await Recovery("verify", code)) == 400,
            "mail failure neutral, undelivered code revoked");
    }
}
