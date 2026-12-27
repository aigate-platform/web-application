# Контрактные сценарии LK-15A

Источник: карточка №404; `docs/api/public-api.yaml`, `FR-AUTH-001`, `FR-AUTH-005–009`, `NFR-SEC-001`, `SC-01`, `IT-01`, `IT-19`, `IT-40` из документации проекта. Для проверки ролей здесь достаточно разделения пользователь/администратор и заблокированной сессии; остальное относится к другим задачам.

Актуальная конфигурация стенда, реальные тестовые учётные записи и готовность LK-01: не подтверждены. Все сценарии ниже — **ожидаемые** результаты. Статус «не запускался на стенде» не является дефектом.

## Сценарии

| № | Предусловие и шаги | Ожидается | Фикстуры |
|---|---|---|---|
| S01 | Обычная активная учётная запись. Отправить вход с её тестовыми данными, затем GET `/auth/me`. | 200 на обоих шагах; срок действия не обновляется; возвращается тот же пользователь и CSRF. Cookie: Secure, HttpOnly, SameSite=Lax, Path=/, без Domain, срок 7 дней. | `login-ok`, `me-ok` |
| S02 | Войти с неправильным паролем; отдельно — заранее заблокированным аккаунтом. | 401 `INVALID_CREDENTIALS`; для заблокированного входа 403 `FORBIDDEN` в синтетическом mock; действующая cookie не выдаётся. | `login-bad-password`, `login-blocked` |
| S03 | GET `/auth/me` без cookie, с неизвестной cookie и подставным X-Actor-Id без cookie. | 401 `AUTH_REQUIRED`; никакой учётной записи в ответе. | `me-no-session`, `me-invalid-cookie`, `me-forged-actor` |
| S04 | Установить тестовые часы: за секунду до 7 дней и ровно через 7 дней от входа. GET `/auth/me` на обеих границах. | Сначала 200, без продления срока; на границе 401 `SESSION_EXPIRED`. Повторный вход обязателен. | `me-before-expiry`, `me-expired` |
| S05 | В изолированной тестовой базе отозвать сессию либо заблокировать/удалить пользователя, затем вызвать API с предыдущей cookie. | 401 `AUTH_REQUIRED`; старый доступ не восстанавливается после разблокировки, нужен новый вход. | `me-revoked` |
| S06 | Первый вход с временным паролем. Вызвать `/auth/me`, `/chats`; в отдельном прогоне выбрать выход. | Сессия содержит `must_change_password=true`; профиль 200, чаты 403 `PASSWORD_CHANGE_REQUIRED`; выход разрешён (204 с очисткой cookie). | `login-first`, `me-first`, `chats-first-denied`, `logout-first` |
| S07 | После первоначального входа сменить пароль: отдельно неверный текущий, слишком короткий новый, затем правильный новый. | 401 `INVALID_CREDENTIALS`, 422 `VALIDATION_ERROR` в синтетическом mock, затем 200 и новая cookie и CSRF; флаг обязательной смены false. Неверные варианты не меняют пароль. | `password-wrong-current`, `password-short`, `password-ok` |
| S08 | После S07 повторить `/auth/me` со старой cookie, отправить старый CSRF с новой cookie; затем использовать новый сеанс. | Старый сеанс 401, старый CSRF 403 `CSRF_INVALID`, новая сессия 200. | `old-session-after-password`, `old-csrf-new-session`, `me-after-password` |
| S09 | Вызвать GET `/chats` с действующей cookie без CSRF; от обычного пользователя GET `/admin/users`. | Чаты 200 без CSRF; административный маршрут 403 `FORBIDDEN`. | `chats-ok`, `admin-user-denied` |
| S10 | POST `/auth/login` без Origin, с `null`, другим доменом, HTTP вместо HTTPS. Сравнить с верным Origin. | Каждый недоверенный Origin 403 `FORBIDDEN`; вход с верным Origin и данными допускается. | `login-missing-origin`, `login-null-origin`, `login-http-origin`, `login-other-origin`, `login-ok` |
| S11 | POST `/chats` без сессии; с действующей сессией без CSRF, с неверным и с токеном другой сессии. | Без сессии 401; с неверным/отсутствующим CSRF 403 `CSRF_INVALID`. В базе не появляется новый чат. | `create-no-session`, `create-no-csrf`, `create-bad-csrf`, `create-other-session-csrf` |
| S12 | POST `/chats` с валидной cookie и CSRF, но без Origin/с чужим Origin. После двух ошибок повторить с правильным Origin. | 403 `FORBIDDEN` в обоих негативных случаях; только корректный запрос даёт 201. В списке один созданный чат. | `create-no-origin`, `create-other-origin`, `create-ok` |
| S13 | В отдельном обычном сеансе вызвать `/auth/logout` без CSRF, затем с правильным токеном. Повторить `/auth/me` со старой cookie. | Первый вызов 403, сессия остаётся; следующий 204 без тела, cookie очистилась; повторное использование 401. | `logout-no-csrf`, `logout-ok`, `me-after-logout` |
| S14 | Синтетически вернуть общие API-ошибки на соответствующих маршрутах. | Статус совпадает с контрактом; `code`, безопасное `message`, `trace_id` совпадает с X-Trace-Id, `Cache-Control: no-store`; нет stack trace/секретов. Не требует реального отказа серверов или превышения лимита. | `login-bad-json`, `resource-not-found`, `conflict-state`, `invite-gone`, `request-too-large`, `file-unsupported`, `login-rate-limit`, `service-error`, `service-unavailable`, `service-timeout` |
| S15 | В Frontend имитировать успешный вход, reload, истечение, ошибку сети и выход. | Пароли и CSRF не попадают в URL, localStorage или query cache; CSRF хранится в памяти; при истечении — вход, при сбое сети — состояние ошибки, а не ложный выход. | `login-ok`, `me-ok`, `me-expired`, `logout-ok`, S14; сетевой сбой моделируется транспортом, это не HTTP-ответ. |

