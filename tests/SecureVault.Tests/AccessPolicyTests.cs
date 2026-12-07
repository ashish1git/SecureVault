using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Services;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;

namespace SecureVault.Tests;

public class AccessPolicyTests
{
    // Every test gets its own empty in-memory database, so tests cannot affect each other
    private static SecureVaultDbContext NewDb() =>
        new(new DbContextOptionsBuilder<SecureVaultDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static User NewUser(string name, UserRole role) => new() { Username = name, PasswordHash = "x", Role = role };

    private static AccessRequest Request(User by, Credential on, RequestStatus status, DateTime? expiresAt) => new()
    {
        CredentialId = on.Id, RequestedById = by.Id, Reason = "test", DurationMinutes = 30,
        Status = status, ExpiresAt = expiresAt
    };

    private static async Task<(SecureVaultDbContext Db, User Admin, User User, User Other, Credential Cred, Credential OtherCred)> SeedAsync()
    {
        var db = NewDb();
        var admin = NewUser("admin", UserRole.Admin);
        var user = NewUser("user", UserRole.User);
        var other = NewUser("other", UserRole.User);
        db.Users.AddRange(admin, user, other);
        await db.SaveChangesAsync();

        Credential Cred(string name) => new()
        {
            Name = name, TargetSystem = "host", AccountUsername = "acct", CreatedById = admin.Id,
            EncryptedPassword = [1], Nonce = new byte[12], Tag = new byte[16]
        };
        var cred = Cred("db01");
        var otherCred = Cred("db02");
        db.Credentials.AddRange(cred, otherCred);
        await db.SaveChangesAsync();
        return (db, admin, user, other, cred, otherCred);
    }

    [Fact]
    public async Task Admin_can_reveal_without_any_request()
    {
        // Arrange
        var (db, admin, _, _, cred, _) = await SeedAsync();
        var policy = new AccessPolicy(db);

        // Act
        var allowed = await policy.CanRevealAsync(admin.Id, cred.Id);

        // Assert
        Assert.True(allowed);
    }

    [Fact]
    public async Task User_with_approved_unexpired_request_can_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(user, cred, RequestStatus.Approved, DateTime.UtcNow.AddMinutes(10)));
        await db.SaveChangesAsync();

        var allowed = await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id);

        Assert.True(allowed);
    }

    [Fact]
    public async Task User_with_approved_but_expired_request_cannot_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(user, cred, RequestStatus.Approved, DateTime.UtcNow.AddMinutes(-1)));
        await db.SaveChangesAsync();

        var allowed = await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id);

        Assert.False(allowed); // still marked Approved (the worker has not run yet), but time is up
    }

    [Fact]
    public async Task User_whose_request_was_marked_Expired_by_the_worker_cannot_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(user, cred, RequestStatus.Expired, DateTime.UtcNow.AddMinutes(10)));
        await db.SaveChangesAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id));
    }

    [Fact]
    public async Task User_with_rejected_request_cannot_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(user, cred, RequestStatus.Rejected, null));
        await db.SaveChangesAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id));
    }

    [Fact]
    public async Task User_with_only_a_pending_request_cannot_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(user, cred, RequestStatus.Pending, null));
        await db.SaveChangesAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id));
    }

    [Fact]
    public async Task User_with_no_request_cannot_reveal()
    {
        var (db, _, user, _, cred, _) = await SeedAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id));
    }

    [Fact]
    public async Task Approval_for_another_user_does_not_help()
    {
        var (db, _, user, other, cred, _) = await SeedAsync();
        db.AccessRequests.Add(Request(other, cred, RequestStatus.Approved, DateTime.UtcNow.AddMinutes(10)));
        await db.SaveChangesAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(user.Id, cred.Id));
    }

    [Fact]
    public async Task Approval_for_another_credential_does_not_help()
    {
        var (db, _, user, _, cred, otherCred) = await SeedAsync();
        db.AccessRequests.Add(Request(user, otherCred, RequestStatus.Approved, DateTime.UtcNow.AddMinutes(10)));
        await db.SaveChangesAsync();

        var policy = new AccessPolicy(db);

        Assert.False(await policy.CanRevealAsync(user.Id, cred.Id));
        Assert.True(await policy.CanRevealAsync(user.Id, otherCred.Id)); // and it does work for the one it was granted for
    }

    [Fact]
    public async Task Unknown_user_cannot_reveal()
    {
        var (db, _, _, _, cred, _) = await SeedAsync();

        Assert.False(await new AccessPolicy(db).CanRevealAsync(userId: 9999, cred.Id));
    }
}
