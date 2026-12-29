using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace SecureDocuments.Network;

internal static class Transport
{
    public const string Host = "localhost";
    public const string ServerAuth = "1.3.6.1.5.5.7.3.1";
    private const SslProtocols Versions = SslProtocols.Tls12 | SslProtocols.Tls13;

    public static string Pin()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SecureDocuments", "tls.sha256");
        var pin = Environment.GetEnvironmentVariable("SD_TLS_PIN") ?? (File.Exists(path) ? File.ReadAllText(path).Trim() : "");
        if (pin.Length != 64 || !pin.All(Uri.IsHexDigit))
            throw new InvalidOperationException("TLS certificate pin missing or invalid. See README.md.");
        return pin;
    }

    public static X509Certificate2 LoadServerCertificate()
    {
        string pin = Pin();
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly);
        foreach (var cert in store.Certificates)
        {
            if (cert.HasPrivateKey && Matches(cert, pin)) return cert;
            cert.Dispose();
        }
        throw new InvalidOperationException("No valid pinned localhost certificate with a private key. See README.md.");
    }

    private static bool Matches(X509Certificate2 cert, string pin)
    {
        var now = DateTime.UtcNow;
        return cert.NotBefore.ToUniversalTime() <= now && now <= cert.NotAfter.ToUniversalTime()
            && cert.MatchesHostname(Host, allowWildcards: false, allowCommonName: false)
            && cert.Extensions.OfType<X509EnhancedKeyUsageExtension>()
                .Any(extension => extension.EnhancedKeyUsages[ServerAuth] != null)
            && CryptographicOperations.FixedTimeEquals(cert.GetCertHash(HashAlgorithmName.SHA256),
                Convert.FromHexString(pin));
    }

    public static async Task<SslStream> ClientAsync(Stream stream, string pin, CancellationToken token)
    {
        // The exact self-signed leaf is the trust anchor. No platform CA can substitute another leaf.
        var tls = new SslStream(stream, false, (_, certificate, chain, errors) =>
            certificate is X509Certificate2 leaf && Matches(leaf, pin) &&
            (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
            chain != null && chain.ChainStatus.All(s => s.Status is X509ChainStatusFlags.UntrustedRoot or X509ChainStatusFlags.NoError));
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = Host, EnabledSslProtocols = Versions, AllowRenegotiation = false, AllowTlsResume = false
            }, timeout.Token);
            return tls;
        }
        catch { tls.Dispose(); throw; }
    }

    public static async Task<SslStream> ServerAsync(Stream stream, X509Certificate2 certificate, CancellationToken token)
    {
        var tls = new SslStream(stream, false);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
            {
                ServerCertificate = certificate, EnabledSslProtocols = Versions, AllowRenegotiation = false, AllowTlsResume = false
            }, timeout.Token);
            return tls;
        }
        catch { tls.Dispose(); throw; }
    }
}
