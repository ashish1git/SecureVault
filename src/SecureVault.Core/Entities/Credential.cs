namespace SecureVault.Core.Entities;

public class Credential
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string TargetSystem { get; set; } = string.Empty;
    public string AccountUsername { get; set; } = string.Empty;
    public byte[] EncryptedPassword { get; set; } = [];
    public byte[] Nonce { get; set; } = [];
    public byte[] Tag { get; set; } = [];
    public int CreatedById { get; set; }
    public User? CreatedBy { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
