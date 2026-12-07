using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Auth;
using SecureVault.Api.Dtos;
using SecureVault.Api.Services;
using SecureVault.Core.Auditing;
using SecureVault.Core.Data;

namespace SecureVault.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly SecureVaultDbContext _db;
    private readonly ITokenService _tokens;
    private readonly IAuditService _audit;

    public AuthController(SecureVaultDbContext db, ITokenService tokens, IAuditService audit)
    {
        _db = db;
        _tokens = tokens;
        _audit = audit;
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == request.Username);

        // Same error for unknown user and wrong password, so attackers can't tell which usernames exist
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            // The attempted username is logged, never the password
            var attempted = request.Username.Length > 100 ? request.Username[..100] : request.Username;
            await _audit.LogAsync(user?.Id, AuditActions.LoginFailed, "User", user?.Id,
                $"Failed login for username '{attempted}'.");
            return Unauthorized(new { message = "Invalid username or password" });
        }

        await _audit.LogAsync(user.Id, AuditActions.LoginSuccess, "User", user.Id, $"User '{user.Username}' logged in.");

        var (token, expiresAt) = _tokens.CreateToken(user);
        return new LoginResponse(token, expiresAt, user.Username, user.Role.ToString());
    }

    [Authorize]
    [HttpGet("me")]
    public IActionResult Me() =>
        Ok(new
        {
            userId = User.FindFirst("sub")?.Value,
            username = User.Identity?.Name,
            role = User.FindFirst("role")?.Value,
            claims = User.Claims.Select(c => new { c.Type, c.Value })
        });

    [Authorize(Roles = "Admin")]
    [HttpGet("admin-only")]
    public IActionResult AdminOnly() => Ok(new { message = "Welcome, Admin. You can see this." });
}
