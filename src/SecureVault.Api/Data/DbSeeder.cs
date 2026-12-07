using Microsoft.EntityFrameworkCore;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;

namespace SecureVault.Api.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(SecureVaultDbContext db)
    {
        if (await db.Users.AnyAsync()) return;

        db.Users.AddRange(
            new User { Username = "admin", PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"), Role = UserRole.Admin },
            new User { Username = "approver", PasswordHash = BCrypt.Net.BCrypt.HashPassword("Approver@123"), Role = UserRole.Approver },
            new User { Username = "user", PasswordHash = BCrypt.Net.BCrypt.HashPassword("User@123"), Role = UserRole.User });

        await db.SaveChangesAsync();
    }
}
