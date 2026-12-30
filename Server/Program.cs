using Server.Api;
using Server.Auth;
using Server.Network;
using Server.Security;

if (args is ["--test-mail"])
{
    string address = Console.ReadLine()?.Trim() ?? "";
    if (!AuthService.ValidEmail(address) || Environment.GetEnvironmentVariable("SD_DEV_MAIL") == "1")
        throw new InvalidOperationException("Use one valid test mailbox and disable pickup mode.");
    try
    {
        await RecoveryMail.TestSmtpAsync(address);
        Console.WriteLine("SMTP accepted the test message.");
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"Mail delivery failed: {error.GetType().Name}");
        Environment.ExitCode = 1;
    }
    return;
}

var builder = Host.CreateApplicationBuilder(args);
string connectionString = builder.Configuration.GetConnectionString("PostgreSQL")
    ?? throw new InvalidOperationException("PostgreSQL configuration missing. See README.md.");

if (args is ["--init-key"])
{
    await ServerKeyProtector.InitializeAsync(connectionString, ServerSocket.GetDocumentsDirectory(), ServerKeyProtector.KeyPath);
    Console.WriteLine("New master key initialized. Keep a secure backup.");
    return;
}

if (!File.Exists(ServerKeyProtector.KeyPath))
    throw new InvalidOperationException("Missing master key. Restore the original key. For a new installation only, see --init-key in README.md.");

var server = new ServerSocket(connectionString);
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};
await server.StartAsync(shutdown.Token);
