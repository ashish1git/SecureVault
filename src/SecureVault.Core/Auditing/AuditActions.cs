namespace SecureVault.Core.Auditing;

public static class AuditActions
{
    public const string LoginSuccess = "LoginSuccess";
    public const string LoginFailed = "LoginFailed";
    public const string CredentialCreated = "CredentialCreated";
    public const string CredentialUpdated = "CredentialUpdated";
    public const string CredentialDeleted = "CredentialDeleted";
    public const string RequestCreated = "RequestCreated";
    public const string RequestApproved = "RequestApproved";
    public const string RequestRejected = "RequestRejected";
    public const string AccessExpired = "AccessExpired";
    public const string ApprovalDenied = "ApprovalDenied";
    public const string RevealAllowed = "RevealAllowed";
    public const string RevealDenied = "RevealDenied";
}
