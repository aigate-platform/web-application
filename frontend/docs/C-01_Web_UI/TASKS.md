# Задачи реализации

Исполняйте по одному пакету. Порядок ниже — рабочая декомпозиция, не новые FR. Зависимости означают готовый интерфейс/реализацию для интеграции; отдельные компоненты допускается разрабатывать параллельно через mocks. Связи FR/API/IT получены из исходных групп; тестовая релевантность не доказывает покрытие. Последний пакет проверяет оставшиеся требования и операции.

| Пакет | Зависит от | Состояние |
|---|---|---|
| [C01-W01](#c01-w01) — Каркас, авторизация и Nginx | — | Не начат |
| [C01-W02](#c01-w02) — Чаты и генерация | C01-W01 | Не начат |
| [C01-W03](#c01-w03) — Проекты и приглашения | C01-W01 | Не начат |
| [C01-W04](#c01-w04) — Файлы, скиллы, знания | C01-W01, C01-W02 | Не начат |
| [C01-W05](#c01-w05) — Настройки, пользователи и ИБ | C01-W01 | Не начат |
| [C01-W06](#c01-w06) — Проверки и выпуск | C01-W02, C01-W03, C01-W04, C01-W05 | Не начат |

<a id="c01-w01"></a>
## C01-W01. Каркас, авторизация и Nginx

**Реализация:** Создать состояние авторизации, экран первого входа и обязательной смены пароля; Nginx проксирует только публичные маршруты. Проверить cookie и CSRF по YAML.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w01).

**Критерий выполнения:** Первый вход и сброс, роль administrator, 7-дневная сессия; запрещённые разделы скрыты, прямой API всё равно проверяет Backend.

**Собственные FR:** —

**Смежные FR (начать с):** [FR-AUTH-001](01_Функциональные_требования.md#fr-auth-001), [FR-AUTH-002](01_Функциональные_требования.md#fr-auth-002), [FR-AUTH-003](01_Функциональные_требования.md#fr-auth-003), [FR-AUTH-004](01_Функциональные_требования.md#fr-auth-004), [FR-AUTH-005](01_Функциональные_требования.md#fr-auth-005), [FR-AUTH-006](01_Функциональные_требования.md#fr-auth-006). Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-01](09_Интеграционные_тесты.md#it-01), [IT-19](09_Интеграционные_тесты.md#it-19), [IT-40](09_Интеграционные_тесты.md#it-40). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-01](02_Ключевые_сценарии.md#sc-01), [SC-02](02_Ключевые_сценарии.md#sc-02), [SC-14](02_Ключевые_сценарии.md#sc-14), [SC-16](02_Ключевые_сценарии.md#sc-16), [SC-17](02_Ключевые_сценарии.md#sc-17)

**Операции:** [POST /auth/login](05_Межсервисные_API_контракты.md#op-public-api-login) (клиент), [GET /auth/me](05_Межсервисные_API_контракты.md#op-public-api-getme) (клиент), [POST /auth/password](05_Межсервисные_API_контракты.md#op-public-api-changepassword) (клиент), [POST /auth/logout](05_Межсервисные_API_контракты.md#op-public-api-logout) (клиент), [GET /admin/users](05_Межсервисные_API_контракты.md#op-public-api-listusers) (клиент), [POST /admin/users](05_Межсервисные_API_контракты.md#op-public-api-createuser) (клиент), [GET /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-getuser) (клиент), [PATCH /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-updateuser) (клиент), [DELETE /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteuser) (клиент), [POST /admin/users/{id}/reset-password](05_Межсервисные_API_контракты.md#op-public-api-resetuserpassword) (клиент), [POST /security/users/{id}/block](05_Межсервисные_API_контракты.md#op-public-api-blockuser) (клиент), [POST /security/users/{id}/unblock](05_Межсервисные_API_контракты.md#op-public-api-unblockuser) (клиент)

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.

<a id="c01-w02"></a>
## C01-W02. Чаты и генерация

**Реализация:** Реализовать состояние генерации отдельно для каждого чата: блокировать отправку сразу, сохранять Idempotency-Key для неопределённого результата той же отправки, опрашивать статус каждые 2 с до terminal или отзыва доступа. После reload использовать active_request_id.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w02).

**Критерий выполнения:** Двойной click и refresh не запускают второй запрос; CHAT_BUSY 409; после отзыва доступа polling прекращён.

**Собственные FR:** —

**Смежные FR (начать с):** [FR-CHAT-001](01_Функциональные_требования.md#fr-chat-001), [FR-CHAT-002](01_Функциональные_требования.md#fr-chat-002), [FR-CHAT-003](01_Функциональные_требования.md#fr-chat-003), [FR-CHAT-004](01_Функциональные_требования.md#fr-chat-004), [FR-CHAT-005](01_Функциональные_требования.md#fr-chat-005), [FR-CHAT-006](01_Функциональные_требования.md#fr-chat-006). Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-11](09_Интеграционные_тесты.md#it-11), [IT-22](09_Интеграционные_тесты.md#it-22), [IT-27](09_Интеграционные_тесты.md#it-27), [IT-41](09_Интеграционные_тесты.md#it-41), [IT-47](09_Интеграционные_тесты.md#it-47). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-03](02_Ключевые_сценарии.md#sc-03), [SC-05](02_Ключевые_сценарии.md#sc-05), [SC-05A](02_Ключевые_сценарии.md#sc-05a), [SC-11](02_Ключевые_сценарии.md#sc-11), [SC-13](02_Ключевые_сценарии.md#sc-13), [SC-15](02_Ключевые_сценарии.md#sc-15), [SC-16](02_Ключевые_сценарии.md#sc-16)

**Операции:** [GET /chats](05_Межсервисные_API_контракты.md#op-public-api-listchats) (клиент), [POST /chats](05_Межсервисные_API_контракты.md#op-public-api-createchat) (клиент), [GET /chats/search](05_Межсервисные_API_контракты.md#op-public-api-searchchats) (клиент), [GET /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-getchat) (клиент), [PATCH /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-renamechat) (клиент), [DELETE /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-deletechat) (клиент), [GET /chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-listmessages) (клиент), [POST /chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-sendmessage) (клиент), [GET /requests/{id}](05_Межсервисные_API_контракты.md#op-public-api-getrequest) (клиент), [GET /admin/chats](05_Межсервисные_API_контракты.md#op-public-api-listadminchats) (клиент), [GET /admin/chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-getadminchat) (клиент), [GET /admin/chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-getadminmessages) (клиент)

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.

<a id="c01-w03"></a>
## C01-W03. Проекты и приглашения

**Реализация:** Роли и приглашения реализовать по контракту; принятие приглашения после авторизации. Не определять владельца по отображаемому имени.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w03).

**Критерий выполнения:** Все разрешённые действия и запреты по матрице, повторный invite не меняет роль.

**Собственные FR:** —

**Смежные FR (начать с):** [FR-PROJ-001](01_Функциональные_требования.md#fr-proj-001), [FR-PROJ-002](01_Функциональные_требования.md#fr-proj-002), [FR-PROJ-003](01_Функциональные_требования.md#fr-proj-003), [FR-PROJ-004](01_Функциональные_требования.md#fr-proj-004), [FR-PROJ-005](01_Функциональные_требования.md#fr-proj-005), [FR-PROJ-006](01_Функциональные_требования.md#fr-proj-006). Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-02](09_Интеграционные_тесты.md#it-02), [IT-16](09_Интеграционные_тесты.md#it-16), [IT-20](09_Интеграционные_тесты.md#it-20), [IT-25](09_Интеграционные_тесты.md#it-25), [IT-41](09_Интеграционные_тесты.md#it-41). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-04](02_Ключевые_сценарии.md#sc-04), [SC-05](02_Ключевые_сценарии.md#sc-05), [SC-16](02_Ключевые_сценарии.md#sc-16)

**Операции:** [GET /projects](05_Межсервисные_API_контракты.md#op-public-api-listprojects) (клиент), [POST /projects](05_Межсервисные_API_контракты.md#op-public-api-createproject) (клиент), [GET /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-getproject) (клиент), [PATCH /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-renameproject) (клиент), [DELETE /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteproject) (клиент), [GET /projects/{id}/members](05_Межсервисные_API_контракты.md#op-public-api-listmembers) (клиент), [PATCH /projects/{id}/members/{user_id}](05_Межсервисные_API_контракты.md#op-public-api-changememberrole) (клиент), [DELETE /projects/{id}/members/{user_id}](05_Межсервисные_API_контракты.md#op-public-api-removemember) (клиент), [GET /projects/{id}/invitations](05_Межсервисные_API_контракты.md#op-public-api-listinvites) (клиент), [POST /projects/{id}/invitations](05_Межсервисные_API_контракты.md#op-public-api-createinvite) (клиент), [DELETE /projects/{id}/invitations/{invite_id}](05_Межсервисные_API_контракты.md#op-public-api-revokeinvite) (клиент), [POST /invitations/accept](05_Межсервисные_API_контракты.md#op-public-api-acceptinvite) (клиент)

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.

<a id="c01-w04"></a>
## C01-W04. Файлы, скиллы, знания

**Реализация:** Загрузка multipart, отдельные стадии извлечения и индексации; preview как экранированный текст; идентификация по file_id, порядок скиллов сохраняется.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w04).

**Критерий выполнения:** Два одноимённых файла различаются ID, статус OCR виден, XSS fixture не исполняется, нет прямых ссылок S3.

**Собственные FR:** —

**Смежные FR (начать с):** [FR-PROJ-005](01_Функциональные_требования.md#fr-proj-005), [FR-PROJ-006](01_Функциональные_требования.md#fr-proj-006), [FR-FILE-001](01_Функциональные_требования.md#fr-file-001), [FR-FILE-002](01_Функциональные_требования.md#fr-file-002), [FR-FILE-003](01_Функциональные_требования.md#fr-file-003), [FR-FILE-004](01_Функциональные_требования.md#fr-file-004). Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-03](09_Интеграционные_тесты.md#it-03), [IT-04](09_Интеграционные_тесты.md#it-04), [IT-14](09_Интеграционные_тесты.md#it-14), [IT-17](09_Интеграционные_тесты.md#it-17), [IT-28](09_Интеграционные_тесты.md#it-28), [IT-30](09_Интеграционные_тесты.md#it-30), [IT-48](09_Интеграционные_тесты.md#it-48). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-03](02_Ключевые_сценарии.md#sc-03), [SC-06](02_Ключевые_сценарии.md#sc-06), [SC-07](02_Ключевые_сценарии.md#sc-07), [SC-09](02_Ключевые_сценарии.md#sc-09), [SC-11](02_Ключевые_сценарии.md#sc-11), [SC-14](02_Ключевые_сценарии.md#sc-14), [SC-15](02_Ключевые_сценарии.md#sc-15)

**Операции:** [POST /files](05_Межсервисные_API_контракты.md#op-public-api-uploadfile) (клиент), [GET /files](05_Межсервисные_API_контракты.md#op-public-api-listfiles) (клиент), [GET /files/{id}](05_Межсервисные_API_контракты.md#op-public-api-getfile) (клиент), [DELETE /files/{id}](05_Межсервисные_API_контракты.md#op-public-api-deletefile) (клиент), [GET /files/{id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadfile) (клиент), [GET /files/{id}/preview](05_Межсервисные_API_контракты.md#op-public-api-previewfile) (клиент), [GET /skills](05_Межсервисные_API_контракты.md#op-public-api-listskills) (клиент), [POST /skills](05_Межсервисные_API_контракты.md#op-public-api-createskill) (клиент), [GET /skills/{id}](05_Межсервисные_API_контракты.md#op-public-api-getskill) (клиент), [PATCH /skills/{id}](05_Межсервисные_API_контракты.md#op-public-api-updateskill) (клиент), [DELETE /skills/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteskill) (клиент), [GET /knowledge](05_Межсервисные_API_контракты.md#op-public-api-listknowledge) (клиент), [GET /knowledge/{id}](05_Межсервисные_API_контракты.md#op-public-api-getknowledge) (клиент), [GET /knowledge/{id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadknowledge) (клиент), [POST /admin/knowledge](05_Межсервисные_API_контракты.md#op-public-api-uploadknowledge) (клиент), [DELETE /admin/knowledge/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteknowledge) (клиент), [GET /security/incidents/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getincidentfiles) (клиент), [GET /security/incidents/{id}/files/{file_id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadincidentfile) (клиент), [GET /security/incidents/{id}/files/{file_id}/preview](05_Межсервисные_API_контракты.md#op-public-api-previewincidentfile) (клиент), [GET /admin/chats/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getadminchatfiles) (клиент), [GET /admin/users/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getadminuserfiles) (клиент), [GET /admin/files/{id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadadminfile) (клиент), [GET /admin/files/{id}/preview](05_Межсервисные_API_контракты.md#op-public-api-previewadminfile) (клиент)

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.

<a id="c01-w05"></a>
## C01-W05. Настройки, пользователи и ИБ

**Реализация:** Формы строить по административным DTO, не выдумывать поля. Не показывать API-ключи повторно; расследование только в соответствующем read-only контуре; отсутствие model_id — отдельная категория статистики.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w05).

**Критерий выполнения:** Ни ключей, ни словарей, ни чужих данных в UI; служебное чтение read-only, цена и окно редактируются валидно.

**Собственные FR:** —

**Смежные FR (начать с):** [FR-AUTH-002](01_Функциональные_требования.md#fr-auth-002), [FR-AUTH-003](01_Функциональные_требования.md#fr-auth-003), [FR-AUTH-005](01_Функциональные_требования.md#fr-auth-005), [FR-AUTH-007](01_Функциональные_требования.md#fr-auth-007), [FR-AUTH-008](01_Функциональные_требования.md#fr-auth-008), [FR-AUTH-011](01_Функциональные_требования.md#fr-auth-011). Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-07](09_Интеграционные_тесты.md#it-07), [IT-19](09_Интеграционные_тесты.md#it-19), [IT-29](09_Интеграционные_тесты.md#it-29), [IT-33](09_Интеграционные_тесты.md#it-33), [IT-42](09_Интеграционные_тесты.md#it-42), [IT-44](09_Интеграционные_тесты.md#it-44), [IT-46](09_Интеграционные_тесты.md#it-46). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-01](02_Ключевые_сценарии.md#sc-01), [SC-02](02_Ключевые_сценарии.md#sc-02), [SC-10](02_Ключевые_сценарии.md#sc-10), [SC-11](02_Ключевые_сценарии.md#sc-11), [SC-14](02_Ключевые_сценарии.md#sc-14), [SC-16](02_Ключевые_сценарии.md#sc-16), [SC-17](02_Ключевые_сценарии.md#sc-17)

**Операции:** [GET /auth/me](05_Межсервисные_API_контракты.md#op-public-api-getme) (клиент), [GET /chats](05_Межсервисные_API_контракты.md#op-public-api-listchats) (клиент), [POST /chats](05_Межсервисные_API_контракты.md#op-public-api-createchat) (клиент), [GET /chats/search](05_Межсервисные_API_контракты.md#op-public-api-searchchats) (клиент), [GET /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-getchat) (клиент), [PATCH /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-renamechat) (клиент), [DELETE /chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-deletechat) (клиент), [GET /chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-listmessages) (клиент), [POST /chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-sendmessage) (клиент), [GET /requests/{id}](05_Межсервисные_API_контракты.md#op-public-api-getrequest) (клиент), [GET /projects](05_Межсервисные_API_контракты.md#op-public-api-listprojects) (клиент), [POST /projects](05_Межсервисные_API_контракты.md#op-public-api-createproject) (клиент), [GET /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-getproject) (клиент), [PATCH /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-renameproject) (клиент), [DELETE /projects/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteproject) (клиент), [GET /projects/{id}/members](05_Межсервисные_API_контракты.md#op-public-api-listmembers) (клиент), [PATCH /projects/{id}/members/{user_id}](05_Межсервисные_API_контракты.md#op-public-api-changememberrole) (клиент), [DELETE /projects/{id}/members/{user_id}](05_Межсервисные_API_контракты.md#op-public-api-removemember) (клиент), [GET /projects/{id}/invitations](05_Межсервисные_API_контракты.md#op-public-api-listinvites) (клиент), [POST /projects/{id}/invitations](05_Межсервисные_API_контракты.md#op-public-api-createinvite) (клиент), [DELETE /projects/{id}/invitations/{invite_id}](05_Межсервисные_API_контракты.md#op-public-api-revokeinvite) (клиент), [POST /invitations/accept](05_Межсервисные_API_контракты.md#op-public-api-acceptinvite) (клиент), [DELETE /files/{id}](05_Межсервисные_API_контракты.md#op-public-api-deletefile) (клиент), [POST /admin/knowledge](05_Межсервисные_API_контракты.md#op-public-api-uploadknowledge) (клиент), [DELETE /admin/knowledge/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteknowledge) (клиент), [GET /models](05_Межсервисные_API_контракты.md#op-public-api-listmodels) (клиент), [GET /settings/client](05_Межсервисные_API_контракты.md#op-public-api-getclientsettings) (клиент), [GET /me/quotas](05_Межсервисные_API_контракты.md#op-public-api-getmyquotas) (клиент), [GET /me/usage](05_Межсервисные_API_контракты.md#op-public-api-getmyusage) (клиент), [GET /admin/users](05_Межсервисные_API_контракты.md#op-public-api-listusers) (клиент), [POST /admin/users](05_Межсервисные_API_контракты.md#op-public-api-createuser) (клиент), [GET /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-getuser) (клиент), [PATCH /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-updateuser) (клиент), [DELETE /admin/users/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleteuser) (клиент), [POST /admin/users/{id}/reset-password](05_Межсервисные_API_контракты.md#op-public-api-resetuserpassword) (клиент), [POST /security/users/{id}/block](05_Межсервисные_API_контракты.md#op-public-api-blockuser) (клиент), [POST /security/users/{id}/unblock](05_Межсервисные_API_контракты.md#op-public-api-unblockuser) (клиент), [GET /admin/models](05_Межсервисные_API_контракты.md#op-public-api-listadminmodels) (клиент), [POST /admin/models](05_Межсервисные_API_контракты.md#op-public-api-createmodel) (клиент), [GET /admin/models/{id}](05_Межсервисные_API_контракты.md#op-public-api-getadminmodel) (клиент), [PATCH /admin/models/{id}](05_Межсервисные_API_контракты.md#op-public-api-updatemodel) (клиент), [GET /admin/settings](05_Межсервисные_API_контракты.md#op-public-api-getadminsettings) (клиент), [PATCH /admin/settings](05_Межсервисные_API_контракты.md#op-public-api-updateadminsettings) (клиент), [GET /admin/users/{id}/quotas](05_Межсервисные_API_контракты.md#op-public-api-getuserquotas) (клиент), [PUT /admin/users/{id}/quotas/{model_id}](05_Межсервисные_API_контракты.md#op-public-api-setuserquota) (клиент), [POST /admin/users/{id}/quotas/reset](05_Межсервисные_API_контракты.md#op-public-api-resetuserquota) (клиент), [GET /admin/usage](05_Межсервисные_API_контракты.md#op-public-api-getorgusage) (клиент), [GET /admin/dlp/rules](05_Межсервисные_API_контракты.md#op-public-api-listrules) (клиент), [POST /admin/dlp/rules](05_Межсервисные_API_контракты.md#op-public-api-createrule) (клиент), [PATCH /admin/dlp/rules/{id}](05_Межсервисные_API_контракты.md#op-public-api-updaterule) (клиент), [DELETE /admin/dlp/rules/{id}](05_Межсервисные_API_контракты.md#op-public-api-deleterule) (клиент), [GET /notifications](05_Межсервисные_API_контракты.md#op-public-api-listnotifications) (клиент), [PATCH /notifications/{id}](05_Межсервисные_API_контракты.md#op-public-api-marknotificationread) (клиент), [GET /security/incidents](05_Межсервисные_API_контракты.md#op-public-api-listincidents) (клиент), [GET /security/incidents/{id}](05_Межсервисные_API_контракты.md#op-public-api-getincident) (клиент), [GET /security/incidents/{id}/chat](05_Межсервисные_API_контракты.md#op-public-api-getincidentchat) (клиент), [GET /security/incidents/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-getincidentmessages) (клиент), [GET /security/incidents/{id}/context](05_Межсервисные_API_контракты.md#op-public-api-getincidentcontext) (клиент), [GET /security/incidents/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getincidentfiles) (клиент), [GET /security/incidents/{id}/files/{file_id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadincidentfile) (клиент), [GET /security/incidents/{id}/files/{file_id}/preview](05_Межсервисные_API_контракты.md#op-public-api-previewincidentfile) (клиент), [GET /admin/chats](05_Межсервисные_API_контракты.md#op-public-api-listadminchats) (клиент), [GET /admin/chats/{id}](05_Межсервисные_API_контракты.md#op-public-api-getadminchat) (клиент), [GET /admin/chats/{id}/messages](05_Межсервисные_API_контракты.md#op-public-api-getadminmessages) (клиент), [GET /admin/chats/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getadminchatfiles) (клиент), [GET /admin/users/{id}/files](05_Межсервисные_API_контракты.md#op-public-api-getadminuserfiles) (клиент), [GET /admin/files/{id}/download](05_Межсервисные_API_контракты.md#op-public-api-downloadadminfile) (клиент), [GET /admin/files/{id}/preview](05_Межсервисные_API_контракты.md#op-public-api-previewadminfile) (клиент), [GET /admin/requests/{id}/context](05_Межсервисные_API_контракты.md#op-public-api-getadminrequestcontext) (клиент), [GET /admin/audit](05_Межсервисные_API_контракты.md#op-public-api-getaudit) (клиент)

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.

<a id="c01-w06"></a>
## C01-W06. Проверки и выпуск

**Реализация:** Сопоставить 86 публичных операций с экранами и фоновыми действиями. Выполнить E2E и отрицательные тесты прокси Nginx.

**Оригинальное описание:** [пакет в ТЗ](README.md#c01-w06).

**Критерий выполнения:** Все 86 операций имеют клиентскую поддержку или явное соответствие экрану, прохождение IT-37/50; реальные секреты не в build.

**Собственные FR:** —

**Смежные FR (начать с):** —. Полный индекс — [task-index.json](fixtures/task-index.json); читать остальные только если затронута зависимость.

**Приоритетные тесты:** [IT-34](09_Интеграционные_тесты.md#it-34), [IT-37](09_Интеграционные_тесты.md#it-37), [IT-50](09_Интеграционные_тесты.md#it-50). Остальные связанные тесты — в индексе задачи.

**Сценарии:** [SC-01](02_Ключевые_сценарии.md#sc-01), [SC-06](02_Ключевые_сценарии.md#sc-06), [SC-11](02_Ключевые_сценарии.md#sc-11), [SC-17](02_Ключевые_сценарии.md#sc-17)

**Операции:** См. группы и штатный протокол в ТЗ.

- [ ] Прочитать исходные требования/контракты и отрицательные сценарии.
- [ ] Реализовать пакет в собственном модуле, без чужих операций.
- [ ] Написать unit/contract tests и проверки ошибок.
- [ ] Выполнить локальные тесты и записать результаты в PROGRESS.md; стендовые проверки отметить отдельно.


## Обязательная проверка контрактов

Форма модели: свободное имя provider, deployment_type (external/local), base_url API root, provider_model_id, tokenizer_profile, GenerationParameters (output_limit_field, temperature, top_p). Для external при создании обязателен ключ; при смене внешнего адреса — новый ключ. provider/deployment_type неизменяемы при PATCH. Отображать available; не выдавать ключ. UI не вызывает LLM напрямую. Backend проецирует Error и FileInfo в публичные DTO; text_stage отсутствует вне processing.

Проверить [общие DTO](appendices/contracts/common-dto-cases.json) и применимые [LLM-примеры](appendices/contracts/llm-provider-examples.json) в рамках существующих пакетов работ.
