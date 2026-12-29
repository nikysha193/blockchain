using System.Security.Cryptography;

namespace ClientCSharp.Auth;

public sealed class LoginTicketStore
{
    private readonly Dictionary<string, (LoginTicket Ticket, DateTimeOffset Until)> tickets = new();

    public string CreateTicket(string username, bool rememberMe, string language, bool darkTheme,
        string sessionToken, DateTimeOffset expires, int userId)
    {
        lock (tickets)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var key in tickets.Where(t => t.Value.Until <= now).Select(t => t.Key).ToArray())
                tickets.Remove(key);
            if (tickets.Count >= 1024) throw new InvalidOperationException("Login queue full");
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            tickets.Add(id, (new(username, rememberMe, language, darkTheme, sessionToken, expires, userId), now.AddMinutes(1)));
            return id;
        }
    }

    public bool TryUseTicket(string ticket, out LoginTicket result)
    {
        lock (tickets)
        {
            result = null!;
            if (!tickets.Remove(ticket, out var item) || item.Until <= DateTimeOffset.UtcNow ||
                item.Ticket.Expires <= DateTimeOffset.UtcNow) return false;
            result = item.Ticket;
            return true;
        }
    }
}

public sealed record LoginTicket(string Username, bool RememberMe, string Language, bool DarkTheme,
    string SessionToken, DateTimeOffset Expires, int UserId);
