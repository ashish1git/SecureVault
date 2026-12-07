using System.Security.Cryptography;
using System.Text;

namespace SecureVault.Core.Security;

/// <summary>AES-256-GCM authenticated encryption. Registered as a singleton; holds no per-call state.</summary>
public class AesGcmCryptoService : ICryptoService
{
    private const int KeySize = 32;   // 256 bits
    private const int NonceSize = 12; // 96 bits, the size GCM is designed for
    private const int TagSize = 16;   // 128-bit authentication tag

    private readonly byte[] _key;

    public AesGcmCryptoService(byte[] key)
    {
        if (key is null || key.Length != KeySize)
            throw new ArgumentException($"Encryption key must be exactly {KeySize} bytes (AES-256).", nameof(key));
        _key = key;
    }

    public EncryptedData Encrypt(string plaintext)
    {
        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize); // fresh random nonce for EVERY encryption
        var cipher = new byte[plainBytes.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, plainBytes, cipher, tag);

        return new EncryptedData(cipher, nonce, tag);
    }

    public string Decrypt(byte[] cipherText, byte[] nonce, byte[] tag)
    {
        var plainBytes = new byte[cipherText.Length];

        using var aes = new AesGcm(_key, TagSize);
        // Throws AuthenticationTagMismatchException if data, nonce, tag or key is wrong/tampered
        aes.Decrypt(nonce, cipherText, tag, plainBytes);

        return Encoding.UTF8.GetString(plainBytes);
    }
}
