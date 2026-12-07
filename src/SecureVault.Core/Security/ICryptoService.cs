namespace SecureVault.Core.Security;

public interface ICryptoService
{
    EncryptedData Encrypt(string plaintext);
    string Decrypt(byte[] cipherText, byte[] nonce, byte[] tag);
}

public record EncryptedData(byte[] CipherText, byte[] Nonce, byte[] Tag);
