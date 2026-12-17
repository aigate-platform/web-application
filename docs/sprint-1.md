# Контракт первого спринта

В Swagger видны реализованные методы. Ниже зафиксирован план интеграции по публичному OpenAPI 0.2.0. Все имена полей JSON передаются в snake_case.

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

Для публичных маршрутов `/api/v1` сервис возвращает `ServiceResult<T>`. Например, при неверном логине или пароле сервис входа возвращает `new ServiceResult<SessionDto>.Failure(ServiceError.InvalidCredentials)`. Здесь `SessionDto` обозначает будущий DTO сессии.

В контроллере подключить `Gateway.Api.Mappings` и передать результат в `return result.ToActionResult(HttpContext, Ok);`. Для успеха без тела можно передать `_ => NoContent()`. Сервис выбирает причину ошибки, а `ApiErrors` задаёт HTTP-статус, код и безопасный текст. При необходимости передать ID запроса генерации вторым аргументом `Failure`.

Пример ответа при неверных учётных данных

```http
HTTP/1.1 401 Unauthorized
Content-Type: application/json; charset=utf-8
Cache-Control: no-store
X-Trace-Id: trace-001

{"code":"INVALID_CREDENTIALS","message":"Неверный логин или пароль.","trace_id":"trace-001"}
```

При отсутствии сессии возвращается `401 AUTH_REQUIRED`, при истечении — `401 SESSION_EXPIRED`. Для запрета доступа, обязательной смены пароля и неверного CSRF-токена предусмотрены `403 FORBIDDEN`, `403 PASSWORD_CHANGE_REQUIRED` и `403 CSRF_INVALID`. Проверки сессии, прав и CSRF подключаются отдельно.

Для поиска ошибки использовать поле `TraceId` в логах Serilog. В логи запроса можно передавать шаблон маршрута, статус и тип исключения. Исключить значения параметров пути, строки запроса, cookie, заголовки авторизации, тела запросов и сообщения исключений.

Проверить контракт можно командой `dotnet test backend/Gateway.slnx --filter FullyQualifiedName~PublicApiTests`. Контроллер с примерами работает только в тестовом сервере.

## Передача задания на генерацию

В следующем спринте Backend публикует задание в Redis Stream `jobs:generation`. Группа потребителей — `routing-workers`. Единственное поле `payload` содержит JSON в UTF-8 размером до 4096 байт. В него входят UUID запроса и дедлайн UTC. Данные запроса остаются в PostgreSQL.

```json
{"request_id":"780bc128-f5a4-4747-84a8-39f52065b9f4","deadline_at":"2026-12-17T12:10:00Z"}
```

## Проверка сессии на сервере

Вход остаётся анонимным только у действия `POST /api/v1/auth/login` с атрибутом `[AllowAnonymous]`. Остальные контроллеры по умолчанию требуют аутентификацию. Код использует `CurrentUser` из DI после проверки сессии. Права на конкретный объект сервис проверяет отдельно.

Для входа и смены пароля вызови `SessionTokens.Create(userId, out var token)`, сохрани полученную сущность в `db.Sessions`, а после фиксации транзакции вызови `SessionTokens.SetCookie(Response, token, session.ExpiresAt)`. В DTO сессии передай `tokens.CsrfToken(token)`. Для `GET /auth/me` используй токен из проверенной cookie с именем `SessionTokens.CookieName`. Не сохраняй исходные токены в БД или логах. После отзыва сессии при выходе вызови `SessionTokens.ClearCookie(Response)`.

Для браузера нужен HTTPS. Настрой `Session__PublicOrigin` как точный origin интерфейса без завершающего слеша. В Development по умолчанию используется `https://localhost:5173`. Укажи `Session__TrustedProxy` только для фактического IP Nginx C-01. Иначе сервер игнорирует forwarded headers. Для работы после перезапуска укажи `SESSION_HMAC_KEY_FILE` с путём к файлу из 32 случайных байт вне репозитория. При отсутствии файла в Development используется временный ключ. В остальных окружениях ключ обязателен.

Тестовые маршруты входа и выхода в `SessionTests` проверяют только правила доступа. Реальные действия AuthController подключаются отдельно.
