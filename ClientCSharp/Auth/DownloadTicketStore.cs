using System.Security.Cryptography;

namespace ClientCSharp.Auth;

public sealed record DownloadTicketData(byte[] FileBytes, string FileName, string Owner, string Session, int TransferId, DateTimeOffset Until);

public sealed class DownloadTicketStore : IDisposable
{
    private readonly Dictionary<string, DownloadTicketData> tickets = new();
    private readonly Timer cleanup;
    private readonly TimeProvider clock;

    public DownloadTicketStore() : this(TimeProvider.System) { }

    internal DownloadTicketStore(TimeProvider clock)
    {
        this.clock = clock;
        cleanup = new Timer(_ => Sweep(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public string CreateTicket(byte[] fileBytes, string fileName, string owner, string session, int transferId)
    {
        lock (tickets)
        {
            Sweep();
            if (string.IsNullOrEmpty(owner) || string.IsNullOrEmpty(session) || tickets.Count >= 256 ||
                tickets.Values.Sum(x => x.FileBytes.LongLength) + fileBytes.LongLength > 128L * 1024 * 1024 ||
                tickets.Values.Count(x => x.Owner == owner) >= 10)
                throw new InvalidOperationException("Download queue full or invalid owner");
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            tickets.Add(id, new(fileBytes.ToArray(), Path.GetFileName(fileName), owner, session, transferId, clock.GetUtcNow().AddMinutes(5)));
            return id;
        }
    }

    public bool TryTakeTicket(string id, string owner, string session, out DownloadTicketData file)
    {
        lock (tickets)
        {
            Sweep();
            file = null!;
            if (!tickets.TryGetValue(id, out var item) || item.Owner != owner || item.Session != session) return false;
            tickets.Remove(id);
            file = item;
            return true;
        }
    }

    public void Discard(string owner, int transferId)
    {
        lock (tickets)
        {
            foreach (var item in tickets.Where(x => x.Value.Owner == owner && x.Value.TransferId == transferId).ToArray())
            {
                Array.Clear(item.Value.FileBytes);
                tickets.Remove(item.Key);
            }
        }
    }

    private void Sweep()
    {
        lock (tickets)
        {
            var now = clock.GetUtcNow();
            foreach (var item in tickets.Where(x => x.Value.Until <= now).ToArray())
            {
                Array.Clear(item.Value.FileBytes);
                tickets.Remove(item.Key);
            }
        }
    }

    public void Dispose()
    {
        cleanup.Dispose();
        lock (tickets)
        {
            foreach (var item in tickets.Values) Array.Clear(item.FileBytes);
            tickets.Clear();
        }
    }
}
