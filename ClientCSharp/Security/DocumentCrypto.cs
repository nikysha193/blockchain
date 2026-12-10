using System.Security.Cryptography;

namespace ClientCSharp.Security;

public static class DocumentCrypto
{
    private const int AesKeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;


    public static EncryptedDocument Encrypt(
        byte[] originalFileBytes
    )
    {
        if (originalFileBytes.Length == 0)
        {
            throw new ArgumentException(
                "File is empty.",
                nameof(originalFileBytes)
            );
        }


        // SHA-256 нужен для проверки,
        // изменился документ или нет.
        string documentHash =
            Convert.ToHexString(
                SHA256.HashData(
                    originalFileBytes
                )
            );


        // Для каждого документа
        // создаём новый случайный AES-256 key.
        byte[] aesKey =
            RandomNumberGenerator.GetBytes(
                AesKeySize
            );


        byte[] nonce =
            RandomNumberGenerator.GetBytes(
                NonceSize
            );


        byte[] encryptedBytes =
            new byte[
                originalFileBytes.Length
            ];


        byte[] tag =
            new byte[TagSize];


        using var aesGcm =
            new AesGcm(
                aesKey,
                TagSize
            );


        aesGcm.Encrypt(
            nonce,
            originalFileBytes,
            encryptedBytes,
            tag
        );


        string aesKeyBase64 =
            Convert.ToBase64String(
                aesKey
            );


        string nonceBase64 =
            Convert.ToBase64String(
                nonce
            );


        string tagBase64 =
            Convert.ToBase64String(
                tag
            );


        CryptographicOperations.ZeroMemory(
            aesKey
        );


        return new EncryptedDocument
        {
            EncryptedBytes =
                encryptedBytes,

            DocumentHash =
                documentHash,

            AesKeyBase64 =
                aesKeyBase64,

            NonceBase64 =
                nonceBase64,

            TagBase64 =
                tagBase64
        };
    }


    public static byte[] Decrypt(
        byte[] encryptedBytes,
        string aesKeyBase64,
        string nonceBase64,
        string tagBase64
    )
    {
        byte[] aesKey =
            Convert.FromBase64String(
                aesKeyBase64
            );


        byte[] nonce =
            Convert.FromBase64String(
                nonceBase64
            );


        byte[] tag =
            Convert.FromBase64String(
                tagBase64
            );


        byte[] originalBytes =
            new byte[
                encryptedBytes.Length
            ];


        using var aesGcm =
            new AesGcm(
                aesKey,
                TagSize
            );


        aesGcm.Decrypt(
            nonce,
            encryptedBytes,
            tag,
            originalBytes
        );


        CryptographicOperations.ZeroMemory(
            aesKey
        );


        return originalBytes;
    }
}


public class EncryptedDocument
{
    public byte[] EncryptedBytes { get; set; } =
        Array.Empty<byte>();

    public string DocumentHash { get; set; } =
        "";

    public string AesKeyBase64 { get; set; } =
        "";

    public string NonceBase64 { get; set; } =
        "";

    public string TagBase64 { get; set; } =
        "";
}
