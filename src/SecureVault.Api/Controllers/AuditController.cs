using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Dtos;
using SecureVault.Core.Data;

namespace SecureVault.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/audit")]
public class AuditController : ControllerBase
{
    private const int MaxPageSize = 100;
    private readonly SecureVaultDbContext _db;

    public AuditController(SecureVaultDbContext db) => _db = db;

    [HttpGet]
    public async Task<ActionResult<PagedResult<AuditLogResponse>>> Get(
        int? userId, string? action, int page = 1, int pageSize = 20)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (userId is not null) query = query.Where(a => a.UserId == userId);
        if (!string.IsNullOrWhiteSpace(action)) query = query.Where(a => a.Action == action);

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();

        // AuditLog has no FK to Users (rows must outlive users), so look up names for this page only
        var ids = rows.Where(r => r.UserId != null).Select(r => r.UserId!.Value).Distinct().ToList();
        var names = await _db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Username);

        var items = rows.Select(r => new AuditLogResponse(
            r.Id, r.UserId, r.UserId is int uid && names.TryGetValue(uid, out var n) ? n : null,
            r.Action, r.EntityName, r.EntityId, r.Details, r.IpAddress, r.Timestamp)).ToList();

        return new PagedResult<AuditLogResponse>(items, page, pageSize, total);
    }
}
