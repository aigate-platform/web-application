# Контракт первого спринта

В Swagger видны реализованные методы. Имена полей JSON передаются в snake_case.

## Вход и сессия

| Запрос | Что передаёт React | Успех |
|---|---|---|
| `POST /api/v1/auth/login` | `login`, `password` | 200, сессия и cookie |
| `GET /api/v1/auth/me` | Cookie сессии | 200, текущая сессия |
| `POST /api/v1/auth/password` | `current_password`, `new_password` от 12 символов | 200, новая сессия и CSRF-токен. Старые сессии отозваны |
| `POST /api/v1/auth/logout` | Cookie сессии | 204, текущая сессия отозвана, cookie очищена |

Для входа сервер проверяет Origin. При смене пароля и выходе клиент также передаёт `X-CSRF-Token`. Cookie `__Host-gateway_session` имеет атрибуты `Secure`, `HttpOnly`, `SameSite=Lax`, `Path=/` без Domain. Для проверки входа в браузере нужен HTTPS. Текущий HTTP-стенд проверяет только доступность API и БД.

Ответ сессии содержит `account`, `csrf_token` и `expires_at`. У аккаунта есть поля `user_id`, `login`, `display_name`, `role`, `is_primary_admin`, `status`, `must_change_password`, `created_at`, `blocked_at`. Если `must_change_password=true`, React открывает смену пароля. До смены сервер разрешает только просмотр своей сессии, смену пароля и выход.

Ошибка содержит `code`, `message`, `trace_id` и при наличии `request_id`. Клиент показывает безопасное сообщение и сохраняет идентификатор трассировки для разбора ошибки.

## Как вернуть ошибку из контроллера

Для публичных маршрутов `/api/v1` можно вернуть из сервиса `ServiceResult<T>`. Например, при отсутствии пользователя метод `AccountService.GetAsync` возвращает `new ServiceResult<AccountProfile>.Failure(ServiceError.NotFound)`. При неверном логине или пароле `AuthController` использует `ApiErrors.FromService(ServiceError.InvalidCredentials)`.

В контроллере подключить `Gateway.Api.Mappings` и передать результат в `return result.ToActionResult(HttpContext, Ok);`. Для успеха без тела можно передать `_ => NoContent()`. Сервис выбирает причину ошибки, а `ApiErrors` задаёт HTTP-статус, код и безопасный текст. При необходимости передать ID запроса генерации вторым аргументом `Failure`.

Пример ответа при неверных учётных данных

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/json; charset=utf-8
Cache-Control: no-store
X-Trace-Id: trace-001

{"code":"INVALID_CREDENTIALS","message":"Неверный логин или пароль.","trace_id":"trace-001"}
```

При отсутствии сессии возвращается `401 AUTH_REQUIRED`, при истечении — `401 SESSION_EXPIRED`. Для запрета доступа, обязательной смены пароля и неверного CSRF-токена предусмотрены `403 FORBIDDEN`, `403 PASSWORD_CHANGE_REQUIRED` и `403 CSRF_INVALID`. Проверки сессии, прав и CSRF подключены к публичному API.

Для поиска ошибки использовать поле `TraceId` в логах Serilog. В логи запроса можно передавать шаблон маршрута, статус и тип исключения. Исключить значения параметров пути, строки запроса, cookie, заголовки авторизации, тела запросов и сообщения исключений.

Проверить контракт можно командой `dotnet test backend/Gateway.slnx --filter FullyQualifiedName~PublicApiTests`. Контроллер с примерами работает только в тестовом сервере.

## Передача задания на генерацию

Backend публикует задание в Redis Stream `jobs:generation`. Группа потребителей — `routing-workers`. Единственное поле `payload` содержит JSON в UTF-8 размером до 4096 байт. В него входят UUID запроса и дедлайн UTC. Данные запроса остаются в PostgreSQL.

```json
{"request_id":"780bc128-f5a4-4747-84a8-39f52065b9f4","deadline_at":"2026-12-17T12:10:00Z"}
```

## Проверка сессии на сервере

Вход остаётся анонимным только у действия `POST /api/v1/auth/login` с атрибутом `[AllowAnonymous]`. Остальные контроллеры по умолчанию требуют аутентификацию. Код использует `CurrentUser` из DI после проверки сессии. Права на конкретный объект сервис проверяет отдельно.

Для входа и смены пароля вызови `SessionTokens.Create(userId, out var token)`, сохрани полученную сущность в `db.Sessions`, а после фиксации транзакции вызови `SessionTokens.SetCookie(Response, token, session.ExpiresAt)`. В DTO сессии передай `tokens.CsrfToken(token)`. Для `GET /auth/me` используй токен из проверенной cookie с именем `SessionTokens.CookieName`. Не сохраняй исходные токены в БД или логах. После отзыва сессии при выходе вызови `SessionTokens.ClearCookie(Response)`.

Для браузера нужен HTTPS. Настрой `Session__PublicOrigin` как точный origin интерфейса без завершающего слеша. В Development по умолчанию используется `https://localhost:5173`. Укажи `Session__TrustedProxy` только для фактического IP Nginx C-01. Иначе сервер игнорирует forwarded headers. Для работы после перезапуска укажи `SESSION_HMAC_KEY_FILE` с путём к файлу из 32 случайных байт вне репозитория. При отсутствии файла в Development используется временный ключ. В остальных окружениях ключ обязателен.

