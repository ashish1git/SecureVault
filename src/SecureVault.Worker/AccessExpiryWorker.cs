using Microsoft.Extensions.Options;
using SecureVault.Core.Data;

namespace SecureVault.Worker;

public class WorkerSettings
{
    public const string SectionName = "Worker";
    public int IntervalSeconds { get; set; } = 60;
}

public class AccessExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AccessExpiryProcessor _processor;
    private readonly ILogger<AccessExpiryWorker> _logger;
    private readonly TimeSpan _interval;

    public AccessExpiryWorker(IServiceScopeFactory scopeFactory, AccessExpiryProcessor processor,
        IOptions<WorkerSettings> settings, ILogger<AccessExpiryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _processor = processor;
        _logger = logger;
        _interval = TimeSpan.FromSeconds(Math.Max(settings.Value.IntervalSeconds, 1));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Access expiry worker started. Checking every {Interval}s.", _interval.TotalSeconds);

        await RunOnceAsync(stoppingToken); // do not wait a full interval before the first check

        using var timer = new PeriodicTimer(_interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await RunOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown (Ctrl+C or the service being stopped)
        }

        _logger.LogInformation("Access expiry worker stopped.");
    }

    private async Task RunOnceAsync(CancellationToken ct)
    {
        try
        {
            // The worker is a singleton but DbContext is scoped, so every run gets its own scope (and its own context)
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<SecureVaultDbContext>();

            var count = await _processor.ExpireStaleAsync(db, DateTime.UtcNow, ct);
            if (count > 0)
                _logger.LogInformation("Expired {Count} access request(s).", count);
            else
                _logger.LogDebug("No access requests to expire.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // let ExecuteAsync stop cleanly
        }
        catch (Exception ex)
        {
            // A database blip must not kill the service. Log it and try again at the next tick.
            _logger.LogError(ex, "Expiry run failed. Will retry in {Interval}s.", _interval.TotalSeconds);
        }
    }
}
