namespace SecureVault.WinForms.Api;

// Plain data shapes that match the JSON the API sends and receives.
public record LoginResponse(string Token, DateTime ExpiresAt, string Username, string Role);

public record CredentialItem(int Id, string Name, string TargetSystem, string AccountUsername, int CreatedById, DateTime CreatedAt);

public record AccessRequestItem(
    int Id, int CredentialId, string CredentialName, int RequestedById, string RequestedByUsername,
    string Reason, int DurationMinutes, string Status, int? ApprovedById, DateTime? ApprovedAt,
    DateTime? ExpiresAt, DateTime CreatedAt);

public record RevealResult(int Id, string Name, string TargetSystem, string AccountUsername, string Password);

/// <summary>Result of an API call. Expected failures (403, 409, no network...) are values, not exceptions.</summary>
public record ApiResult<T>(bool Success, T? Data, int StatusCode, string? Error)
{
    public static ApiResult<T> Ok(T data, int status) => new(true, data, status, null);
    public static ApiResult<T> Fail(int status, string error) => new(false, default, status, error);
}
