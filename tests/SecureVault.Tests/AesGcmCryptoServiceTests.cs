using System.Security.Cryptography;
using SecureVault.Core.Security;

namespace SecureVault.Tests;

public class AesGcmCryptoServiceTests
{
    private static AesGcmCryptoService NewService() => new(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Encrypt_then_Decrypt_returns_original_text()
    {
        var svc = NewService();
        var data = svc.Encrypt("P@ssw0rd!");
        Assert.Equal("P@ssw0rd!", svc.Decrypt(data.CipherText, data.Nonce, data.Tag));
    }

    [Fact]
    public void Same_plaintext_gives_different_nonce_and_ciphertext_each_time()
    {
        var svc = NewService();
        var a = svc.Encrypt("same");
        var b = svc.Encrypt("same");
        Assert.NotEqual(a.Nonce, b.Nonce);
        Assert.NotEqual(a.CipherText, b.CipherText);
    }

    [Fact]
    public void Nonce_is_12_bytes_and_tag_is_16_bytes()
    {
        var data = NewService().Encrypt("x");
        Assert.Equal(12, data.Nonce.Length);
        Assert.Equal(16, data.Tag.Length);
    }

    [Fact]
    public void Tampered_ciphertext_is_rejected()
    {
        var svc = NewService();
        var data = svc.Encrypt("secret");
        data.CipherText[0] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => svc.Decrypt(data.CipherText, data.Nonce, data.Tag));
    }

    [Fact]
    public void Wrong_key_is_rejected()
    {
        var data = NewService().Encrypt("secret");
        Assert.ThrowsAny<CryptographicException>(() => NewService().Decrypt(data.CipherText, data.Nonce, data.Tag));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(31)]
    [InlineData(33)]
    public void Key_of_wrong_length_is_rejected(int length) =>
        Assert.Throws<ArgumentException>(() => new AesGcmCryptoService(new byte[length]));
}
