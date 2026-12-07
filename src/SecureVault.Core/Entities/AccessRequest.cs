using SecureVault.Core.Enums;

namespace SecureVault.Core.Entities;

public class AccessRequest
{
    public int Id { get; set; }
    public int CredentialId { get; set; }
    public Credential? Credential { get; set; }
    public int RequestedById { get; set; }
    public User? RequestedBy { get; set; }
    public string Reason { get; set; } = string.Empty;
    public int DurationMinutes { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Pending;
    public int? ApprovedById { get; set; }
    public User? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
