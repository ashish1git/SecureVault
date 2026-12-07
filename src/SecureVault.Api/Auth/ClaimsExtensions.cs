using System.Security.Claims;

namespace SecureVault.Api.Auth;

public static class ClaimsExtensions
{
    // "sub" holds the user id (see TokenService)
    public static int GetUserId(this ClaimsPrincipal user) => int.Parse(user.FindFirst("sub")!.Value);
}
