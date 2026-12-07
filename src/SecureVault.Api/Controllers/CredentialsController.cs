using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Dtos;
using SecureVault.Api.Services;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Security;

namespace SecureVault.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/credentials")]
public class CredentialsController : ControllerBase
{
    private readonly SecureVaultDbContext _db;
    private readonly ICryptoService _crypto;
    private readonly IAccessPolicy _policy;

    public CredentialsController(SecureVaultDbContext db, ICryptoService crypto, IAccessPolicy policy)
    {
        _db = db;
        _crypto = crypto;
        _policy = policy;
    }

    private int CurrentUserId => int.Parse(User.FindFirst("sub")!.Value);

    private static CredentialResponse ToResponse(Credential c) =>
        new(c.Id, c.Name, c.TargetSystem, c.AccountUsername, c.CreatedById, c.CreatedAt);

    // Any logged-in user can list metadata (they need to see what exists to request access)
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CredentialResponse>>> GetAll() =>
        await _db.Credentials.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CredentialResponse(c.Id, c.Name, c.TargetSystem, c.AccountUsername, c.CreatedById, c.CreatedAt))
            .ToListAsync();

    [Authorize(Roles = "Admin")]
    [HttpPost]
    public async Task<ActionResult<CredentialResponse>> Create(CreateCredentialRequest request)
    {
        var encrypted = _crypto.Encrypt(request.Password);
        var credential = new Credential
        {
            Name = request.Name,
            TargetSystem = request.TargetSystem,
            AccountUsername = request.AccountUsername,
            EncryptedPassword = encrypted.CipherText,
            Nonce = encrypted.Nonce,
            Tag = encrypted.Tag,
            CreatedById = CurrentUserId
        };

        _db.Credentials.Add(credential);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetAll), new { id = credential.Id }, ToResponse(credential));
    }

    [Authorize(Roles = "Admin")]
    [HttpPut("{id:int}")]
    public async Task<ActionResult<CredentialResponse>> Update(int id, UpdateCredentialRequest request)
    {
        var credential = await _db.Credentials.FindAsync(id);
        if (credential is null) return NotFound();

        if (request.Name is not null) credential.Name = request.Name;
        if (request.TargetSystem is not null) credential.TargetSystem = request.TargetSystem;
        if (request.AccountUsername is not null) credential.AccountUsername = request.AccountUsername;
        if (request.Password is not null)
        {
            var encrypted = _crypto.Encrypt(request.Password); // new nonce every time
            credential.EncryptedPassword = encrypted.CipherText;
            credential.Nonce = encrypted.Nonce;
            credential.Tag = encrypted.Tag;
        }

        await _db.SaveChangesAsync();
        return ToResponse(credential);
    }

    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var credential = await _db.Credentials.FindAsync(id);
        if (credential is null) return NotFound();

        // FK is Restrict: keep access history instead of letting SQL Server throw a 500
        if (await _db.AccessRequests.AnyAsync(r => r.CredentialId == id))
            return Conflict(new { message = "Credential has access requests and cannot be deleted." });

        _db.Credentials.Remove(credential);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id:int}/reveal")]
    public async Task<ActionResult<RevealResponse>> Reveal(int id)
    {
        var credential = await _db.Credentials.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (credential is null) return NotFound();

        if (!await _policy.CanRevealAsync(CurrentUserId, id))
            return StatusCode(StatusCodes.Status403Forbidden,
                new { message = "You need Admin role or an approved, unexpired access request." });

        var password = _crypto.Decrypt(credential.EncryptedPassword, credential.Nonce, credential.Tag);
        return new RevealResponse(credential.Id, credential.Name, credential.TargetSystem, credential.AccountUsername, password);
    }
}
