using System.Collections.Concurrent;

namespace ClientCSharp.Auth;

public class DownloadTicketStore
{
    private static readonly TimeSpan TicketLifetime =
        TimeSpan.FromMinutes(5);


    private readonly ConcurrentDictionary<
        string,
        DownloadTicketData
    > tickets =
        new();


    // ==========================================
    // CREATE DOWNLOAD TICKET
    // ==========================================

    private readonly object creationLock = new();

    public string CreateTicket(byte[] fileBytes, string fileName)
    {
        lock (creationLock)
        {
            CleanupExpiredTickets();
            if (tickets.Count >= 256 || tickets.Values.Sum(x => x.FileBytes.LongLength) + fileBytes.LongLength > 128L * 1024 * 1024)
                throw new InvalidOperationException("Download queue full");
            return StoreCopy(fileBytes, fileName);
        }
    }

    private string StoreCopy(
        byte[] fileBytes,
        string fileName
    )
    {



        // Создаём случайный уникальный Ticket.
        string token =
            Guid.NewGuid()
                .ToString("N");


        // Не разрешаем использовать
        // путь внутри имени файла.
        string safeFileName =
            Path.GetFileName(
                fileName
            );


        if (string.IsNullOrWhiteSpace(
                safeFileName
            ))
        {
            safeFileName =
                "document.bin";
        }


        // Создаём отдельную копию
        // расшифрованного файла.
        byte[] storedBytes =
            fileBytes.ToArray();


        // Сохраняем:
        //
        // Ticket -> File.
        tickets[token] =
            new DownloadTicketData
            {
                FileBytes =
                    storedBytes,

                FileName =
                    safeFileName,

                ContentType =
                    "application/octet-stream",

                ExpiresAt =
                    DateTimeOffset.UtcNow
                        .Add(
                            TicketLifetime
                        )
            };


        return token;
    }


    // ==========================================
    // USE DOWNLOAD TICKET
    // ==========================================

    public bool TryTakeTicket(
        string token,
        out DownloadTicketData ticket
    )
    {
        ticket =
            new DownloadTicketData();


        if (string.IsNullOrWhiteSpace(
                token
            ))
        {
            return false;
        }


        // TryRemove:
        //
        // одновременно находим Ticket
        // и удаляем его.
        //
        // Поэтому Ticket одноразовый.
        if (!tickets.TryRemove(
                token,
                out DownloadTicketData? savedTicket
            ))
        {
            return false;
        }


        // Проверяем 5 минут.
        if (DateTimeOffset.UtcNow >
            savedTicket.ExpiresAt)
        {
            Array.Clear(
                savedTicket.FileBytes,
                0,
                savedTicket.FileBytes.Length
            );


            return false;
        }


        ticket =
            savedTicket;


        return true;
    }


    // ==========================================
    // DELETE EXPIRED TICKETS
    // ==========================================

    private void CleanupExpiredTickets()
    {
        DateTimeOffset now =
            DateTimeOffset.UtcNow;


        foreach (var item in tickets)
        {
            if (now <=
                item.Value.ExpiresAt)
            {
                continue;
            }


            if (tickets.TryRemove(
                    item.Key,
                    out DownloadTicketData? expiredTicket
                ))
            {
                Array.Clear(
                    expiredTicket.FileBytes,
                    0,
                    expiredTicket.FileBytes.Length
                );
            }
        }
    }
}


// ==========================================
// DOWNLOAD DATA
// ==========================================

public class DownloadTicketData
{
    public byte[] FileBytes { get; set; } =
        Array.Empty<byte>();


    public string FileName { get; set; } =
        "";


    public string ContentType { get; set; } =
        "application/octet-stream";


    public DateTimeOffset ExpiresAt { get; set; }
}
