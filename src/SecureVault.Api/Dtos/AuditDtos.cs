namespace SecureVault.Api.Dtos;

public record AuditLogResponse(
    long Id, int? UserId, string? Username, string Action, string EntityName,
    int? EntityId, string Details, string IpAddress, DateTime Timestamp);

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