По умолчанию один экземпляр API принимает до 10 попыток входа с IP за минуту. При превышении лимита возвращается `429 RATE_LIMITED`. Настройка — `Session__LoginAttemptsPerMinute`. Для Docker Compose параметры в `.env` называются `SESSION_PUBLIC_ORIGIN`, `SESSION_TRUSTED_PROXY` и `SESSION_LOGIN_ATTEMPTS_PER_MINUTE`.

## Локальная проверка по HTTPS

Открой отдельный терминал PowerShell 7.4+ в корне репозитория. Для запуска нужен действующий сертификат разработки .NET для localhost. Команда `dotnet dev-certs https --check` проверяет его наличие. Если проверка не прошла, сначала настрой сертификат.

```powershell
pwsh -File ./Seed-Qa.ps1
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Session__PublicOrigin = 'https://localhost:7443'
$env:Database__Host = '127.0.0.1'
$env:Database__Name = 'gateway_lk14'
$env:Database__Port = '55414'
$env:Database__User = 'gateway_backend'
$env:Database__Password = [Convert]::ToHexString([IO.File]::ReadAllBytes((Resolve-Path .secrets/lk14/runtime).Path))
try {
    dotnet run --no-launch-profile --project backend/src/Gateway.Api -- --urls https://localhost:7443
} finally {
    Remove-Item Env:Database__Password
}
```

Для [тестовых аккаунтов](qa/LK-14A/README.md) пароль формируется по схеме `QA-only-{login}-14!`, где `{login}` заменяется логином. Используй эти данные только в изолированной локальной БД. Для проверки возьми `qa_user` и `qa_outside` в разных сессиях. Передавай `Origin: https://localhost:7443`, сохраняй cookie после входа и передавай `X-CSRF-Token` при изменениях. После смены пароля используй новую cookie и новый токен.

## Проекты, чаты и приглашения

Все пути ниже начинаются с `/api/v1`. У списков есть параметры `limit` от 1 до 100 и `cursor` со значением `next_cursor` предыдущей страницы.

1. Создай проект через `POST /projects` с телом `{"title":"Практика"}`. Владелец видит его в `GET /projects`. Другой пользователь до вступления получает `404` на `GET /projects/{id}`.
2. От имени владельца вызови `POST /projects/{id}/invitations` с телом `{"role":"editor","ttl_seconds":3600}`. Доступны роли `editor` и `viewer`, сроки 3600, 86400 и 604800 секунд. Только при создании возвращается `invite_url`. Список доступен владельцу через `GET /projects/{id}/invitations`.
3. Ссылка имеет вид `/invite#<token>` на домене интерфейса. После входа второго пользователя передай часть после `#` в JSON `{"token":"..."}` через `POST /invitations/accept`. Не записывай ссылку в логи. Повторное принятие сохраняет текущую роль и возвращает `already_member=true`.
4. Редактор может переименовать проект через `PATCH /projects/{id}` и создать чат через `POST /chats` с полями `title` и `project_id`. Для личного чата передавай только `title`. Чаты проекта выбираются через `GET /chats?project_id={id}`.
5. Проверь `GET /projects/{id}/members`. Владелец меняет роль через `PATCH /projects/{id}/members/{user_id}` с телом `{"role":"viewer"}`. После этого запись в чат запрещена (`403`). После `DELETE /projects/{id}/members/{user_id}` бывший участник получает `404` при чтении чата.
6. Отзыв ссылки через `DELETE /projects/{id}/invitations/{invite_id}` запрещает новые вступления. Отозванная или просроченная ссылка возвращает `410 INVITATION_EXPIRED`. Уже вступившие пользователи остаются в проекте. Удаление самого проекта через `DELETE /projects/{id}` доступно владельцу и сразу скрывает чаты.
