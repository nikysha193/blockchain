using System.Text.Json;
using Server.Auth;
using Server.Security;

namespace Server.Api;

public class ApiHandler
{
    private readonly string connectionString;

    // Хранилище активных Session Token.
    internal readonly SessionStore sessionStore;

    internal readonly DocumentRepository Documents;
    private readonly UserRepository users;


    private readonly AuthService auth;
    internal readonly PasswordResetService recovery;

    public ApiHandler(string connectionString, ServerKeyProtector? protector = null)
    {
        this.connectionString = connectionString;
        sessionStore = new SessionStore(connectionString);
        users = new UserRepository(connectionString);
        auth = new AuthService(users, sessionStore, TimeProvider.System);
        recovery = new PasswordResetService(users, TimeProvider.System) { Deliver = RecoveryMail.DeliverAsync };
        Documents = new DocumentRepository(connectionString, sessionStore, protector ?? new ServerKeyProtector());
    }

    public async Task<string> HandleAsync(
        string action,
        JsonElement data
    )
    {
        if (action is "session" or "logout")
        {
            string token = data.GetProperty("sessionToken").GetString() ?? "";
            if (action == "logout")
            {
                await sessionStore.RevokeAsync(token);
                return """{"success":true,"status":200}""";
            }
            var session = await sessionStore.FindAsync(token);
            return session == null ? """{"success":false,"status":401}""" :
                JsonSerializer.Serialize(new { success = true, status = 200, userId = session.UserId });
        }

        if (action == "login") return await auth.LoginAsync(data);
        if (action == "register") return await auth.RegisterAsync(data);
        if (action is "forgot_password_request" or "forgot_password_verify" or "forgot_password_reset")
            return await recovery.HandleAsync(action, data);

        if (action is not ("get_users" or "get_inbox" or "get_sent" or "get_history" or "mark_verified"))
            return AuthService.Reply(400, "Unknown action");
        string credential = AuthService.Field(data, "sessionToken");
        var current = await sessionStore.FindAsync(credential);
        if (current == null) return AuthService.Reply(401, "Invalid or expired session");
        return action switch
        {
            "get_users" => await users.RecipientsAsync(current.UserId),
            "get_inbox" => await Documents.ListAsync(current.UserId, true),
            "get_sent" => await Documents.ListAsync(current.UserId, false),
            "get_history" => await BlockchainService.HistoryAsync(connectionString, current.UserId),
            "mark_verified" => await Documents.VerifyAsync(credential, data.GetProperty("transferId").GetInt32(), current.UserId),
            _ => AuthService.Reply(400, "Unknown action")
        };
    }
}
