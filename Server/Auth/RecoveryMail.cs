using System.Net;
using System.Net.Mail;

namespace Server.Auth;

internal static class RecoveryMail
{
    public static async Task DeliverAsync(string email, string code)
    {
        string? host = Environment.GetEnvironmentVariable("SD_SMTP_HOST");
        string? from = Environment.GetEnvironmentVariable("SD_SMTP_FROM");
        bool local = Environment.GetEnvironmentVariable("SD_DEV_MAIL") == "1";
        if (!local && (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)))
            throw new InvalidOperationException("No recovery transport configured");

        using var client = new SmtpClient();
        if (local)
        {
            var directory = Directory.CreateDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SecureDocuments", "TestMail"));
            client.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
            client.PickupDirectoryLocation = directory.FullName;
        }
        else
        {
            client.Host = host!;
            client.Port = int.Parse(Environment.GetEnvironmentVariable("SD_SMTP_PORT") ?? "587");
            client.EnableSsl = true;
            string? user = Environment.GetEnvironmentVariable("SD_SMTP_USER");
            if (!string.IsNullOrWhiteSpace(user))
                client.Credentials = new NetworkCredential(user, Environment.GetEnvironmentVariable("SD_SMTP_PASSWORD"));
        }
        using var mail = new MailMessage(local ? "test@example.invalid" : from!, email,
            "Secure Documents", $"Your recovery code is {code}. It expires in 10 minutes.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await client.SendMailAsync(mail, timeout.Token);
    }
}
