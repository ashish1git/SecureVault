using Microsoft.EntityFrameworkCore;
using SecureVault.Core.Data;
using SecureVault.Core.Enums;

namespace SecureVault.Api.Services;

public interface IAccessPolicy
{
    Task<bool> CanRevealAsync(int userId, int credentialId);
}

public class AccessPolicy : IAccessPolicy
{
    private readonly SecureVaultDbContext _db;

    public AccessPolicy(SecureVaultDbContext db) => _db = db;

    public async Task<bool> CanRevealAsync(int userId, int credentialId)
    {
        // Role is read from the DB, not from the token, so a demoted user loses access immediately
        var role = await _db.Users.Where(u => u.Id == userId).Select(u => (UserRole?)u.Role).FirstOrDefaultAsync();
        if (role is null) return false;
        if (role == UserRole.Admin) return true;

        var now = DateTime.UtcNow;
        return await _db.AccessRequests.AnyAsync(r =>
            r.CredentialId == credentialId &&
            r.RequestedById == userId &&
            r.Status == RequestStatus.Approved &&
            r.ExpiresAt != null && r.ExpiresAt > now);
    }
}
