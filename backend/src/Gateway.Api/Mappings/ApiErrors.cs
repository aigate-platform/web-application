using Gateway.Api.Contracts;
using Gateway.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Gateway.Api.Mappings;

public static class ApiErrors
{
    public static IActionResult ToActionResult<T>(
        this ServiceResult<T> result, HttpContext context, Func<T, IActionResult> onSuccess) =>
        result switch
        {
            ServiceResult<T>.Success success => onSuccess(success.Value),
            ServiceResult<T>.Failure failure => FromService(failure.Error).Result(context, failure.RequestId),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };

    internal static ErrorDefinition FromService(ServiceError error) => error switch
    {
        ServiceError.InvalidRequest => FromStatus(400),
        ServiceError.InvalidCredentials => new(401, "INVALID_CREDENTIALS", "Неверный логин или пароль."),
        ServiceError.SessionExpired => new(401, "SESSION_EXPIRED", "Сессия истекла. Войдите снова."),
        ServiceError.InvitationExpired => new(410, "INVITATION_EXPIRED", "Ссылка-приглашение истекла или отозвана."),
        ServiceError.Forbidden => FromStatus(403),
        ServiceError.PasswordChangeRequired => new(403, "PASSWORD_CHANGE_REQUIRED", "Необходимо сменить пароль."),
        ServiceError.CsrfInvalid => new(403, "CSRF_INVALID", "Обновите страницу и повторите действие."),
        ServiceError.NotFound => FromStatus(404),
        ServiceError.StateConflict => FromStatus(409),
        ServiceError.ChatBusy => new(409, "CHAT_BUSY", "В чате уже выполняется запрос."),
        ServiceError.IdempotencyConflict => new(409, "IDEMPOTENCY_CONFLICT", "Ключ уже использован для другого запроса."),
        ServiceError.DependencyUnavailable => FromStatus(503),
        ServiceError.ValidationError => FromStatus(422),
        _ => throw new ArgumentOutOfRangeException(nameof(error))
    };

    internal static ErrorDefinition FromStatus(int status) => status switch
    {
        400 => new(status, "INVALID_REQUEST", "Некорректный запрос."),
        401 => new(status, "AUTH_REQUIRED", "Войдите в систему."),
        403 => new(status, "FORBIDDEN", "Недостаточно прав."),
        404 => new(status, "NOT_FOUND", "Ресурс не найден."),
        405 => new(status, "METHOD_NOT_ALLOWED", "Метод не поддерживается."),
        409 => new(status, "STATE_CONFLICT", "Состояние изменилось. Обновите данные."),
        410 => new(status, "GONE", "Срок хранения данных истёк."),
        413 => new(status, "REQUEST_TOO_LARGE", "Превышен размер запроса."),
        415 => new(status, "UNSUPPORTED_MEDIA_TYPE", "Формат данных не поддерживается."),
        422 => new(status, "VALIDATION_ERROR", "Проверьте введённые данные."),
        429 => new(status, "RATE_LIMITED", "Слишком много запросов. Повторите позже."),
        503 => new(status, "SERVICE_UNAVAILABLE", "Сервис временно недоступен."),
        504 => new(status, "DEADLINE_EXCEEDED", "Время ожидания истекло."),
        >= 500 => new(status, "INTERNAL_ERROR", "Внутренняя ошибка сервера."),
        _ => new(status, "REQUEST_FAILED", "Не удалось выполнить запрос.")
    };

    internal sealed record ErrorDefinition(int Status, string Code, string Message)
    {
        public JsonResult Result(HttpContext context, Guid? requestId = null) =>
            new(new ApiError(Code, Message, context.TraceIdentifier, requestId)) { StatusCode = Status };

        public Task WriteAsync(HttpContext context)
        {
            context.Response.StatusCode = Status;
            return context.Response.WriteAsJsonAsync(
                new ApiError(Code, Message, context.TraceIdentifier), context.RequestAborted);
        }
    }
}
