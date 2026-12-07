using Microsoft.EntityFrameworkCore;
using SecureVault.Core.Data;
using SecureVault.Worker;

var builder = Host.CreateApplicationBuilder(args);

// When started by the Windows Service Control Manager this makes the host stop/start properly and log to the
// Windows Event Log. When started from a terminal it does nothing, so the same exe also runs as a console app.
builder.Services.AddWindowsService(options => options.ServiceName = "SecureVaultWorker");

// Connection string: user-secrets in Development, environment variable (ConnectionStrings__DefaultConnection) otherwise
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:DefaultConnection is missing. Use dotnet user-secrets (dev) or the ConnectionStrings__DefaultConnection environment variable.");

builder.Services.AddDbContext<SecureVaultDbContext>(o => o.UseSqlServer(connectionString));
builder.Services.Configure<WorkerSettings>(builder.Configuration.GetSection(WorkerSettings.SectionName));
builder.Services.AddSingleton<AccessExpiryProcessor>();
builder.Services.AddHostedService<AccessExpiryWorker>();

var host = builder.Build();
host.Run();
