using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SecureVault.Api.Auth;
using SecureVault.Api.Dtos;
using SecureVault.Api.Services;

namespace SecureVault.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/requests")]
public class RequestsController : ControllerBase
{
    private readonly IAccessRequestService _service;

    public RequestsController(IAccessRequestService service) => _service = service;

    // Admins can already reveal everything, so they have no reason to request access
    [Authorize(Roles = "User,Approver")]
    [HttpPost]
    public async Task<ActionResult<AccessRequestResponse>> Create(CreateAccessRequestRequest request)
    {
        var result = await _service.CreateAsync(User.GetUserId(), request);
        return result.Succeeded
            ? CreatedAtAction(nameof(Mine), new { id = result.Value!.Id }, result.Value)
            : ToError(result);
    }

    [Authorize(Roles = "User,Approver")]
    [HttpGet("mine")]
    public async Task<ActionResult<List<AccessRequestResponse>>> Mine() =>
        await _service.GetMineAsync(User.GetUserId());

    [Authorize(Roles = "Approver,Admin")]
    [HttpGet("pending")]
    public async Task<ActionResult<List<AccessRequestResponse>>> Pending() =>
        await _service.GetPendingAsync();

    [Authorize(Roles = "Approver,Admin")]
    [HttpPost("{id:int}/approve")]
    public async Task<ActionResult<AccessRequestResponse>> Approve(int id)
    {
        var result = await _service.ApproveAsync(User.GetUserId(), id);
        return result.Succeeded ? result.Value! : ToError(result);
    }

    [Authorize(Roles = "Approver,Admin")]
    [HttpPost("{id:int}/reject")]
    public async Task<ActionResult<AccessRequestResponse>> Reject(int id)
    {
        var result = await _service.RejectAsync(User.GetUserId(), id);
        return result.Succeeded ? result.Value! : ToError(result);
    }

    private ObjectResult ToError<T>(ServiceResult<T> result)
    {
        var status = result.Error switch
        {
            ServiceError.NotFound => StatusCodes.Status404NotFound,
            ServiceError.Forbidden => StatusCodes.Status403Forbidden,
            ServiceError.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };
        return Problem(detail: result.Message, statusCode: status);
    }
}
