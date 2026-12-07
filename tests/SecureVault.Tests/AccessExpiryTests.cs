using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SecureVault.Core.Auditing;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;
using SecureVault.Worker;

namespace SecureVault.Tests;

public class AccessExpiryTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    private static SecureVaultDbContext NewDb(string? name = null) =>
        new(new DbContextOptionsBuilder<SecureVaultDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString()).Options);

    private static AccessRequest Req(RequestStatus status, DateTime? expiresAt) => new()
    {
        CredentialId = 1, RequestedById = 3, Reason = "test", DurationMinutes = 30,
        Status = status, ExpiresAt = expiresAt
    };

    [Fact]
    public async Task Expires_only_approved_requests_whose_time_is_up()
    {
        await using var db = NewDb();
        db.AccessRequests.AddRange(
            Req(RequestStatus.Approved, Now.AddMinutes(-1)),   // should expire
            Req(RequestStatus.Approved, Now),                  // exactly now: should expire (<=)
            Req(RequestStatus.Approved, Now.AddMinutes(10)),   // still valid
            Req(RequestStatus.Pending, null),
            Req(RequestStatus.Rejected, null),
            Req(RequestStatus.Expired, Now.AddHours(-1)));
        await db.SaveChangesAsync();

        var count = await new AccessExpiryProcessor().ExpireStaleAsync(db, Now, CancellationToken.None);

        Assert.Equal(2, count);
        Assert.Equal(2, await db.AccessRequests.CountAsync(r => r.Status == RequestStatus.Expired && r.ExpiresAt >= Now.AddMinutes(-1) && r.ExpiresAt <= Now));
        Assert.Equal(1, await db.AccessRequests.CountAsync(r => r.Status == RequestStatus.Approved));
        Assert.Equal(1, await db.AccessRequests.CountAsync(r => r.Status == RequestStatus.Pending));
        Assert.Equal(1, await db.AccessRequests.CountAsync(r => r.Status == RequestStatus.Rejected));
    }

    [Fact]
    public async Task Writes_one_AccessExpired_audit_row_per_request_by_the_system()
    {
        await using var db = NewDb();
        db.AccessRequests.AddRange(Req(RequestStatus.Approved, Now.AddMinutes(-5)), Req(RequestStatus.Approved, Now.AddMinutes(-9)));
        await db.SaveChangesAsync();

        await new AccessExpiryProcessor().ExpireStaleAsync(db, Now, CancellationToken.None);

        var logs = await db.AuditLogs.ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l =>
        {
            Assert.Equal(AuditActions.AccessExpired, l.Action);
            Assert.Equal("AccessRequest", l.EntityName);
            Assert.Null(l.UserId);
            Assert.Equal("system", l.IpAddress);
            Assert.NotNull(l.EntityId);
        });
    }

    [Fact]
    public async Task Running_twice_does_not_expire_or_audit_again()
    {
        await using var db = NewDb();
        db.AccessRequests.Add(Req(RequestStatus.Approved, Now.AddMinutes(-1)));
        await db.SaveChangesAsync();
        var processor = new AccessExpiryProcessor();

        Assert.Equal(1, await processor.ExpireStaleAsync(db, Now, CancellationToken.None));
        Assert.Equal(0, await processor.ExpireStaleAsync(db, Now, CancellationToken.None));
        Assert.Equal(1, await db.AuditLogs.CountAsync());
    }

    [Fact]
    public async Task Worker_expires_on_startup_and_stops_promptly_when_cancelled()
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddDbContext<SecureVaultDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddSingleton<AccessExpiryProcessor>();
        var provider = services.BuildServiceProvider();

        await using (var seed = NewDb(dbName))
        {
            seed.AccessRequests.Add(Req(RequestStatus.Approved, DateTime.UtcNow.AddMinutes(-1)));
            await seed.SaveChangesAsync();
        }

        var worker = new AccessExpiryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<AccessExpiryProcessor>(),
            Options.Create(new WorkerSettings { IntervalSeconds = 3600 }), NullLogger<AccessExpiryWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(500); // first run happens immediately, not after an hour

        using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await worker.StopAsync(stopCts.Token); // would throw if the worker ignored cancellation
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);

        await using var check = NewDb(dbName);
        Assert.Equal(1, await check.AccessRequests.CountAsync(r => r.Status == RequestStatus.Expired));
    }

    [Fact]
    public async Task Worker_survives_a_failing_run()
    {
        var services = new ServiceCollection();
        // No provider configured -> resolving/using the DbContext throws on every run
        services.AddDbContext<SecureVaultDbContext>(o => o.UseSqlServer("Server=127.0.0.1,1;Database=x;Connect Timeout=1;TrustServerCertificate=True"));
        services.AddSingleton<AccessExpiryProcessor>();
        var provider = services.BuildServiceProvider();

        var worker = new AccessExpiryWorker(provider.GetRequiredService<IServiceScopeFactory>(),
            provider.GetRequiredService<AccessExpiryProcessor>(),
            Options.Create(new WorkerSettings { IntervalSeconds = 3600 }), NullLogger<AccessExpiryWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await Task.Delay(3000); // the first run fails (database unreachable)
        Assert.False(worker.ExecuteTask!.IsCompleted); // still running, did not crash

        using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StopAsync(stopCts.Token);
    }
}
