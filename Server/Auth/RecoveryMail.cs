using System.Net;
using System.Net.Mail;

namespace Server.Auth;

internal static class RecoveryMail
{
    public static Task DeliverAsync(string email, string code) =>
        SendAsync(email, $"Your recovery code is {code}. It expires in 10 minutes.", null);

    internal static Task TestPickupAsync(string directory) =>
        SendAsync("mailbox@example.invalid", "Secure Documents local delivery test.", directory);

    internal static Task TestSmtpAsync(string address) =>
        SendAsync(address, "Secure Documents mail delivery test. No action is required.", null);

    private static async Task SendAsync(string email, string body, string? pickup)
    {
        string? host = Environment.GetEnvironmentVariable("SD_SMTP_HOST");
        string? from = Environment.GetEnvironmentVariable("SD_SMTP_FROM");
        bool local = pickup != null || Environment.GetEnvironmentVariable("SD_DEV_MAIL") == "1";
        if (!local && (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from)))
            throw new InvalidOperationException("No recovery transport configured");

        using var client = new SmtpClient();
        if (local)
        {
            var directory = Directory.CreateDirectory(pickup ?? Path.Combine(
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
            "Secure Documents", body);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await client.SendMailAsync(mail, timeout.Token);
    }
}
