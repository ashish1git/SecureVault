using SecureVault.WinForms.Api;

namespace SecureVault.WinForms.Forms;

// Display shapes for the grids. The API sends UTC times without a "Z", so we mark them as UTC and show local time.
internal static class Fmt
{
    public static string Local(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("g");
    public static string Local(DateTime? utc) => utc is null ? "" : Local(utc.Value);
}

internal sealed class CredentialRow
{
    public CredentialRow(CredentialItem c)
    {
        Id = c.Id; Name = c.Name; TargetSystem = c.TargetSystem; Account = c.AccountUsername; Created = Fmt.Local(c.CreatedAt);
    }
    public int Id { get; }
    public string Name { get; }
    public string TargetSystem { get; }
    public string Account { get; }
    public string Created { get; }
}

internal sealed class RequestRow
{
    public RequestRow(AccessRequestItem r)
    {
        Id = r.Id; CredentialName = r.CredentialName; RequestedBy = r.RequestedByUsername; Reason = r.Reason;
        Minutes = r.DurationMinutes; Status = r.Status; Requested = Fmt.Local(r.CreatedAt); Expires = Fmt.Local(r.ExpiresAt);
    }
    public int Id { get; }
    public string CredentialName { get; }
    public string RequestedBy { get; }
    public string Reason { get; }
    public int Minutes { get; }
    public string Status { get; }
    public string Requested { get; }
    public string Expires { get; }
}
