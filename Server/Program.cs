using Microsoft.Extensions.Hosting;
using Server.Network;

// var 
var builder =
    Host.CreateApplicationBuilder(args);

// Берём строку подключения к PostgreSQL
// из appsettings.json.
string connectionString =
    builder.Configuration
        .GetConnectionString("PostgreSQL")
    ?? throw new InvalidOperationException(
        "PostgreSQL connection string not found."
    );

// Создаём наш собственный TCP Server.
var tcpServer =
    new ServerSocket(connectionString);

// Запускаем TCP Server.
// Он постоянно ждёт подключения Client.
using var shutdown = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};
await tcpServer.StartAsync(shutdown.Token);
