using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Auth;
using SecureVault.Api.Dtos;
using SecureVault.Core.Data;

namespace SecureVault.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly SecureVaultDbContext _db;
    private readonly ITokenService _tokens;

    public AuthController(SecureVaultDbContext db, ITokenService tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == request.Username);

        // Same error for unknown user and wrong password, so attackers can't tell which usernames exist
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "Invalid username or password" });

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
