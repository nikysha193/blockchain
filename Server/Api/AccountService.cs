using System.Text.Json;
using Server.Auth;
using static Server.Api.AuthService;

namespace Server.Api;

internal sealed class AccountService(UserRepository users, SessionStore sessions)
{
    internal async Task<string> HandleAsync(string action, JsonElement data, string token, UserSession session)
    {
        if (action == "save_settings")
        {
            string language = Field(data, "language");
            if (language is not ("en" or "ru" or "he") ||
                !data.TryGetProperty("dark", out var dark) || dark.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return Reply(400, "Invalid settings");
            return await users.UpdateSettingsAsync(session.UserId, token, language, dark.GetBoolean())
                ? Reply(200, "Settings saved") : Reply(401, "Session expired");
        }

        var user = await users.ByIdAsync(session.UserId);
        if (user == null) return Reply(401, "Session expired");
        if (action == "get_account")
            return JsonSerializer.Serialize(new { success = true, status = 200, username = user.Name, email = user.Email });

        string password = Field(data, "password");
        string replacement = Field(data, "newPassword");
        if (!ValidPassword(replacement) || string.IsNullOrWhiteSpace(password) ||
            System.Text.Encoding.UTF8.GetByteCount(password) > 72 || password == replacement)
            return Reply(400, "Invalid password");
        if (!BCrypt.Net.BCrypt.Verify(password, user.Hash)) return Reply(403, "Invalid password");
        string newHash = BCrypt.Net.BCrypt.HashPassword(replacement);
        if (await sessions.FindAsync(token) == null ||
            !await users.ReplacePasswordAsync(user.Id, user.Hash, newHash, token))
            return Reply(401, "Session expired");
        return Reply(200, "Sign in again");
    }
}
