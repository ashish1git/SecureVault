namespace SecureVault.Api.Services;

public enum ServiceError { None, NotFound, Forbidden, Conflict }

/// <summary>Lets a service report an expected failure without throwing. The controller maps it to an HTTP status.</summary>
public record ServiceResult<T>(T? Value, ServiceError Error = ServiceError.None, string? Message = null)
{
    public bool Succeeded => Error == ServiceError.None;
    public static ServiceResult<T> Ok(T value) => new(value);
    public static ServiceResult<T> Fail(ServiceError error, string message) => new(default, error, message);
}
