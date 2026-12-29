using System.Security.Cryptography;

namespace Server.Security;

public class ServerKeyProtector
{
    private const int MasterKeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] masterKey;


    internal ServerKeyProtector(byte[] key)
    {
        if (key.Length != MasterKeySize) throw new ArgumentException(nameof(key));
        masterKey = key.ToArray();
    }

    public ServerKeyProtector()
    {
        masterKey =
            LoadOrCreateMasterKey();
    }


    public string ProtectKey(
        string aesKeyBase64
    )
    {
        byte[] aesKey =
            Convert.FromBase64String(
                aesKeyBase64
            );


        if (aesKey.Length != 32)
        {
            throw new CryptographicException(
                "AES key must be 256-bit."
            );
        }


        byte[] nonce =
            RandomNumberGenerator.GetBytes(
                NonceSize
            );


        byte[] encryptedKey =
            new byte[aesKey.Length];


        byte[] tag =
            new byte[TagSize];


        using var aesGcm =
            new AesGcm(
                masterKey,
                TagSize
            );


        aesGcm.Encrypt(
            nonce,
            aesKey,
            encryptedKey,
            tag
        );


        byte[] result =
            new byte[
                NonceSize
                + TagSize
                + encryptedKey.Length
            ];


        Buffer.BlockCopy(
            nonce,
            0,
            result,
            0,
            nonce.Length
        );


        Buffer.BlockCopy(
            tag,
            0,
            result,
            nonce.Length,
            tag.Length
        );


        Buffer.BlockCopy(
            encryptedKey,
            0,
            result,
            nonce.Length + tag.Length,
            encryptedKey.Length
        );


        CryptographicOperations.ZeroMemory(
            aesKey
        );


        return Convert.ToBase64String(
            result
        );
    }


    public string UnprotectKey(
        string protectedKeyBase64
    )
    {
        byte[] protectedData =
            Convert.FromBase64String(
                protectedKeyBase64
            );


        if (protectedData.Length <=
            NonceSize + TagSize)
        {
            throw new CryptographicException(
                "Protected AES key is invalid."
            );
        }


        byte[] nonce =
            new byte[NonceSize];


        byte[] tag =
            new byte[TagSize];


        int encryptedKeyLength =
            protectedData.Length
            - NonceSize
            - TagSize;


        byte[] encryptedKey =
            new byte[encryptedKeyLength];


        Buffer.BlockCopy(
            protectedData,
            0,
            nonce,
            0,
            NonceSize
        );


        Buffer.BlockCopy(
            protectedData,
            NonceSize,
            tag,
            0,
            TagSize
        );


        Buffer.BlockCopy(
            protectedData,
            NonceSize + TagSize,
            encryptedKey,
            0,
            encryptedKeyLength
        );


        byte[] aesKey =
            new byte[encryptedKeyLength];


        using var aesGcm =
            new AesGcm(
                masterKey,
                TagSize
            );


        aesGcm.Decrypt(
            nonce,
            encryptedKey,
            tag,
            aesKey
        );


        string result =
            Convert.ToBase64String(
                aesKey
            );


        CryptographicOperations.ZeroMemory(
            aesKey
        );


        return result;
    }


    private static byte[] LoadOrCreateMasterKey()
    {
        string localAppData =
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData
            );


        string directory =
            Path.Combine(
                localAppData,
                "SecureDocuments"
            );


        Directory.CreateDirectory(
            directory
        );


        string keyPath =
            Path.Combine(
                directory,
                "server-master.key"
            );


        if (File.Exists(
                keyPath
            ))
        {
            byte[] existingKey =
                File.ReadAllBytes(
                    keyPath
                );


            if (existingKey.Length !=
                MasterKeySize)
            {
                throw new InvalidOperationException(
                    "Server master key has invalid size."
                );
            }


            return existingKey;
        }


        byte[] newKey =
            RandomNumberGenerator.GetBytes(
                MasterKeySize
            );


        File.WriteAllBytes(
            keyPath,
            newKey
        );


        return newKey;
    }
}
