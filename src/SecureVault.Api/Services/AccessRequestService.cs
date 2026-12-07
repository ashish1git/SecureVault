using Microsoft.EntityFrameworkCore;
using SecureVault.Api.Dtos;
using SecureVault.Core.Auditing;
using SecureVault.Core.Data;
using SecureVault.Core.Entities;
using SecureVault.Core.Enums;

namespace SecureVault.Api.Services;

public interface IAccessRequestService
{
    Task<ServiceResult<AccessRequestResponse>> CreateAsync(int userId, CreateAccessRequestRequest request);
    Task<List<AccessRequestResponse>> GetMineAsync(int userId);
    Task<List<AccessRequestResponse>> GetPendingAsync();
    Task<ServiceResult<AccessRequestResponse>> ApproveAsync(int approverId, int requestId);
    Task<ServiceResult<AccessRequestResponse>> RejectAsync(int approverId, int requestId);
}

/// <summary>Business rules of the approval workflow. Controllers only translate HTTP to and from this.</summary>
public class AccessRequestService : IAccessRequestService
{
    private readonly SecureVaultDbContext _db;
    private readonly IAuditService _audit;

    public AccessRequestService(SecureVaultDbContext db, IAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<ServiceResult<AccessRequestResponse>> CreateAsync(int userId, CreateAccessRequestRequest request)
    {
        var credential = await _db.Credentials.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.CredentialId);
        if (credential is null)
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.NotFound, "Credential not found.");

        var now = DateTime.UtcNow;
        var alreadyOpen = await _db.AccessRequests.AnyAsync(r =>
            r.CredentialId == request.CredentialId && r.RequestedById == userId &&
            (r.Status == RequestStatus.Pending ||
             (r.Status == RequestStatus.Approved && r.ExpiresAt != null && r.ExpiresAt > now)));
        if (alreadyOpen)
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.Conflict,
                "You already have a pending or active request for this credential.");

        var entity = new AccessRequest
        {
            CredentialId = request.CredentialId,
            RequestedById = userId,
            Reason = request.Reason,
            DurationMinutes = request.DurationMinutes,
            Status = RequestStatus.Pending
        };
        _db.AccessRequests.Add(entity);
        await _db.SaveChangesAsync();

        await _audit.LogAsync(userId, AuditActions.RequestCreated, "AccessRequest", entity.Id,
            $"Requested '{credential.Name}' (credential {credential.Id}) for {request.DurationMinutes} min. Reason: {request.Reason}");

        return ServiceResult<AccessRequestResponse>.Ok(await GetOneAsync(entity.Id));
    }

    public Task<List<AccessRequestResponse>> GetMineAsync(int userId) =>
        Project(_db.AccessRequests.Where(r => r.RequestedById == userId)).ToListAsync();

    public Task<List<AccessRequestResponse>> GetPendingAsync() =>
        Project(_db.AccessRequests.Where(r => r.Status == RequestStatus.Pending)).ToListAsync();

    public Task<ServiceResult<AccessRequestResponse>> ApproveAsync(int approverId, int requestId) =>
        DecideAsync(approverId, requestId, approve: true);

    public Task<ServiceResult<AccessRequestResponse>> RejectAsync(int approverId, int requestId) =>
        DecideAsync(approverId, requestId, approve: false);

    private async Task<ServiceResult<AccessRequestResponse>> DecideAsync(int deciderId, int requestId, bool approve)
    {
        var request = await _db.AccessRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == requestId);
        if (request is null)
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.NotFound, "Request not found.");

        // Separation of duties: nobody decides their own request, whatever their role
        if (request.RequestedById == deciderId)
        {
            await _audit.LogAsync(deciderId, AuditActions.ApprovalDenied, "AccessRequest", requestId,
                "Tried to decide their own request.");
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.Forbidden,
                "You cannot approve or reject your own request.");
        }

        if (request.Status != RequestStatus.Pending)
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.Conflict,
                $"Request is already {request.Status}.");

        // One atomic UPDATE ... WHERE Status = 'Pending'. If two approvers click at once, only one wins.
        var now = DateTime.UtcNow;
        var rows = approve
            ? await _db.AccessRequests
                .Where(r => r.Id == requestId && r.Status == RequestStatus.Pending)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(r => r.Status, RequestStatus.Approved)
                    .SetProperty(r => r.ApprovedById, deciderId)
                    .SetProperty(r => r.ApprovedAt, now)
                    .SetProperty(r => r.ExpiresAt, now.AddMinutes(request.DurationMinutes)))
            : await _db.AccessRequests
                .Where(r => r.Id == requestId && r.Status == RequestStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RequestStatus.Rejected));

        if (rows == 0)
            return ServiceResult<AccessRequestResponse>.Fail(ServiceError.Conflict, "Request was already decided.");

        await _audit.LogAsync(deciderId, approve ? AuditActions.RequestApproved : AuditActions.RequestRejected,
            "AccessRequest", requestId,
            approve
                ? $"Approved for user {request.RequestedById}, credential {request.CredentialId}, until {now.AddMinutes(request.DurationMinutes):u}."
                : $"Rejected request from user {request.RequestedById} for credential {request.CredentialId}.");

        return ServiceResult<AccessRequestResponse>.Ok(await GetOneAsync(requestId));
    }

    private async Task<AccessRequestResponse> GetOneAsync(int id) =>
        await Project(_db.AccessRequests.Where(r => r.Id == id)).FirstAsync();

    private static IQueryable<AccessRequestResponse> Project(IQueryable<AccessRequest> query) =>
        query.AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new AccessRequestResponse(
                r.Id, r.CredentialId, r.Credential!.Name, r.RequestedById, r.RequestedBy!.Username,
                r.Reason, r.DurationMinutes, r.Status.ToString(), r.ApprovedById, r.ApprovedAt, r.ExpiresAt, r.CreatedAt));
}
