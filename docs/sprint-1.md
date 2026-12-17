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

## Передача задания на генерацию

В следующем спринте Backend публикует задание в Redis Stream `jobs:generation`. Группа потребителей — `routing-workers`. Единственное поле `payload` содержит JSON в UTF-8 размером до 4096 байт. В него входят UUID запроса и дедлайн UTC. Данные запроса остаются в PostgreSQL.

```json
{"request_id":"780bc128-f5a4-4747-84a8-39f52065b9f4","deadline_at":"2026-12-17T12:10:00Z"}
```
