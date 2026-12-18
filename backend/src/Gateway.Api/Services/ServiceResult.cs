namespace Gateway.Api.Services;

public abstract record ServiceResult<T>
{
    private ServiceResult() { }

    public sealed record Success(T Value) : ServiceResult<T>;
    public sealed record Failure(ServiceError Error, Guid? RequestId = null) : ServiceResult<T>;
}

public enum ServiceError
{
    InvalidRequest,
    InvalidCredentials,
    SessionExpired,
    Forbidden,
    PasswordChangeRequired,
    CsrfInvalid,
    NotFound,
    StateConflict,
    ChatBusy,
    IdempotencyConflict,
    DependencyUnavailable,
    ValidationError
}
