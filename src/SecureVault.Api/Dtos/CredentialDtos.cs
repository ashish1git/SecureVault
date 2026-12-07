using System.ComponentModel.DataAnnotations;

namespace SecureVault.Api.Dtos;

public record CreateCredentialRequest(
    [Required, StringLength(150)] string Name,
    [Required, StringLength(200)] string TargetSystem,
    [Required, StringLength(150)] string AccountUsername,
    [Required, StringLength(500, MinimumLength = 1)] string Password);

// All fields optional: only what is sent gets changed. Password is re-encrypted with a new nonce.
public record UpdateCredentialRequest(
    [StringLength(150, MinimumLength = 1)] string? Name,
    [StringLength(200, MinimumLength = 1)] string? TargetSystem,
    [StringLength(150, MinimumLength = 1)] string? AccountUsername,
    [StringLength(500, MinimumLength = 1)] string? Password);

// Metadata only. There is deliberately no password field here.
public record CredentialResponse(
    int Id, string Name, string TargetSystem, string AccountUsername, int CreatedById, DateTime CreatedAt);

public record RevealResponse(int Id, string Name, string TargetSystem, string AccountUsername, string Password);
