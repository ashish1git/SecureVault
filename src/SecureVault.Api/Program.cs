using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Data;
using SecureVault.Core.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Connection string comes from user-secrets (dev) or environment variables (prod)
builder.Services.AddDbContext<SecureVaultDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Seed demo users in Development only
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SecureVaultDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
