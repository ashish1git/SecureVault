using Microsoft.EntityFrameworkCore;
using SecureVault.Core.Auditing;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;

namespace SecureVault.Worker;

/// <summary>The actual work, kept apart from the timer loop so it can be unit tested.</summary>
public class AccessExpiryProcessor
{
    /// <summary>Marks every Approved request whose time is up as Expired and audits each one. Returns how many.</summary>
    public async Task<int> ExpireStaleAsync(SecureVaultDbContext db, DateTime utcNow, CancellationToken ct)
    {
        var stale = await db.AccessRequests
            .Where(r => r.Status == RequestStatus.Approved && r.ExpiresAt != null && r.ExpiresAt <= utcNow)
            .ToListAsync(ct);

        if (stale.Count == 0) return 0;

        foreach (var request in stale)
        {
            request.Status = RequestStatus.Expired;
            db.AuditLogs.Add(new AuditLog
            {
                UserId = null, // done by the system, not by a person
                Action = AuditActions.AccessExpired,
                EntityName = "AccessRequest",
                EntityId = request.Id,
                Details = $"Access of user {request.RequestedById} to credential {request.CredentialId} expired at {request.ExpiresAt:u}.",
                IpAddress = "system",
                Timestamp = utcNow
            });
        }

        // One SaveChanges = one transaction: a request is never Expired without its audit row, or the reverse
        await db.SaveChangesAsync(ct);
        return stale.Count;
    }
}
