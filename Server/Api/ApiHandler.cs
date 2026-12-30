using System.Text.Json;
using Server.Auth;
using Server.Security;

namespace Server.Api;

public class ApiHandler
{
    private readonly string connectionString;

    // Хранилище активных Session Token.
    internal readonly SessionStore sessionStore;

    internal readonly DocumentStorage Storage;
    internal readonly DocumentRepository Documents;
    private readonly UserRepository users;


    private readonly AuthService auth;
    private readonly AccountService account;
    internal readonly PasswordResetService recovery;

    public ApiHandler(string connectionString, ServerKeyProtector protector, string directory)
    {
        this.connectionString = connectionString;
        sessionStore = new SessionStore(connectionString);
        users = new UserRepository(connectionString);
        account = new AccountService(users, sessionStore);
        auth = new AuthService(users, sessionStore, TimeProvider.System);
        recovery = new PasswordResetService(users, TimeProvider.System) { Deliver = RecoveryMail.DeliverAsync };
        Storage = new DocumentStorage(connectionString, directory);
        Documents = new DocumentRepository(connectionString, sessionStore, protector, Storage);
    }

    public async Task<string> HandleAsync(
        string action,
        JsonElement data, CancellationToken cancellation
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
                JsonSerializer.Serialize(new { success = true, status = 200, userId = session.UserId, language = session.Language, dark = session.Dark });
        }

        if (action == "login") return await auth.LoginAsync(data, cancellation);
        if (action == "register") return await auth.RegisterAsync(data);
        if (action is "forgot_password_request" or "forgot_password_verify" or "forgot_password_reset")
            return await recovery.HandleAsync(action, data, cancellation);

        if (action is not ("get_users" or "get_inbox" or "get_sent" or "get_history" or "mark_verified" or "delete_document" or "get_account" or "save_settings" or "change_password"))
            return AuthService.Reply(400, "Unknown action");
        string credential = AuthService.Field(data, "sessionToken");
        var current = await sessionStore.FindAsync(credential);
        if (current == null) return AuthService.Reply(401, "Invalid or expired session");
        return action switch
        {
            "get_account" or "save_settings" or "change_password" => await account.HandleAsync(action, data, credential, current),
            "get_users" => await users.RecipientsAsync(current.UserId),
            "get_inbox" => await Documents.ListAsync(current.UserId, true),
            "get_sent" => await Documents.ListAsync(current.UserId, false),
            "get_history" => await BlockchainService.HistoryAsync(connectionString, current.UserId),
            "delete_document" => await Documents.DeleteAsync(credential, data.GetProperty("transferId").GetInt32(), current.UserId, cancellation),
            "mark_verified" => await Documents.VerifyAsync(credential, data.GetProperty("transferId").GetInt32(), current.UserId, cancellation),
            _ => AuthService.Reply(400, "Unknown action")
        };
    }
}
