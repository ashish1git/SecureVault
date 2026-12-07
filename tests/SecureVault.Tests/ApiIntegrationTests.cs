using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;

namespace SecureVault.Tests;

/// <summary>
/// Starts the real API in memory (real pipeline, real JWT validation, real controllers) but with an
/// in-memory database and test settings, so the tests need no SQL Server and no user-secrets.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbName = Guid.NewGuid().ToString();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // "Testing" (not Development) so Program skips Swagger, MigrateAsync (needs SQL Server) and the seeder
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", "integration-test-signing-key-at-least-32-chars!");
        builder.UseSetting("Jwt:Issuer", "SecureVault.Tests");
        builder.UseSetting("Jwt:Audience", "SecureVault.Tests");
        builder.UseSetting("Crypto:Key", Convert.ToBase64String(new byte[32]));

        builder.ConfigureServices(services =>
        {
            // Remove the SQL Server registration, or EF complains that two database providers are registered
            var sqlServerRegistrations = services
                .Where(d => d.ServiceType.IsGenericType && d.ServiceType.GenericTypeArguments.Contains(typeof(SecureVaultDbContext)))
                .ToList();
            foreach (var d in sqlServerRegistrations) services.Remove(d);

            services.AddDbContext<SecureVaultDbContext>(o => o.UseInMemoryDatabase(_dbName));
        });
    }

    public async Task SeedAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SecureVaultDbContext>();
        if (await db.Users.AnyAsync()) return;

        db.Users.AddRange(
            new User { Username = "admin", PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"), Role = UserRole.Admin },
            new User { Username = "user", PasswordHash = BCrypt.Net.BCrypt.HashPassword("User@123"), Role = UserRole.User });
        await db.SaveChangesAsync();
    }
}

public class ApiIntegrationTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public ApiIntegrationTests(ApiFactory factory) => _factory = factory;

    private record LoginResult(string Token, string Username, string Role);

    private async Task<string> LoginAsync(HttpClient client, string username, string password)
    {
        await _factory.SeedAsync();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<LoginResult>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return body!.Token;
    }

    [Fact]
    public async Task Login_with_correct_password_returns_a_token()
    {
        // Arrange
        await _factory.SeedAsync();
        var client = _factory.CreateClient();

        // Act
        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "user", password = "User@123" });

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<LoginResult>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.False(string.IsNullOrWhiteSpace(body!.Token));
        Assert.Equal(3, body.Token.Split('.').Length); // a JWT is header.payload.signature
        Assert.Equal("User", body.Role);
    }

    [Fact]
    public async Task Login_with_wrong_password_returns_401()
    {
        await _factory.SeedAsync();
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new { username = "user", password = "nope" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Calling_credentials_without_a_token_returns_401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/credentials");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Calling_credentials_with_a_valid_token_returns_200()
    {
        var client = _factory.CreateClient();
        var token = await LoginAsync(client, "user", "User@123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.GetAsync("/api/credentials");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_tampered_token_is_rejected_with_401()
    {
        var client = _factory.CreateClient();
        var token = await LoginAsync(client, "user", "User@123");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token + "x");

        var response = await client.GetAsync("/api/credentials");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task User_role_gets_403_on_an_admin_only_endpoint_but_admin_gets_200()
    {
        var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(userClient, "user", "User@123"));
        var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(adminClient, "admin", "Admin@123"));

        var asUser = await userClient.GetAsync("/api/audit");
        var asAdmin = await adminClient.GetAsync("/api/audit");

        Assert.Equal(HttpStatusCode.Forbidden, asUser.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asAdmin.StatusCode);
    }
}
