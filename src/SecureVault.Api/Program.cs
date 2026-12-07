using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using SecureVault.Api.Auth;
using SecureVault.Api.Data;
using SecureVault.Api.Infrastructure;
using SecureVault.Api.Services;
using SecureVault.Core.Data;
using SecureVault.Core.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

// Connection string and JWT settings come from user-secrets (dev) or environment variables (prod)
builder.Services.AddDbContext<SecureVaultDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection(JwtSettings.SectionName));
builder.Services.AddScoped<ITokenService, TokenService>();

// AES-256 key (base64) from user-secrets. Generate one with: openssl rand -base64 32
var cryptoKeyB64 = builder.Configuration["Crypto:Key"]
    ?? throw new InvalidOperationException("Crypto:Key is missing. Set it with dotnet user-secrets.");
byte[] cryptoKey;
try { cryptoKey = Convert.FromBase64String(cryptoKeyB64); }
catch (FormatException) { throw new InvalidOperationException("Crypto:Key must be valid base64."); }
builder.Services.AddSingleton<ICryptoService>(new AesGcmCryptoService(cryptoKey)); // validates length = 32 bytes
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IAccessPolicy, AccessPolicy>();
builder.Services.AddScoped<IAuditService, AuditService>();
builder.Services.AddScoped<IAccessRequestService, AccessRequestService>();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var jwt = builder.Configuration.GetSection(JwtSettings.SectionName).Get<JwtSettings>()
          ?? throw new InvalidOperationException("Jwt settings are missing. Set them with dotnet user-secrets.");
if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
    throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names as written ("sub", "role") instead of the long legacy URIs
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = "name",
            RoleClaimType = "role"
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "SecureVault API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste only the token. Swagger adds the 'Bearer ' prefix."
    });
    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

app.UseExceptionHandler(); // first, so it wraps everything below
app.UseStatusCodePages();  // empty 401/403/404 responses also become ProblemDetails JSON

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Seed demo users in Development only
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SecureVaultDbContext>();
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db);
}

app.UseHttpsRedirection();
app.UseAuthentication(); // who are you?  (must come first)
app.UseAuthorization();  // are you allowed?
app.MapControllers();

app.Run();

// Lets the integration tests (WebApplicationFactory<Program>) see the entry point of this top-level-statements file
public partial class Program { }
