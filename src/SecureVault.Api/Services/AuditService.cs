using SecureVault.Core.Data;
using SecureVault.Core.Entities;

namespace SecureVault.Api.Services;

public interface IAuditService
{
    Task LogAsync(int? userId, string action, string entityName, int? entityId, string details);
}

public class AuditService : IAuditService
{
    private readonly SecureVaultDbContext _db;
    private readonly IHttpContextAccessor _http;

    public AuditService(SecureVaultDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    public async Task LogAsync(int? userId, string action, string entityName, int? entityId, string details)
    {
        // The IP comes from the TCP connection. X-Forwarded-For is not trusted because clients can fake it.
        var ip = _http.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        _db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            Action = action,
            EntityName = entityName,
            EntityId = entityId,
            Details = details.Length > 1000 ? details[..1000] : details,
            IpAddress = ip,
            Timestamp = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }
}
