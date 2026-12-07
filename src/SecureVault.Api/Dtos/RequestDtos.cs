using System.ComponentModel.DataAnnotations;

namespace SecureVault.Api.Dtos;

public record CreateAccessRequestRequest(
    [Range(1, int.MaxValue)] int CredentialId,
    [Required, StringLength(500, MinimumLength = 3)] string Reason,
    [Range(5, 480)] int DurationMinutes);

public record AccessRequestResponse(
    int Id,
    int CredentialId,
    string CredentialName,
    int RequestedById,
    string RequestedByUsername,
    string Reason,
    int DurationMinutes,
    string Status,
    int? ApprovedById,
    DateTime? ApprovedAt,
    DateTime? ExpiresAt,
    DateTime CreatedAt);