## Существующие проверки: не писать их повторно

| В репозитории | Что проверяют |
|---|---|
| `backend/tests/Gateway.Tests/Integration/SessionTests.cs` | `SevenDaysAreAbsoluteAndCookieIsSecure`, `OnlyVerifiedSessionsSupplyClaimsAndRoles`, `AccountAndSessionAreRecheckedOnEveryRequest`, `InitialPasswordLimitsAccessToThreeOperations`, `LoginRequiresOriginAndMutationsRequireSessionBoundCsrf` — серверные правила на тестовом хосте. |
| `backend/tests/Gateway.Tests/Integration/PublicApiTests.cs` | Общий формат ошибок, no-store, корреляция Trace ID, безопасное логирование; проверка middleware, не пользовательский end-to-end. |
| `frontend/tests/unit/auth.test.ts`, `frontend/tests/unit/csrf.test.ts` | Состояние входа/выхода, восстановление, истечение, ротация CSRF и ошибочные состояния на mock. |
| `frontend/docs/C-01_Web_UI/fixtures/http-cases.json` | Уже существующие фикстуры чатов/генерации. Не дублируем бизнес-сценарии генерации. |

Проверка тестового окружения: получить у ответственного URL/доступ, проверить готовность LK-01 и выбранной версии. На стенде выполнять шаги только в тестовом пространстве с отдельными аккаунтами. Для времени использовать управляемые тестовые часы; для проверки отзыва — отдельную тестовую запись. HTTP-ответы и логи сохранять с удалёнными cookie, токенами и паролями.

## Результаты

- Контрактные синтетические примеры: проверки валидатором `46/46` (локально, `docs/api/public-api.yaml` из main).
- Существующие тесты Frontend: `npm test -- tests/unit/auth.test.ts tests/unit/csrf.test.ts tests/contract/client.types.test.ts` — 3 файла, 22/22, локально. Новые HTTP-фикстуры не подключены к этому набору тестов.
- Фактические стендовые сценарии S01–S15: не запускались, ожидают окружения.
- QA не исправляет серверный middleware. При расхождении составить дефект: версия, сценарий, ожидаемый/фактический результат, статус, обезличенный trace_id. Не менять ожидаемый результат под поведение реализации.
