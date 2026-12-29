extern alias server;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Transport = server::SecureDocuments.Network.Transport;

internal static class TlsChecks
{
    public static X509Certificate2 Certificate(string host = "localhost", bool expired = false)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + host, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(host);
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new Oid(Transport.ServerAuth) }, true));
        using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2),
            DateTimeOffset.UtcNow.AddDays(expired ? -1 : 1));
        return X509CertificateLoader.LoadPkcs12(cert.Export(X509ContentType.Pfx), null);
    }

    public static Task<SslStream> Connect(TcpClient tcp, CancellationToken token) =>
        Transport.ClientAsync(tcp.GetStream(), Transport.Pin(), token);

    public static async Task Run(int port, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        token = timeout.Token;
        using (var plain = new TcpClient())
        {
            await plain.ConnectAsync(IPAddress.Loopback, port, token);
            await plain.GetStream().WriteAsync(new byte[] { 0, 0, 0, 2, 123, 125 }, token);
            try
            {
                if (await plain.GetStream().ReadAsync(new byte[8], token) != 0)
                    throw new Exception("Plaintext accepted");
            }
            catch (IOException) { }
        }
        foreach (string name in new[] { "pin", "hostname", "expiry", "encrypted" })
        {
            using var cert = Certificate(name == "hostname" ? "other.invalid" : "localhost", name == "expiry");
            string pin = name == "pin" ? Transport.Pin() : cert.GetCertHashString(HashAlgorithmName.SHA256);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            using var client = new TcpClient();
            await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, token);
            using var peer = await listener.AcceptTcpClientAsync(token);
            Task<SslStream> accept = Transport.ServerAsync(peer.GetStream(), cert, token);
            using var recording = new RecordingStream(client.Client);
            try
            {
                using var tls = await Transport.ClientAsync(recording, pin, token);
                using var remote = await accept;
                if (name != "encrypted") throw new Exception("Bad " + name + " accepted");
                byte[] marker = Encoding.UTF8.GetBytes("synthetic-message-for-tls-test");
                await tls.WriteAsync(marker, token);
                byte[] bytes = new byte[marker.Length];
                await remote.ReadExactlyAsync(bytes, token);
                if (!bytes.SequenceEqual(marker) || recording.Bytes.Length < marker.Length ||
                    recording.Bytes.ToArray().AsSpan().IndexOf(marker) >= 0) throw new Exception("TLS capture failed");
            }
            catch (AuthenticationException) when (name != "encrypted")
            {
                client.Dispose();
                try { using var ignored = await accept; }
                catch (Exception ex) when (ex is AuthenticationException or IOException) { }
            }
            Console.WriteLine("PASS TLS " + name);
        }
    }

    private sealed class RecordingStream(Socket socket) : NetworkStream(socket)
    {
        public readonly MemoryStream Bytes = new();
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken token = default)
        {
            Bytes.Write(data.Span);
            return base.WriteAsync(data, token);
        }
    }
}
