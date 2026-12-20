# Контракты — Web UI

[← ТЗ](README.md)

**Собственные** — реализовать. **Потребляемые** — реализовать клиент/проверить готовый API, не предоставлять чужие ручки. YAML приложены без изменений, включая другие операции поставщика; перечень ниже — разрешённая область использования. Никакие дополнительные HTTP-маршруты не подразумеваются.

## Реестр HTTP-операций

| Тип | Метод и путь | Назначение | YAML |
|---|---|---|---|
| Клиент | [POST `/auth/login`](#op-public-api-login) | Вход по логину и паролю | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/auth/me`](#op-public-api-getme) | Профиль текущего пользователя, признак главного администратора и CSRF-токен | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/auth/password`](#op-public-api-changepassword) | Смена собственного пароля с подтверждением текущего | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/auth/logout`](#op-public-api-logout) | Отозвать текущую сессию и очистить cookie | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/chats`](#op-public-api-listchats) | Список личных чатов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/chats`](#op-public-api-createchat) | Создать личный чат или чат проекта при наличии права записи | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/chats/search`](#op-public-api-searchchats) | Поиск по названиям и содержимому доступных чатов; не RAG | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/chats/{id}`](#op-public-api-getchat) | Карточка чата, включая active_request_id для восстановления polling | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/chats/{id}`](#op-public-api-renamechat) | Переименовать чат | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/chats/{id}`](#op-public-api-deletechat) | Soft delete чата | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/chats/{id}/messages`](#op-public-api-listmessages) | История в исходном виде; сообщения в хронологическом порядке в каждой странице, cursor возвращает более старые сообщения | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/chats/{id}/messages`](#op-public-api-sendmessage) | Принять сообщение и создать фоновый запрос | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/requests/{id}`](#op-public-api-getrequest) | Polling зарегистрированного запроса | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/projects`](#op-public-api-listprojects) | Список проектов текущего участника | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/projects`](#op-public-api-createproject) | Создать проект; инициатор становится владельцем | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/projects/{id}`](#op-public-api-getproject) | Карточка доступного проекта | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/projects/{id}`](#op-public-api-renameproject) | Переименование проекта | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/projects/{id}`](#op-public-api-deleteproject) | Soft delete проекта и чатов; редактор не может удалить проект | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/projects/{id}/members`](#op-public-api-listmembers) | Список участников и их проектных ролей | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/projects/{id}/members/{user_id}`](#op-public-api-changememberrole) | Изменить роль участника между editor и viewer | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/projects/{id}/members/{user_id}`](#op-public-api-removemember) | Исключить участника, кроме владельца | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/projects/{id}/invitations`](#op-public-api-listinvites) | Список приглашений, без повторного раскрытия токена | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/projects/{id}/invitations`](#op-public-api-createinvite) | Создать многоразовую ссылку на 1 час, день или неделю | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/projects/{id}/invitations/{invite_id}`](#op-public-api-revokeinvite) | Отозвать приглашение; существующие членства сохраняются | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/invitations/accept`](#op-public-api-acceptinvite) | Принять приглашение после входа | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/files`](#op-public-api-uploadfile) | Загрузить один оригинал в выбранный чат | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/files`](#op-public-api-listfiles) | Без фильтра — личная библиотека; chat_id или project_id — соответствующая доступная область | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/files/{id}`](#op-public-api-getfile) | Метаданные оригинала, отдельные text_status и index_status | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/files/{id}`](#op-public-api-deletefile) | Удалить доступ к файлу по согласованному жизненному циклу | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/files/{id}/download`](#op-public-api-downloadfile) | Скачать оригинал через Backend | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/files/{id}/preview`](#op-public-api-previewfile) | Просмотр TXT/MD как text/plain | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/skills`](#op-public-api-listskills) | Личный список скиллов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/skills`](#op-public-api-createskill) | Создать личную текстовую инструкцию | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/skills/{id}`](#op-public-api-getskill) | Открыть свой скилл | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/skills/{id}`](#op-public-api-updateskill) | Изменить свой скилл | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/skills/{id}`](#op-public-api-deleteskill) | Удалить свой скилл | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/knowledge`](#op-public-api-listknowledge) | Общий список корпоративных материалов без индивидуальных ACL | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/knowledge/{id}`](#op-public-api-getknowledge) | Карточка корпоративного документа и статус обработки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/knowledge/{id}/download`](#op-public-api-downloadknowledge) | Скачать оригинал корпоративного документа | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/knowledge`](#op-public-api-uploadknowledge) | Загрузить корпоративный оригинал | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/admin/knowledge/{id}`](#op-public-api-deleteknowledge) | Удалить корпоративный документ и исключить из RAG | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/models`](#op-public-api-listmodels) | Список доступных пользователю моделей без секретов; auto_available отражает наличие подходящих кандидатов на момент чтения, не гарантирует квоту будущего запроса | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/settings/client`](#op-public-api-getclientsettings) | Публичные файловые ограничения и допустимые форматы | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/me/quotas`](#op-public-api-getmyquotas) | Текущие лимиты, расход, резерв и остаток по моделям и периодам | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/me/usage`](#op-public-api-getmyusage) | История собственного персонального расхода; оценочный и фактический расход разделены | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/users`](#op-public-api-listusers) | Список учётных записей; фильтрация по роли, статусу и поиску | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/users`](#op-public-api-createuser) | Создать запись с одной ролью и случайным паролем | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/users/{id}`](#op-public-api-getuser) | Карточка учётной записи, без пароля и его хеша | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/admin/users/{id}`](#op-public-api-updateuser) | Изменить данные и роль с соблюдением иерархии | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/admin/users/{id}`](#op-public-api-deleteuser) | Удалить учётную запись в разрешённой области управления, сохранить материалы действующих проектов и авторство | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/users/{id}/reset-password`](#op-public-api-resetuserpassword) | Сгенерировать случайный новый начальный пароль, отозвать сессии и потребовать смену при входе | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/security/users/{id}/block`](#op-public-api-blockuser) | Заблокировать до ручной разблокировки: модератор — только user, обычный администратор — user/moderator, главный — также обычных администраторов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/security/users/{id}/unblock`](#op-public-api-unblockuser) | Разблокировать в той же области полномочий | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/models`](#op-public-api-listadminmodels) | Список всех моделей, в том числе выключенных | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/models`](#op-public-api-createmodel) | Создать OpenAI-compatible подключение | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/models/{id}`](#op-public-api-getadminmodel) | Получить конфигурацию без секретов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/admin/models/{id}`](#op-public-api-updatemodel) | Изменить конфигурацию модели, включить или выключить её; отсутствующий api_key сохраняет прежний | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/settings`](#op-public-api-getadminsettings) | Получить глобальные настройки, включая системный промпт и сроки хранения | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/admin/settings`](#op-public-api-updateadminsettings) | Изменить настройки для последующих операций | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/users/{id}/quotas`](#op-public-api-getuserquotas) | Лимиты и расход указанного пользователя | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PUT `/admin/users/{id}/quotas/{model_id}`](#op-public-api-setuserquota) | Установить три персональных лимита для модели | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/users/{id}/quotas/reset`](#op-public-api-resetuserquota) | Ручной сброс выбранных текущих периодов по модели | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/usage`](#op-public-api-getorgusage) | Сводный расход и число запросов по моделям; необязательный user_id ограничивает отчёт конкретным сотрудником | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/dlp/rules`](#op-public-api-listrules) | Получить поддерживаемые правила через DLP Adapter | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [POST `/admin/dlp/rules`](#op-public-api-createrule) | Создать пользовательское правило | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/admin/dlp/rules/{id}`](#op-public-api-updaterule) | Включить/выключить правило; менять определение можно только у поддерживаемых пользовательских правил | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [DELETE `/admin/dlp/rules/{id}`](#op-public-api-deleterule) | Удалить пользовательское правило, если движок допускает | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/notifications`](#op-public-api-listnotifications) | Личные уведомления | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [PATCH `/notifications/{id}`](#op-public-api-marknotificationread) | Отметить своё уведомление прочитанным; журнал инцидентов не удаляется | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents`](#op-public-api-listincidents) | Журнал срабатываний и технических ошибок; фильтры по периоду, пользователю, модели, правилу | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}`](#op-public-api-getincident) | Карточка инцидента и оригинальное сообщение при наличии | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/chat`](#op-public-api-getincidentchat) | Карточка связанного чата, включая soft delete до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/messages`](#op-public-api-getincidentmessages) | Полная оригинальная история связанного чата с пагинацией, включая скрытый чат до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/context`](#op-public-api-getincidentcontext) | Обработанный контекст проверки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/files`](#op-public-api-getincidentfiles) | Список файлов, связанных с чатом данного инцидента, включая скрытые до физической очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/files/{file_id}/download`](#op-public-api-downloadincidentfile) | Скачать только файл, связанный с чатом данного инцидента | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/security/incidents/{id}/files/{file_id}/preview`](#op-public-api-previewincidentfile) | Просмотр TXT/MD из связанного чата по инциденту | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/chats`](#op-public-api-listadminchats) | Служебный список чужих и удалённых чатов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/chats/{id}`](#op-public-api-getadminchat) | Служебная карточка чата, включая скрытый до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/chats/{id}/messages`](#op-public-api-getadminmessages) | Служебное чтение полной истории чата | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/chats/{id}/files`](#op-public-api-getadminchatfiles) | Служебное чтение списка связанных файлов чата до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/users/{id}/files`](#op-public-api-getadminuserfiles) | Служебный список личных файлов сотрудника вне проектов | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/files/{id}/download`](#op-public-api-downloadadminfile) | Служебное скачивание файла, в том числе скрытого до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/files/{id}/preview`](#op-public-api-previewadminfile) | Служебный просмотр TXT/MD до очистки | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/requests/{id}/context`](#op-public-api-getadminrequestcontext) | Служебный просмотр фактически отправленного/подготовленного контекста запроса независимо от наличия инцидента | [public-api.yaml](../../../docs/api/public-api.yaml) |
| Клиент | [GET `/admin/audit`](#op-public-api-getaudit) | Журнал действий и служебных просмотров без исходного содержимого и секретов | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="doc-05-02"></a>
## Публичный API: семантика

### Протокол и безопасность

HTTPS, JSON UTF-8; загрузка — multipart/form-data; скачивание — поток оригинальных байтов через Backend; превью TXT/MD — text/plain. Время в RFC 3339 UTC; локализация времени выполняется UI. ID непрозрачные. В списках `limit` 1–100 (по умолчанию 20), `cursor` непрозрачный; отсутствие `next_cursor` означает конец. Фильтры и область доступа должны совпадать при использовании курсора. Для истории — последняя страница, сообщения в возрастающем порядке, курсор указывает на более старые сообщения. Для остальных списков — стабильная сортировка по серверному ключу с уникальным ID для разрешения совпадений; статистика по периоду/модели. Конкретный механизм курсора остаётся Backend.

Используется same-origin размещение UI и API с локальной серверной сессией в `__Host-gateway_session` (`Secure`, `HttpOnly`, `SameSite=Lax`, `Path=/`, без Domain).  Вход и все изменяющие операции требуют проверки Origin; после входа изменяющие операции требуют `X-CSRF-Token` из ответа login/me. CSRF-токен связан с сессией, не является самостоятельным credential. GET не изменяет бизнес-состояние; аудит чтения допустим. Защита от подбора пароля и проверка срока сессии обязательны. Сессия действует 7 дней с момента входа без продления; реализация принадлежит Backend.

`Cache-Control: no-store` для персональных, служебных и чувствительных ответов, включая загрузки файлов, сессии, начальные пароли и ошибки. `X-Trace-Id` возвращается в ответе. Backend не доверяет переданным клиентом actor, роли, user_id для действий от собственного имени, source scope, usage, model credentials, masking_id или execution_id. В административных маршрутах user_id — только цель действия или фильтр, не инициатор. Сервисные credentials, X-Actor-Id, X-Execution-Id передаются только Backend во внутреннем контуре. Секреты не помещаются в ответы, ошибки, метрики, логи запросов или аудит. Начальные пароли — исключение: однократная выдача уполномоченному создателю/сбрасывающему администратору, без последующего чтения.

### Роли и доступ

Одна из `administrator`, `moderator`, `user`. `is_primary_admin` — серверный признак защищённой записи роли administrator, не принимается во входных DTO. У главного администратора нет исключений из DLP и квот. Обычный администратор не может ограничивать или редактировать другого администратора, включая роль, пароль и персональные лимиты. Главный администратор управляет другими администраторами. Главную запись нельзя удалить, отключить, блокировать или понизить. Модератор блокирует/разблокирует только user. Служебное чтение аудируется, не расширяет членство, RAG и право генерации. Проектные роли owner/editor/viewer независимы от системных.

| Операция | Владелец | Редактор | Наблюдатель |
|---|---|---|---|
| Чтение чатов/файлов | Да | Да | Да |
| Создание/переименование/удаление чатов | Да | Да | Нет |
| Сообщения, добавление/удаление файлов | Да | Да | Нет |
| Переименование проекта | Да | Да | Нет |
| Приглашения, изменение состава/ролей | Да | Нет | Нет |
| Удаление проекта | Да | Нет | Нет |

При первом входе с начальным паролем доступны только `GET /auth/me`, `POST /auth/password`, `POST /auth/logout`. Успешная смена пароля выдаёт новую сессию; блокировка, удаление и административный сброс отзывают сессии. Снять блокировку не означает восстановить старую сессию. Блокировка действует до явной ручной разблокировки. `blocked_at` — момент начала блокировки, не дата окончания. Сессия 7 дней без автоматического продления.

Обычные маршруты `/chats`, `/projects`, `/files` не дают привилегированному пользователю автоматического доступа к чужим личным данным. Модератор расследует через `/security/incidents/{id}/...`; администратор дополнительно использует `/admin/chats`, `/admin/files`, `/admin/requests`. Все связи с инцидентом проверяются сервером, даже при известном ID файла. При физической очистке возвращается 410 для ранее доступного материала, когда факт очистки известен; иначе 404. При отсутствии права — 404 для объектных чтений, 403 для запрета роли/действия, 401 для отсутствующей сессии. Не раскрывать существование скрытого объекта неуполномоченному клиенту.

### Основной сценарий UI

```mermaid
sequenceDiagram
    actor U as Web UI
    participant B as Backend
    participant F as File Service
    participant Q as Redis
    participant R as Routing
    U->>B: POST /files (multipart)
    B->>F: Сохранить оригинал
    F-->>B: FileInfo, text_status=uploaded
    B-->>U: 201 file_id
    U->>B: POST /chats/id/messages + Idempotency-Key
    B->>B: Права, активный запрос, оригинал
    B->>F: files/bind
    B->>Q: request_id, deadline_at
    B-->>U: 202 request_id
    Q-->>R: Задание генерации
    loop Polling до конечного состояния
        U->>B: GET /requests/id
        B-->>U: Состояние, без частичного ответа
    end
    R->>B: Finalize
    U->>B: GET /requests/id
    B-->>U: completed + Message + usage
```

На схеме внутренние стадии Routing (OCR/RAG/компрессия/Mask/Reserve/Dispatch/LLM/Restore) опущены: они описаны в SC-11 и внутренних контрактах. Генерация начинается только после успешного DLP и резерва. Идемпотентность — ключ на одного инициатора в одном чате, привязан к содержимому сообщения, выбранному режиму/модели, списку файлов и порядку скиллов. Повтор идентичного запроса возвращает прежние ID и текущий статус (202 в рамках операции принятия, даже если статус уже терминальный); другое содержимое — 409 `IDEMPOTENCY_CONFLICT`. Проверка актуальных прав предшествует выдаче прежнего результата. Другая отправка при активном запросе — 409 `CHAT_BUSY`. Никакой автоматической генерации при GET. При недостоверном результате POST браузер может повторить тот же технический запрос только с тем же ключом; после терминальной ошибки повтор генерации — отдельное явное действие с новым ключом.

Пример POST `/api/v1/chats/chat-001/messages`:

```json
{
  "text": "Как оформить отпуск?",
  "model": {"mode": "auto"},
  "file_ids": ["file-001"],
  "skill_ids": ["skill-001", "skill-002"]
}
```

Ручной выбор: `model: {"mode":"manual","model_id":"model-01"}`. `skill_ids` — порядок применения, зафиксированный для этого запроса. Backend проверяет все скиллы, не позволяет клиенту прислать чужой system prompt. `file_ids` проверяются по актуальной области чата/проекта и лимиту вложений. Поле `text` обязательное непустое; допустимость пробельной строки и предельный размер входного HTTP тела проверяет Backend. Полный токеновый лимит проверяется Routing после сборки и маскирования, а не фронтендом.

Ответ 202:

```json
{"request_id":"req-001","message_id":"msg-001","chat_id":"chat-001","status":"queued","accepted_at":"2026-12-07T08:00:00Z"}
```

Если операция публикации задания/связей не удалась после регистрации, Backend завершает запись ошибкой без автоматического восстановления. Клиенту возвращается идентификатор зарегистрированного запроса в ответе либо в `Error.request_id`; повтор с прежним ключом не создаёт вторую генерацию. Предполагается конечный таймаут для потерянного задания. Держать транзакцию БД при HTTP-вызове File нельзя.

### Polling

Предлагаемый интервал 1–2 секунды во время обработки, с остановкой при терминальном состоянии или потере доступа. `GET /chats/{id}` содержит `active_request_id`; история сохраняет `request_id` для каждого сообщения. UI восстанавливает polling после reload, не отправляет заново промпт. Статусы соответствуют внутреннему API:

| Состояние | Отображение |
|---|---|
| queued | В очереди |
| preparing | Подготовка |
| extracting | Обработка вложений |
| retrieving | Поиск материалов |
| compressing | Подготовка контекста |
| masking | Обработка запроса |
| checking_quota | Проверка лимита |
| generating | Генерация |
| restoring | Подготовка ответа |
| completed | Полный восстановленный ответ |
| failed | Ошибка |

Не все стадии обязательны; пользователь не получает уведомление о штатных срабатываниях DLP или число замен. `completed` содержит `answer` (Message), `usage` (actual/estimated) и предупреждения; `failed` содержит `error`, но не результат LLM и не списанный usage. Промежуточные стадии не содержат partial answer. Привязка ответа к истории через message_id исключает дублирование UI. При неизвестной сохранившейся метке предупреждение о неполном восстановлении; при утрате словаря или сбое Restore после успешной LLM — completed с исходным ответом модели и предупреждением RESTORE_INCOMPLETE; usage учитывается штатно в пределах дедлайна. Недоступность необязательного RAG — предупреждение, обязательного — ошибка. Источники `sources` относятся только к фактически включённым материалам и фильтруются по актуальным правам при каждом чтении. Backend добавляет `label` и безопасный относительный `href` (маршрут собственного UI, без внешнего адреса или токена). Frontend не использует ссылки, предложенные моделью, как подтверждение источника. Они не означают, что модель использовала каждый источник; UI открывает их через обычные маршруты чатов/файлов/корпоративной библиотеки, а не по произвольной внешней ссылке.

Пользователь не может отменить принятый запрос. После отзыва членства UI перестаёт получать статусы и результат; если вызов LLM уже начался, ответ всё равно сохраняется в проекте или скрытом чате по FR-PROJ-009/FR-LIFE-001. При удалении во время генерации срок soft delete не продлевается. Поздний результат после терминальной ошибки игнорируется Backend.

### Файлы, скиллы, знания

`POST /files` multipart: file — оригинал; metadata (JSON) — `{ "chat_id": "chat-001" }`. Backend выводит actor/scope из сессии и чата, не принимает их от UI. Успех 201 означает оригинал сохранён; `.meta` не обязана существовать. Одинаковое имя создаёт отдельный ID. `text_status`: uploaded/queued/processing/ready/failed; `index_status`: not_started/queued/processing/indexed/failed. Для обычного вложения обработка при отправке, для корпоративного — сразу после загрузки. При text_status=processing публичный FileInfo содержит text_stage=extracting/ocr; это дополнение к внутреннему FileInfo описано отдельно. Безопасное error_message может быть сформировано Backend по error_code. Дополнительной ручки OCR/retry нет. `GET /files` без фильтра — личная библиотека; фильтр по чату/проекту — доступная область. В библиотеке можно скачать или удалить личный файл, но не прикрепить к другому личному чату; проектные файлы переиспользуются в пределах проекта. Скачивание — безопасный `Content-Disposition: attachment`, корректно экранированное имя, no-store, запрет выполнения HTML. `.meta` и S3-ключи клиенту не выдаются. Не обрабатываем файл как доверенную инструкцию. Превью TXT/MD — read-only, с безопасным отображением Markdown. Аналогично все тексты сообщений, имена файлов и snippets отображаются как недоверенные данные, без активного HTML и скриптов.

Скиллы: CRUD только личного каталога через Backend → File Service. Нет общего каталога, исполняемого кода, обмена, версионирования как функции UI. Корпоративные знания: чтение списка/карточек/скачивание всем действующим сотрудникам, загрузка/удаление только администраторам. Нет индивидуальных ACL.

### Приглашения и проекты

Владелец создаёт многоразовую ссылку с ролью editor/viewer и TTL 3600, 86400 или 604800 секунд. Формат — непрозрачный случайный токен в URL-фрагменте UI; после входа UI передаёт token в POST `/invitations/accept`, не в query API, не пишет в логи. GET-переход по ссылке сам по себе не изменяет членство. Действующий участник не получает новую роль повторным переходом. Владелец может отозвать ссылку; отзыв не удаляет уже вступивших. Случайная передача владения при удалении учётной записи выполняется Backend, без ручки произвольного назначения owner. Пустой проект удаляется. Участники не получают возможность регистрации по ссылке.

### Модели, квоты и настройки

`GET /models` — список пользовательских моделей и auto_available; не обещает остаток квоты для ещё не сформированного запроса. Модель и её идентификатор провайдера различаются. `GET /admin/models` — расширенная конфигурация, ключ никогда не возвращается (только has_api_key). Добавление/изменение модели описано в [профиле LLM](#llm-provider-profile): provider, deployment_type, provider_model_id, base_url, ключ, tokenizer_profile, enabled, окно, входной/выходной лимиты, параметры. Администратор не передаёт произвольный внешний URL для обхода DLP: адреса и параметры проверяются по серверным allowlist/профилям, внешние вызовы только из Routing. Для local подключение во внутренней разрешённой сети. Нужна защита от SSRF, перенаправления на неподходящий адрес и утечки ключа другому провайдеру. `api_key` только write-only, отсутствие в PATCH сохраняет прежний; отключение модели — enabled=false, отдельное удаление не вводится.

Квоты: `GET /me/quotas` и административный эквивалент возвращают отдельные hour/day/week с period_id, starts_at, ends_at, limit, used, reserved, remaining. `remaining=max(0,limit-used-reserved)`; отсутствие разрешённой квоты не трактовать как бесконечность (конкретное начальное назначение — настройка Backend). `PUT /admin/users/{id}/quotas/{model_id}` задаёт все три значения, не сбрасывая расход. Запрос относится к периодам принятия Backend, даже если завершился после перехода. Ручной сброс обнуляет used, сохраняет reserved и исторический usage в исходном периоде (профиль MVP). При ошибке квота не списывается. Сводные отчёты группируются по модели и периоду, `user_id` — опциональный административный фильтр; без него агрегат организации не включает user_id в каждой строке. Интервал отчёта `[from,to)`; часовой пояс границ периодов — UTC. `actual_*` и `estimated_*` — только персонально учтённые успешные запросы; число неизвестных usage — запросы с попыткой вызова LLM, для которых отсутствуют и подтверждённые данные провайдера, и учтённая оценка; отдельно число accepted/completed/failed за выбранный период принятия. Ручной сброс лимита не стирает исторический отчёт. Кэш, отдельный служебный расход и финансовый учёт не вводятся.

`GET/PATCH /admin/settings` — системный промпт, ограничения файлов, настройки LLMLingua-2 и Caveman, настраиваемые сроки хранения, пороги предупреждений. Значения по умолчанию для файлов соответствуют 20 ГБ, 10 МБ, 10 вложений; единицы в контракте байты/штуки, бизнес-лимиты используют десятичные МБ/ГБ (SI). Настройки сжатия остаются согласованным щадящим режимом по умолчанию; поддерживаемые значения mode/parameters документирует ML и согласует Backend. Порог предупреждения задаётся в процентах остатка (1–100), глобально; по умолчанию 20% и 10%; уведомление только получателю, не DLP-инцидент. Вложенные объекты PATCH заменяются целиком. TTL DLP и технические таймауты — не публичная функция и не фиксируются здесь.

### Расследование и аудит

Уведомления содержат только безопасные метаданные. GET `/security/incidents` фильтруется по времени, user_id, model_id, rule_id и kind. Одна агрегированная запись срабатываний на запрос, техническая ошибка отдельно. Связанный инцидент открывает полный оригинальный чат и связанные файлы в read-only режиме. `GET /security/incidents/{id}/context` возвращает сохранённые обработанные фрагменты с check_id; `delivery=not_sent` означает подготовленный, но не отправленный, `attempted_unknown` — неопределённый исход, `provider_responded` — получено подтверждение ответа. Не заявлять, что модель получила данные, если этого не подтверждают сведения об отправке. Карта замен, внутренний thinking и ключи не возвращаются. При отсутствии инцидента администратор использует отдельный `/admin/requests/{id}/context`. Административные действия и служебное чтение аудируются. Физическая очистка удаляет содержимое, в аудите остаётся только факт до собственного срока хранения. Идентификаторы автора и отображаемое авторство в действующих проектах сохраняются при удалении сотрудника. Личные чаты удалённого сотрудника скрываются на 30 дней, затем очищаются (профиль MVP).

### Ошибки и тесты

Единый формат: `{ "code":"CHAT_BUSY", "message":"В чате уже выполняется запрос.", "trace_id":"trace-001", "request_id":"req-001" }`. Последнее поле опционально. Код стабилен для машинной обработки, message безопасный для UI; не проксировать сырые исключения/ответы провайдера. HTTP-ошибка операции и терминальный `failed` при успешном GET статуса — разные вещи.

| HTTP | Примеры code |
|---|---|
| 400 | INVALID_REQUEST |
| 401 | AUTH_REQUIRED, INVALID_CREDENTIALS, SESSION_EXPIRED |
| 403 | FORBIDDEN, PASSWORD_CHANGE_REQUIRED, CSRF_INVALID, PROTECTED_ACCOUNT |
| 404 | NOT_FOUND |
| 409 | CHAT_BUSY, IDEMPOTENCY_CONFLICT, STATE_CONFLICT |
| 410 | INVITATION_EXPIRED, CONTENT_PURGED |
| 413 | FILE_TOO_LARGE, REQUEST_TOO_LARGE |
| 415 | UNSUPPORTED_MEDIA_TYPE |
| 422 | VALIDATION_ERROR, UNSUPPORTED_FILE, FILE_QUOTA_EXCEEDED, ATTACHMENT_LIMIT |
| 429 | RATE_LIMITED, QUOTA_EXCEEDED (если обнаружено до принятия) |
| 503 | SERVICE_UNAVAILABLE |
| 504 | DEADLINE_EXCEEDED |

Коды ошибки принятого задания в `RequestState.error`: DLP_UNAVAILABLE, DLP_INVALID_RESULT, FILE_EXTRACTION_FAILED, CONTEXT_LIMIT_EXCEEDED, QUOTA_EXCEEDED, NO_ELIGIBLE_MODEL, CONFIG_CHANGED, PROVIDER_ERROR, DEADLINE_EXCEEDED, ACCESS_REVOKED. Перечень проектный, расширение обратно совместимо; UI показывает message при неизвестном code. Дополнительные общие HTTP-ошибки доступны по смыслу операции. Ошибка квоты после принятия — failed, не 429 при polling.

Минимальные интеграционные проверки публичного интерфейса (связаны с AC-01–26; это план тестов, не результаты выполнения):

1. Авторизация, смена временного пароля, отзыв сессии, CSRF, запрет саморегистрации, защита главного администратора и равных администраторов.
2. Проектная матрица, TTL/отзыв ссылки, повторный вход участника, случайная смена владельца, сохранение проектных данных удалённого сотрудника.
3. Загрузка одноимённых файлов без перезаписи, TXT/MD preview, проверка доступа к прямому ID, запрет переиспользования из чужой области, ошибки OCR.
4. Один активный запрос на чат, параллельность разных чатов, идемпотентность POST, восстановление polling, отсутствие частичного ответа, отозванный доступ к результату.
5. Нулевое число LLM-вызовов при ошибке DLP, восстановление ответа и правильная изоляция карт, прозрачный UI, предупреждение при повреждённой метке, оценочный usage.
6. Квоты трёх периодов, атомарность, переход периода, отсутствие списания при ошибке, поздняя финализация, защита чужой статистики.
7. Служебный read-only доступ по инциденту к полному чату, запрет несвязанного файла, soft delete/purge, аудит просмотров, отсутствие секретов в DTO и метриках.
8. Переносимость DLP по неизменному Interop и обязательный мониторинг — проверяются во внутренних сценариях, не требуют отдельного пользовательского endpoint.

### Требования к реализации UI

Публичные пути, DTO, cookie+CSRF, курсорная пагинация, порядок скиллов, формат приглашений, настройки моделей и статистики определены в настоящем контракте. DLP definition и compression parameters должны соответствовать допустимым полям профиля Guardrails/ML; UI не разрешает произвольный исполняемый код. См. профиль технологий и [проверки](09_Интеграционные_тесты.md).

---


<a id="open-stitches"></a>
<a id="doc-05-03"></a>
## Обязательные правила на стыках

[Профиль MVP](01_Функциональные_требования.md#mvp-profile) является бизнес-семантикой контрактов.

| Группа | Правило реализации |
|---|---|
| B03/B26 | BlockInput пуст; blocked_at nullable в Account, дата блокировки в ответе; administrator везде, 7 дней. |
| B09/B10 | Одна активная генерация на чат; UI disable, сервер unique active, scoped HMAC idempotency. |
| B18/B11/B13 | price_rub_per_token, settings_version/model_config_version; snapshot, атомарный gate, outdated availability отклонить; Auto минимальная стоимость. |
| B16/B17 | UTC, ручной reset не снимает резерв, model_id nullable в UsageBucket только при no selected model. |
| B05/F02 | incident_id, owner_id, include_deleted; авторизация действительного актора; служебное чтение без обратного вызова File. |
| F02 | text_stage extracting/ocr обязательно при processing; вне processing отсутствует. |
| F07/B05/B13 | SourceRef.chat_id для project file — подтверждённая активная связь, не поле постоянной принадлежности индекса. |
| B13 | SHA256 точного буфера Routing, Backend сохраняет семантический JSON, не независимое доказательство байтов. |
| D01/D02 | Native RAM TTL deadline+60 с, max 660 с; Restore lost/expired → исходный модельный ответ, incomplete=true; недоступность D02 → fallback Routing с RESTORE_INCOMPLETE. Pre-Mask fail-closed без LLM. |
| B14 | completed с warning RESTORE_INCOMPLETE, штатный usage, если LLM успешна; failed только при иных терминальных ошибках, дедлайн по-прежнему действует. |
| B18/M02 | Caveman mode off/lite/medium/strong; LLMLingua-2 gentle/medium/strong, параметры фиксированы; COMPRESSION_SKIPPED. |

Настройка окна локальной модели и порядок безопасного перезапуска: локальная генерация.

Для внешнего Interop требуется подтверждение общего профиля коллегами; параметры и совместимость проверяются на стенде. Синхронный RAM cache теряется после перезапуска, durable idempotency не обещается.

---


## Группы операций

<a id="group-b01"></a>
### B01 — Вход, выход, смена пароля

Поставщик: Backend API; потребители: U. логин/пароль, сессия → состояние входа, требование смены.

| Операция | Контракт |
|---|---|
| [POST `/auth/login`](#op-public-api-login) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/auth/me`](#op-public-api-getme) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/auth/password`](#op-public-api-changepassword) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/auth/logout`](#op-public-api-logout) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b02"></a>
### B02 — Создание, изменение и список учётных записей

Поставщик: Backend API; потребители: U. профиль, роль, фильтры → карточка/список, начальный пароль при создании.

| Операция | Контракт |
|---|---|
| [GET `/admin/users`](#op-public-api-listusers) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users`](#op-public-api-createuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/users/{id}`](#op-public-api-updateuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b03"></a>
### B03 — Сброс пароля, блокировка, разблокировка, удаление

Поставщик: Backend API; потребители: U. target_id, действие → результат, отзыв сессий при необходимости.

| Операция | Контракт |
|---|---|
| [DELETE `/admin/users/{id}`](#op-public-api-deleteuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users/{id}/reset-password`](#op-public-api-resetuserpassword) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/security/users/{id}/block`](#op-public-api-blockuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/security/users/{id}/unblock`](#op-public-api-unblockuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b04"></a>
### B04 — Мой профиль

Поставщик: Backend API; потребители: U. сессия → профиль.

| Операция | Контракт |
|---|---|
| [GET `/auth/me`](#op-public-api-getme) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/users`](#op-public-api-listusers) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/users/{id}`](#op-public-api-getuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b06"></a>
### B06 — Создание, чтение, поиск, переименование и удаление чатов

Поставщик: Backend API; потребители: U. chat_id, project_id, фильтры, название → история/список/результат.

| Операция | Контракт |
|---|---|
| [GET `/chats`](#op-public-api-listchats) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/chats`](#op-public-api-createchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/chats/search`](#op-public-api-searchchats) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/chats/{id}`](#op-public-api-getchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/chats/{id}`](#op-public-api-renamechat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/chats/{id}`](#op-public-api-deletechat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/chats/{id}/messages`](#op-public-api-listmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats`](#op-public-api-listadminchats) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}`](#op-public-api-getadminchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}/messages`](#op-public-api-getadminmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b07"></a>
### B07 — Проекты и участники

Поставщик: Backend API; потребители: U. project_id, роль, участник, действие → проект/членство/результат.

| Операция | Контракт |
|---|---|
| [GET `/projects`](#op-public-api-listprojects) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/projects`](#op-public-api-createproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/projects/{id}`](#op-public-api-getproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/projects/{id}`](#op-public-api-renameproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}`](#op-public-api-deleteproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/projects/{id}/members`](#op-public-api-listmembers) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/projects/{id}/members/{user_id}`](#op-public-api-changememberrole) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}/members/{user_id}`](#op-public-api-removemember) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b08"></a>
### B08 — Приглашения

Поставщик: Backend API; потребители: U. project_id, роль, срок, токен → ссылка/вступление/отзыв.

| Операция | Контракт |
|---|---|
| [GET `/projects/{id}/invitations`](#op-public-api-listinvites) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/projects/{id}/invitations`](#op-public-api-createinvite) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}/invitations/{invite_id}`](#op-public-api-revokeinvite) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/invitations/accept`](#op-public-api-acceptinvite) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b09"></a>
### B09 — Приём сообщения

Поставщик: Backend API; потребители: U. chat_id, text, file_ids, skill_ids, model_id, idempotency key → request_id, состояние.

| Операция | Контракт |
|---|---|
| [POST `/chats/{id}/messages`](#op-public-api-sendmessage) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b10"></a>
### B10 — Чтение состояния и результата

Поставщик: Backend API; потребители: U. request_id, сессия → состояние, ответ/ошибка/предупреждения, источники.

| Операция | Контракт |
|---|---|
| [GET `/chats/{id}/messages`](#op-public-api-listmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/requests/{id}`](#op-public-api-getrequest) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b16"></a>
### B16 — Лимиты, сброс и пороги предупреждений

Поставщик: Backend API; потребители: U. user_id, model_id, периоды, лимиты/пороги → настройки/результат.

| Операция | Контракт |
|---|---|
| [GET `/admin/users/{id}/quotas`](#op-public-api-getuserquotas) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PUT `/admin/users/{id}/quotas/{model_id}`](#op-public-api-setuserquota) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users/{id}/quotas/reset`](#op-public-api-resetuserquota) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b17"></a>
### B17 — Личная и административная статистика

Поставщик: Backend API; потребители: U. user/model/period, фильтры → usage, остаток, резерв, ошибки.

| Операция | Контракт |
|---|---|
| [GET `/me/quotas`](#op-public-api-getmyquotas) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/me/usage`](#op-public-api-getmyusage) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/users/{id}/quotas`](#op-public-api-getuserquotas) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/usage`](#op-public-api-getorgusage) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b18"></a>
### B18 — Модели и настройки (публичное/служебное представления)

Поставщик: Backend API; потребители: U; R; F. actor, настройки моделей, промпт, сжатие, лимиты файлов, сроки → допустимая проекция настроек.

| Операция | Контракт |
|---|---|
| [GET `/models`](#op-public-api-listmodels) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/settings/client`](#op-public-api-getclientsettings) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/models`](#op-public-api-listadminmodels) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/models`](#op-public-api-createmodel) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/models/{id}`](#op-public-api-getadminmodel) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/models/{id}`](#op-public-api-updatemodel) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/settings`](#op-public-api-getadminsettings) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/settings`](#op-public-api-updateadminsettings) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b19"></a>
### B19 — Журнал ИБ, расследование, уведомления

Поставщик: Backend API; потребители: U. фильтры, incident_id, notification_id → журнал/чат/контекст/прочитано.

| Операция | Контракт |
|---|---|
| [GET `/notifications`](#op-public-api-listnotifications) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/notifications/{id}`](#op-public-api-marknotificationread) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents`](#op-public-api-listincidents) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}`](#op-public-api-getincident) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/chat`](#op-public-api-getincidentchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/messages`](#op-public-api-getincidentmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/context`](#op-public-api-getincidentcontext) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files`](#op-public-api-getincidentfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/download`](#op-public-api-downloadincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/preview`](#op-public-api-previewincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/requests/{id}/context`](#op-public-api-getadminrequestcontext) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b20"></a>
### B20 — Административный аудит

Поставщик: Backend API; потребители: U. фильтры, audit_id → записи.

| Операция | Контракт |
|---|---|
| [PATCH `/chats/{id}`](#op-public-api-renamechat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/chats/{id}`](#op-public-api-deletechat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/projects/{id}`](#op-public-api-renameproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}`](#op-public-api-deleteproject) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/projects/{id}/members/{user_id}`](#op-public-api-changememberrole) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}/members/{user_id}`](#op-public-api-removemember) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/projects/{id}/invitations`](#op-public-api-createinvite) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/projects/{id}/invitations/{invite_id}`](#op-public-api-revokeinvite) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/files/{id}`](#op-public-api-deletefile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/knowledge`](#op-public-api-uploadknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/knowledge/{id}`](#op-public-api-deleteknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users`](#op-public-api-createuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/users/{id}`](#op-public-api-updateuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/users/{id}`](#op-public-api-deleteuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users/{id}/reset-password`](#op-public-api-resetuserpassword) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/security/users/{id}/block`](#op-public-api-blockuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/security/users/{id}/unblock`](#op-public-api-unblockuser) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/models`](#op-public-api-listadminmodels) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/models`](#op-public-api-createmodel) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/models/{id}`](#op-public-api-updatemodel) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/settings`](#op-public-api-updateadminsettings) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PUT `/admin/users/{id}/quotas/{model_id}`](#op-public-api-setuserquota) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/users/{id}/quotas/reset`](#op-public-api-resetuserquota) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/dlp/rules`](#op-public-api-createrule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/dlp/rules/{id}`](#op-public-api-updaterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/dlp/rules/{id}`](#op-public-api-deleterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}`](#op-public-api-getincident) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/chat`](#op-public-api-getincidentchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/messages`](#op-public-api-getincidentmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/context`](#op-public-api-getincidentcontext) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files`](#op-public-api-getincidentfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/download`](#op-public-api-downloadincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/preview`](#op-public-api-previewincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats`](#op-public-api-listadminchats) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}`](#op-public-api-getadminchat) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}/messages`](#op-public-api-getadminmessages) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}/files`](#op-public-api-getadminchatfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/users/{id}/files`](#op-public-api-getadminuserfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/files/{id}/download`](#op-public-api-downloadadminfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/files/{id}/preview`](#op-public-api-previewadminfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/requests/{id}/context`](#op-public-api-getadminrequestcontext) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/audit`](#op-public-api-getaudit) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b27"></a>
### B27 — Прокси управления правилами DLP

Поставщик: Backend API; потребители: U. роль администратора, rule_id, действие → сведения/результат.

| Операция | Контракт |
|---|---|
| [GET `/admin/dlp/rules`](#op-public-api-listrules) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/dlp/rules`](#op-public-api-createrule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/dlp/rules/{id}`](#op-public-api-updaterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/dlp/rules/{id}`](#op-public-api-deleterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-b28"></a>
### B28 — Прокси файлов, скиллов и корпоративных документов

Поставщик: Backend API; потребители: U. сессия, операция, файл/ID → результат File Service.

| Операция | Контракт |
|---|---|
| [POST `/files`](#op-public-api-uploadfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files`](#op-public-api-listfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}`](#op-public-api-getfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/files/{id}`](#op-public-api-deletefile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}/download`](#op-public-api-downloadfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}/preview`](#op-public-api-previewfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/skills`](#op-public-api-listskills) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/skills`](#op-public-api-createskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/skills/{id}`](#op-public-api-getskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/skills/{id}`](#op-public-api-updateskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/skills/{id}`](#op-public-api-deleteskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/knowledge`](#op-public-api-listknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/knowledge/{id}`](#op-public-api-getknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/knowledge/{id}/download`](#op-public-api-downloadknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/knowledge`](#op-public-api-uploadknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/knowledge/{id}`](#op-public-api-deleteknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files`](#op-public-api-getincidentfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/download`](#op-public-api-downloadincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/security/incidents/{id}/files/{file_id}/preview`](#op-public-api-previewincidentfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/chats/{id}/files`](#op-public-api-getadminchatfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/users/{id}/files`](#op-public-api-getadminuserfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/files/{id}/download`](#op-public-api-downloadadminfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/admin/files/{id}/preview`](#op-public-api-previewadminfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-d03"></a>
### D03 — Управление поддерживаемыми правилами

Поставщик: DLP Adapter; потребители: B. rule_id, действие, параметры → список/результат.

| Операция | Контракт |
|---|---|
| [GET `/admin/dlp/rules`](#op-public-api-listrules) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/dlp/rules`](#op-public-api-createrule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/admin/dlp/rules/{id}`](#op-public-api-updaterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/dlp/rules/{id}`](#op-public-api-deleterule) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-f01"></a>
### F01 — Загрузка оригинала и метаданные

Поставщик: File Service; потребители: B. actor, scope, multipart → file_id, статус.

| Операция | Контракт |
|---|---|
| [POST `/files`](#op-public-api-uploadfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-f02"></a>
### F02 — Список, карточка, скачивание, просмотр TXT/MD

Поставщик: File Service; потребители: B. actor, scope, file_id → метаданные/байты/текст.

| Операция | Контракт |
|---|---|
| [GET `/files`](#op-public-api-listfiles) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}`](#op-public-api-getfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}/download`](#op-public-api-downloadfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/files/{id}/preview`](#op-public-api-previewfile) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-f03"></a>
### F03 — Скрытие, удаление и физическая очистка файла/связи

Поставщик: File Service; потребители: B. scope, file_id, стадия → результат, сохранённые общие связи.

| Операция | Контракт |
|---|---|
| [DELETE `/files/{id}`](#op-public-api-deletefile) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-f04"></a>
### F04 — CRUD личных скиллов и чтение выбранных

Поставщик: File Service; потребители: B; R. actor_id, skill_ids, текст/название → список/тексты.

| Операция | Контракт |
|---|---|
| [GET `/skills`](#op-public-api-listskills) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/skills`](#op-public-api-createskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/skills/{id}`](#op-public-api-getskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [PATCH `/skills/{id}`](#op-public-api-updateskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/skills/{id}`](#op-public-api-deleteskill) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-f05"></a>
### F05 — Корпоративная библиотека

Поставщик: File Service; потребители: B. actor, файл/ID, операция → список/статус/оригинал/результат.

| Операция | Контракт |
|---|---|
| [GET `/knowledge`](#op-public-api-listknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/knowledge/{id}`](#op-public-api-getknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [GET `/knowledge/{id}/download`](#op-public-api-downloadknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [POST `/admin/knowledge`](#op-public-api-uploadknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |
| [DELETE `/admin/knowledge/{id}`](#op-public-api-deleteknowledge) | [public-api.yaml](../../../docs/api/public-api.yaml) |

<a id="group-p01"></a>
### P01 — Сбор технических метрик

Поставщик: Prometheus; потребители: Prometheus опрашивает сервисы (поставщики метрик). служебные метрики → временные ряды.

Не отдельная ручка собственного OpenAPI. Готовые API.

<a id="api-public-api"></a>
## public-api: операции

[Полный YAML](../../../docs/api/public-api.yaml). Base `/api/v1`.

<a id="op-public-api-login"></a>
### POST `/auth/login` — Вход по логину и паролю

**Группы:** [B01](#group-b01). **Потребитель / доступ:** Без сессии; проверка Origin.

Вход по логину и паролю. При успехе выдаётся cookie сессии; если must_change_password=true, доступ только к /auth/me, /auth/password и /auth/logout до смены пароля.

Доступ: Без сессии; проверка Origin.

**Тело** (обязательное): `application/json`: [Login](#dto-public-api-login).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Session](#dto-public-api-session) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 429 | Ограничение частоты или ресурса `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getme"></a>
### GET `/auth/me` — Профиль текущего пользователя, признак главного администратора и CSRF-токен

**Группы:** [B01](#group-b01), [B04](#group-b04). **Потребитель / доступ:** Действующая сессия, включая обязательную смену пароля.

Профиль текущего пользователя, признак главного администратора и CSRF-токен.

Доступ: Действующая сессия, включая обязательную смену пароля.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Session](#dto-public-api-session) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-changepassword"></a>
### POST `/auth/password` — Смена собственного пароля с подтверждением текущего

**Группы:** [B01](#group-b01). **Потребитель / доступ:** Действующая сессия, включая обязательную смену пароля.

Смена собственного пароля с подтверждением текущего. Отзываются прежние сессии; выдаётся новая сессия и CSRF-токен.

Доступ: Действующая сессия, включая обязательную смену пароля.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [PasswordChange](#dto-public-api-passwordchange).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Session](#dto-public-api-session) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-logout"></a>
### POST `/auth/logout` — Отозвать текущую сессию и очистить cookie

**Группы:** [B01](#group-b01). **Потребитель / доступ:** Действующая сессия, включая обязательную смену пароля.

Отозвать текущую сессию и очистить cookie.

Доступ: Действующая сессия, включая обязательную смену пароля.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listchats"></a>
### GET `/chats` — Список личных чатов

**Группы:** [B06](#group-b06). **Потребитель / доступ:** Авторизованный сотрудник.

Список личных чатов. При project_id — чаты доступного проекта. Soft delete исключён.

Доступ: Авторизованный сотрудник.

**Параметры:** `project_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Chat](#dto-public-api-chat)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createchat"></a>
### POST `/chats` — Создать личный чат или чат проекта при наличии права записи

**Группы:** [B06](#group-b06). **Потребитель / доступ:** Владелец личного чата или владелец/редактор проекта.

Создать личный чат или чат проекта при наличии права записи.

Доступ: Владелец личного чата или владелец/редактор проекта.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [ChatCreate](#dto-public-api-chatcreate).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [Chat](#dto-public-api-chat) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-searchchats"></a>
### GET `/chats/search` — Поиск по названиям и содержимому доступных чатов; не RAG

**Группы:** [B06](#group-b06). **Потребитель / доступ:** Авторизованный сотрудник.

Поиск по названиям и содержимому доступных чатов; не RAG. При project_id ограничить поиск проектом. Скрытые результаты исключены.

Доступ: Авторизованный сотрудник.

**Параметры:** `q` (query, обяз., string (minLength=1)); `project_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[ChatSearchHit](#dto-public-api-chatsearchhit)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getchat"></a>
### GET `/chats/{id}` — Карточка чата, включая active_request_id для восстановления polling

**Группы:** [B06](#group-b06). **Потребитель / доступ:** Владелец личного чата или участник проекта.

Карточка чата, включая active_request_id для восстановления polling.

Доступ: Владелец личного чата или участник проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Chat](#dto-public-api-chat) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-renamechat"></a>
### PATCH `/chats/{id}` — Переименовать чат

**Группы:** [B06](#group-b06), [B20](#group-b20). **Потребитель / доступ:** Владелец личного чата или владелец/редактор проекта.

Переименовать чат.

Доступ: Владелец личного чата или владелец/редактор проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [Rename](#dto-public-api-rename).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Chat](#dto-public-api-chat) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deletechat"></a>
### DELETE `/chats/{id}` — Soft delete чата

**Группы:** [B06](#group-b06), [B20](#group-b20). **Потребитель / доступ:** Владелец личного чата или владелец/редактор проекта.

Soft delete чата. Уже начатый вызов LLM завершится в скрытой истории, не восстановив доступ.

Доступ: Владелец личного чата или владелец/редактор проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Deleted](#dto-public-api-deleted) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listmessages"></a>
### GET `/chats/{id}/messages` — История в исходном виде; сообщения в хронологическом порядке в каждой странице, cursor возвращает более старые сообщения

**Группы:** [B06](#group-b06), [B10](#group-b10). **Потребитель / доступ:** Владелец личного чата или участник проекта.

История в исходном виде; сообщения в хронологическом порядке в каждой странице, cursor возвращает более старые сообщения. Только восстановленные ответы.

Доступ: Владелец личного чата или участник проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Message](#dto-public-api-message)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-sendmessage"></a>
### POST `/chats/{id}/messages` — Принять сообщение и создать фоновый запрос

**Группы:** [B09](#group-b09). **Потребитель / доступ:** Владелец личного чата или владелец/редактор проекта.

Принять сообщение и создать фоновый запрос. Idempotency-Key обязателен. Backend проверяет файлы, скиллы, модель и один активный запрос; регистрирует связи files/bind до публикации задания. При повторе идентичного запроса возвращает прежний request_id и текущий статус.

Доступ: Владелец личного чата или владелец/редактор проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `Idempotency-Key` (header, обяз., string (minLength=1) (maxLength=128)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [MessageSend](#dto-public-api-messagesend).

| HTTP | Ответ |
|---|---|
| 202 | Успешное выполнение `application/json`: [Accepted](#dto-public-api-accepted) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 413 | Превышен размер `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 429 | Ограничение частоты или ресурса `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getrequest"></a>
### GET `/requests/{id}` — Polling зарегистрированного запроса

**Группы:** [B10](#group-b10). **Потребитель / доступ:** Владелец личного чата или участник проекта.

Polling зарегистрированного запроса. Актуальный доступ проверяется при каждом GET. Ответ доступен только при completed; failed содержит безопасную ошибку, без списания персональной квоты. Нет потоковых delta.

Доступ: Владелец личного чата или участник проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [RequestState](#dto-public-api-requeststate) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listprojects"></a>
### GET `/projects` — Список проектов текущего участника

**Группы:** [B07](#group-b07). **Потребитель / доступ:** Авторизованный сотрудник.

Список проектов текущего участника.

Доступ: Авторизованный сотрудник.

**Параметры:** `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Project](#dto-public-api-project)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createproject"></a>
### POST `/projects` — Создать проект; инициатор становится владельцем

**Группы:** [B07](#group-b07). **Потребитель / доступ:** Авторизованный сотрудник.

Создать проект; инициатор становится владельцем.

Доступ: Авторизованный сотрудник.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [Rename](#dto-public-api-rename).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [Project](#dto-public-api-project) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getproject"></a>
### GET `/projects/{id}` — Карточка доступного проекта

**Группы:** [B07](#group-b07). **Потребитель / доступ:** Участник проекта.

Карточка доступного проекта.

Доступ: Участник проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Project](#dto-public-api-project) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-renameproject"></a>
### PATCH `/projects/{id}` — Переименование проекта

**Группы:** [B07](#group-b07), [B20](#group-b20). **Потребитель / доступ:** Владелец или редактор проекта.

Переименование проекта.

Доступ: Владелец или редактор проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [Rename](#dto-public-api-rename).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Project](#dto-public-api-project) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deleteproject"></a>
### DELETE `/projects/{id}` — Soft delete проекта и чатов; редактор не может удалить проект

**Группы:** [B07](#group-b07), [B20](#group-b20). **Потребитель / доступ:** Владелец проекта.

Soft delete проекта и чатов; редактор не может удалить проект.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Deleted](#dto-public-api-deleted) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listmembers"></a>
### GET `/projects/{id}/members` — Список участников и их проектных ролей

**Группы:** [B07](#group-b07). **Потребитель / доступ:** Участник проекта.

Список участников и их проектных ролей.

Доступ: Участник проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Member](#dto-public-api-member)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-changememberrole"></a>
### PATCH `/projects/{id}/members/{user_id}` — Изменить роль участника между editor и viewer

**Группы:** [B07](#group-b07), [B20](#group-b20). **Потребитель / доступ:** Владелец проекта.

Изменить роль участника между editor и viewer. Нельзя изменить роль владельца.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `user_id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: object { **role**: string (editor, viewer) }.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Member](#dto-public-api-member) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-removemember"></a>
### DELETE `/projects/{id}/members/{user_id}` — Исключить участника, кроме владельца

**Группы:** [B07](#group-b07), [B20](#group-b20). **Потребитель / доступ:** Владелец проекта.

Исключить участника, кроме владельца. Отозвать доступ к статусам, файлам и результатам; начатая генерация не отменяется.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `user_id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listinvites"></a>
### GET `/projects/{id}/invitations` — Список приглашений, без повторного раскрытия токена

**Группы:** [B08](#group-b08). **Потребитель / доступ:** Владелец проекта.

Список приглашений, без повторного раскрытия токена.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Invitation](#dto-public-api-invitation)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createinvite"></a>
### POST `/projects/{id}/invitations` — Создать многоразовую ссылку на 1 час, день или неделю

**Группы:** [B08](#group-b08), [B20](#group-b20). **Потребитель / доступ:** Владелец проекта.

Создать многоразовую ссылку на 1 час, день или неделю. URL выдаётся при создании.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [InviteInput](#dto-public-api-inviteinput).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [InvitationCreated](#dto-public-api-invitationcreated) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-revokeinvite"></a>
### DELETE `/projects/{id}/invitations/{invite_id}` — Отозвать приглашение; существующие членства сохраняются

**Группы:** [B08](#group-b08), [B20](#group-b20). **Потребитель / доступ:** Владелец проекта.

Отозвать приглашение; существующие членства сохраняются.

Доступ: Владелец проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `invite_id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-acceptinvite"></a>
### POST `/invitations/accept` — Принять приглашение после входа

**Группы:** [B08](#group-b08). **Потребитель / доступ:** Авторизованный сотрудник, действующая ссылка.

Принять приглашение после входа. Для уже действующего участника роль не изменяется. Истёкшая/отозванная ссылка не даёт нового членства.

Доступ: Авторизованный сотрудник, действующая ссылка.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: object { **token**: string (minLength=1) }.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [MembershipResult](#dto-public-api-membershipresult) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-uploadfile"></a>
### POST `/files` — Загрузить один оригинал в выбранный чат

**Группы:** [B28](#group-b28), [F01](#group-f01). **Потребитель / доступ:** Владелец личного чата или владелец/редактор проекта.

Загрузить один оригинал в выбранный чат. Backend выводит scope и actor из сессии и chat_id. После сохранения оригинала можно отправить сообщение, не ожидая OCR.

Доступ: Владелец личного чата или владелец/редактор проекта.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `multipart/form-data`: object { **file**: string / binary, **metadata**: object { **chat_id**: string (minLength=1) } }.

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [FileInfo](#dto-public-api-fileinfo) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 413 | Превышен размер `application/json`: [Error](#dto-public-api-error) |
| 415 | Неподдерживаемый тип содержимого `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listfiles"></a>
### GET `/files` — Без фильтра — личная библиотека; chat_id или project_id — соответствующая доступная область

**Группы:** [B28](#group-b28), [F02](#group-f02). **Потребитель / доступ:** Авторизованный сотрудник.

Без фильтра — личная библиотека; chat_id или project_id — соответствующая доступная область. Нельзя использовать оба фильтра одновременно. Список не даёт права прикреплять файл за пределами исходного чата/проекта.

Доступ: Авторизованный сотрудник.

**Параметры:** `chat_id` (query, необяз., string (minLength=1)); `project_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[FileInfo](#dto-public-api-fileinfo)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getfile"></a>
### GET `/files/{id}` — Метаданные оригинала, отдельные text_status и index_status

**Группы:** [B28](#group-b28), [F02](#group-f02). **Потребитель / доступ:** Пользователь с актуальным доступом к файлу.

Метаданные оригинала, отдельные text_status и index_status.

Доступ: Пользователь с актуальным доступом к файлу.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [FileInfo](#dto-public-api-fileinfo) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deletefile"></a>
### DELETE `/files/{id}` — Удалить доступ к файлу по согласованному жизненному циклу

**Группы:** [B28](#group-b28), [F03](#group-f03), [B20](#group-b20). **Потребитель / доступ:** Владелец личного файла либо владелец/редактор проекта.

Удалить доступ к файлу по согласованному жизненному циклу. Оригинал не изменяется. Индексы и права отзываются через владельцев данных.

Доступ: Владелец личного файла либо владелец/редактор проекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-downloadfile"></a>
### GET `/files/{id}/download` — Скачать оригинал через Backend

**Группы:** [B28](#group-b28), [F02](#group-f02). **Потребитель / доступ:** Пользователь с актуальным доступом к файлу.

Скачать оригинал через Backend. Нет прямых S3-ссылок.

Доступ: Пользователь с актуальным доступом к файлу.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/octet-stream`: string / binary |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-previewfile"></a>
### GET `/files/{id}/preview` — Просмотр TXT/MD как text/plain

**Группы:** [B28](#group-b28), [F02](#group-f02). **Потребитель / доступ:** Пользователь с актуальным доступом к файлу.

Просмотр TXT/MD как text/plain. UI экранирует текст или безопасно рендерит Markdown без активного HTML.

Доступ: Пользователь с актуальным доступом к файлу.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `text/plain`: string |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listskills"></a>
### GET `/skills` — Личный список скиллов

**Группы:** [B28](#group-b28), [F04](#group-f04). **Потребитель / доступ:** Авторизованный сотрудник.

Личный список скиллов.

Доступ: Авторизованный сотрудник.

**Параметры:** `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Skill](#dto-public-api-skill)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createskill"></a>
### POST `/skills` — Создать личную текстовую инструкцию

**Группы:** [B28](#group-b28), [F04](#group-f04). **Потребитель / доступ:** Авторизованный сотрудник.

Создать личную текстовую инструкцию.

Доступ: Авторизованный сотрудник.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [SkillInput](#dto-public-api-skillinput).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [Skill](#dto-public-api-skill) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getskill"></a>
### GET `/skills/{id}` — Открыть свой скилл

**Группы:** [B28](#group-b28), [F04](#group-f04). **Потребитель / доступ:** Владелец объекта.

Открыть свой скилл.

Доступ: Владелец объекта.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Skill](#dto-public-api-skill) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-updateskill"></a>
### PATCH `/skills/{id}` — Изменить свой скилл

**Группы:** [B28](#group-b28), [F04](#group-f04). **Потребитель / доступ:** Владелец объекта.

Изменить свой скилл.

Доступ: Владелец объекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: object { name?: string (minLength=1), text?: string, description?: string }.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Skill](#dto-public-api-skill) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deleteskill"></a>
### DELETE `/skills/{id}` — Удалить свой скилл

**Группы:** [B28](#group-b28), [F04](#group-f04). **Потребитель / доступ:** Владелец объекта.

Удалить свой скилл.

Доступ: Владелец объекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listknowledge"></a>
### GET `/knowledge` — Общий список корпоративных материалов без индивидуальных ACL

**Группы:** [B28](#group-b28), [F05](#group-f05). **Потребитель / доступ:** Авторизованный сотрудник.

Общий список корпоративных материалов без индивидуальных ACL.

Доступ: Авторизованный сотрудник.

**Параметры:** `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[FileInfo](#dto-public-api-fileinfo)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getknowledge"></a>
### GET `/knowledge/{id}` — Карточка корпоративного документа и статус обработки

**Группы:** [B28](#group-b28), [F05](#group-f05). **Потребитель / доступ:** Авторизованный сотрудник.

Карточка корпоративного документа и статус обработки.

Доступ: Авторизованный сотрудник.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [FileInfo](#dto-public-api-fileinfo) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-downloadknowledge"></a>
### GET `/knowledge/{id}/download` — Скачать оригинал корпоративного документа

**Группы:** [B28](#group-b28), [F05](#group-f05). **Потребитель / доступ:** Авторизованный сотрудник.

Скачать оригинал корпоративного документа.

Доступ: Авторизованный сотрудник.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/octet-stream`: string / binary |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-uploadknowledge"></a>
### POST `/admin/knowledge` — Загрузить корпоративный оригинал

**Группы:** [B28](#group-b28), [F05](#group-f05), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Загрузить корпоративный оригинал. Фоновая обработка и индексация запускаются сразу после загрузки.

Доступ: Администратор; защита административных записей.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `multipart/form-data`: object { **file**: string / binary }.

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [FileInfo](#dto-public-api-fileinfo) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 413 | Превышен размер `application/json`: [Error](#dto-public-api-error) |
| 415 | Неподдерживаемый тип содержимого `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deleteknowledge"></a>
### DELETE `/admin/knowledge/{id}` — Удалить корпоративный документ и исключить из RAG

**Группы:** [B28](#group-b28), [F05](#group-f05), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Удалить корпоративный документ и исключить из RAG.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listmodels"></a>
### GET `/models` — Список доступных пользователю моделей без секретов; auto_available отражает наличие подходящих кандидатов на момент чтения, не гарантирует квоту будущего запроса

**Группы:** [B18](#group-b18). **Потребитель / доступ:** Авторизованный сотрудник.

Список доступных пользователю моделей без секретов; auto_available отражает наличие подходящих кандидатов на момент чтения, не гарантирует квоту будущего запроса.

Доступ: Авторизованный сотрудник.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[PublicModel](#dto-public-api-publicmodel)], **auto_available**: boolean } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getclientsettings"></a>
### GET `/settings/client` — Публичные файловые ограничения и допустимые форматы

**Группы:** [B18](#group-b18). **Потребитель / доступ:** Авторизованный сотрудник.

Публичные файловые ограничения и допустимые форматы. Без системного промпта и секретов.

Доступ: Авторизованный сотрудник.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ClientSettings](#dto-public-api-clientsettings) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getmyquotas"></a>
### GET `/me/quotas` — Текущие лимиты, расход, резерв и остаток по моделям и периодам

**Группы:** [B17](#group-b17). **Потребитель / доступ:** Авторизованный сотрудник.

Текущие лимиты, расход, резерв и остаток по моделям и периодам.

Доступ: Авторизованный сотрудник.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[ModelQuota](#dto-public-api-modelquota)] } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getmyusage"></a>
### GET `/me/usage` — История собственного персонального расхода; оценочный и фактический расход разделены

**Группы:** [B17](#group-b17). **Потребитель / доступ:** Авторизованный сотрудник.

История собственного персонального расхода; оценочный и фактический расход разделены.

Доступ: Авторизованный сотрудник.

**Параметры:** `from` (query, обяз., string / date-time); `to` (query, обяз., string / date-time); `group_by` (query, обяз., string (hour, day, week)); `model_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [UsageReport](#dto-public-api-usagereport) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listusers"></a>
### GET `/admin/users` — Список учётных записей; фильтрация по роли, статусу и поиску

**Группы:** [B02](#group-b02), [B04](#group-b04). **Потребитель / доступ:** Администратор; защита административных записей.

Список учётных записей; фильтрация по роли, статусу и поиску.

Доступ: Администратор; защита административных записей.

**Параметры:** `q` (query, необяз., string (minLength=1)); `role` (query, необяз., string (administrator, moderator, user)); `status` (query, необяз., string (active, blocked, deleted)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Account](#dto-public-api-account)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createuser"></a>
### POST `/admin/users` — Создать запись с одной ролью и случайным паролем

**Группы:** [B02](#group-b02), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Создать запись с одной ролью и случайным паролем. Главный администратор не создаётся через API. Пароль выдаётся единственный раз.

Доступ: Администратор; защита административных записей.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [AccountCreate](#dto-public-api-accountcreate).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [CreatedAccount](#dto-public-api-createdaccount) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getuser"></a>
### GET `/admin/users/{id}` — Карточка учётной записи, без пароля и его хеша

**Группы:** [B04](#group-b04). **Потребитель / доступ:** Администратор; защита административных записей.

Карточка учётной записи, без пароля и его хеша.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Account](#dto-public-api-account) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-updateuser"></a>
### PATCH `/admin/users/{id}` — Изменить данные и роль с соблюдением иерархии

**Группы:** [B02](#group-b02), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Изменить данные и роль с соблюдением иерархии. Главный администратор защищён; обычные администраторы не управляют существующими администраторами.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [AccountPatch](#dto-public-api-accountpatch).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Account](#dto-public-api-account) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deleteuser"></a>
### DELETE `/admin/users/{id}` — Удалить учётную запись в разрешённой области управления, сохранить материалы действующих проектов и авторство

**Группы:** [B03](#group-b03), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Удалить учётную запись в разрешённой области управления, сохранить материалы действующих проектов и авторство. Личные файлы и чаты скрываются, purge через 30 дней; личные скиллы удаляются.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-resetuserpassword"></a>
### POST `/admin/users/{id}/reset-password` — Сгенерировать случайный новый начальный пароль, отозвать сессии и потребовать смену при входе

**Группы:** [B03](#group-b03), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Сгенерировать случайный новый начальный пароль, отозвать сессии и потребовать смену при входе.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ResetPassword](#dto-public-api-resetpassword) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-blockuser"></a>
### POST `/security/users/{id}/block` — Заблокировать до ручной разблокировки: модератор — только user, обычный администратор — user/moderator, главный — также обычных администраторов

**Группы:** [B03](#group-b03), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор.

Заблокировать до ручной разблокировки: модератор — только user, обычный администратор — user/moderator, главный — также обычных администраторов. Отозвать сессии. Главный администратор защищён.

Доступ: Администратор или модератор.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [BlockInput](#dto-public-api-blockinput).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **user_id**: string (minLength=1), **status**: string (blocked), **blocked_at**: string / date-time } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-unblockuser"></a>
### POST `/security/users/{id}/unblock` — Разблокировать в той же области полномочий

**Группы:** [B03](#group-b03), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор.

Разблокировать в той же области полномочий. Отозванная сессия не восстанавливается.

Доступ: Администратор или модератор.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **user_id**: string (minLength=1), **status**: string (active) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listadminmodels"></a>
### GET `/admin/models` — Список всех моделей, в том числе выключенных

**Группы:** [B18](#group-b18), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Список всех моделей, в том числе выключенных. Только has_api_key, никогда значение ключа.

Доступ: Администратор; защита административных записей.

**Параметры:** `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[ModelAdmin](#dto-public-api-modeladmin)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createmodel"></a>
### POST `/admin/models` — Создать OpenAI-compatible подключение

**Группы:** [B18](#group-b18), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Создать OpenAI-compatible подключение. Ключ обязателен для external, только на входе. Адрес и параметры проверяются по [профилю LLM](#llm-provider-profile); available=false до наблюдения Routing.

Доступ: Администратор; защита административных записей.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [ModelCreate](#dto-public-api-modelcreate).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [ModelAdmin](#dto-public-api-modeladmin) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminmodel"></a>
### GET `/admin/models/{id}` — Получить конфигурацию без секретов

**Группы:** [B18](#group-b18). **Потребитель / доступ:** Администратор; защита административных записей.

Получить конфигурацию без секретов.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ModelAdmin](#dto-public-api-modeladmin) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-updatemodel"></a>
### PATCH `/admin/models/{id}` — Изменить конфигурацию модели, включить или выключить её; отсутствующий api_key сохраняет прежний

**Группы:** [B18](#group-b18), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Изменить конфигурацию модели, включить или выключить её; отсутствующий api_key сохраняет прежний. provider и deployment_type неизменяемы. Изменение адреса требует нового ключа для внешнего подключения и повторной проверки.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [ModelPatch](#dto-public-api-modelpatch).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ModelAdmin](#dto-public-api-modeladmin) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminsettings"></a>
### GET `/admin/settings` — Получить глобальные настройки, включая системный промпт и сроки хранения

**Группы:** [B18](#group-b18). **Потребитель / доступ:** Администратор; защита административных записей.

Получить глобальные настройки, включая системный промпт и сроки хранения.

Доступ: Администратор; защита административных записей.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [AdminSettings](#dto-public-api-adminsettings) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-updateadminsettings"></a>
### PATCH `/admin/settings` — Изменить настройки для последующих операций

**Группы:** [B18](#group-b18), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Изменить настройки для последующих операций. Вложенные объекты передаются целиком; поддерживаемость режима компрессии валидируется Backend совместно с ML. Сроки и конкретные параметры не фиксируются здесь.

Доступ: Администратор; защита административных записей.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [AdminSettingsPatch](#dto-public-api-adminsettingspatch).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [AdminSettings](#dto-public-api-adminsettings) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getuserquotas"></a>
### GET `/admin/users/{id}/quotas` — Лимиты и расход указанного пользователя

**Группы:** [B16](#group-b16), [B17](#group-b17). **Потребитель / доступ:** Администратор; защита административных записей.

Лимиты и расход указанного пользователя.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[ModelQuota](#dto-public-api-modelquota)] } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-setuserquota"></a>
### PUT `/admin/users/{id}/quotas/{model_id}` — Установить три персональных лимита для модели

**Группы:** [B16](#group-b16), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Установить три персональных лимита для модели. Не обнуляет расход; иерархия защиты записей обязательна.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `model_id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [QuotaLimits](#dto-public-api-quotalimits).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ModelQuota](#dto-public-api-modelquota) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-resetuserquota"></a>
### POST `/admin/users/{id}/quotas/reset` — Ручной сброс выбранных текущих периодов по модели

**Группы:** [B16](#group-b16), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Ручной сброс выбранных текущих периодов по модели. Активные резервы не теряются; точное правило эпохи сброса согласуется при проектировании квот.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [QuotaReset](#dto-public-api-quotareset).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ModelQuota](#dto-public-api-modelquota) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getorgusage"></a>
### GET `/admin/usage` — Сводный расход и число запросов по моделям; необязательный user_id ограничивает отчёт конкретным сотрудником

**Группы:** [B17](#group-b17). **Потребитель / доступ:** Администратор; защита административных записей.

Сводный расход и число запросов по моделям; необязательный user_id ограничивает отчёт конкретным сотрудником.

Доступ: Администратор; защита административных записей.

**Параметры:** `user_id` (query, необяз., string (minLength=1)); `from` (query, обяз., string / date-time); `to` (query, обяз., string / date-time); `group_by` (query, обяз., string (hour, day, week)); `model_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [UsageReport](#dto-public-api-usagereport) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listrules"></a>
### GET `/admin/dlp/rules` — Получить поддерживаемые правила через DLP Adapter

**Группы:** [B27](#group-b27), [D03](#group-d03). **Потребитель / доступ:** Администратор; защита административных записей.

Получить поддерживаемые правила через DLP Adapter.

Доступ: Администратор; защита административных записей.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Rule](#dto-public-api-rule)] } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-createrule"></a>
### POST `/admin/dlp/rules` — Создать пользовательское правило

**Группы:** [B27](#group-b27), [D03](#group-d03), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Создать пользовательское правило. definition валидирует DLP Adapter по поддерживаемой схеме Guardrails; произвольного исполняемого кода нет.

Доступ: Администратор; защита административных записей.

**Параметры:** `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [RuleCreate](#dto-public-api-rulecreate).

| HTTP | Ответ |
|---|---|
| 201 | Успешное выполнение `application/json`: [Rule](#dto-public-api-rule) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-updaterule"></a>
### PATCH `/admin/dlp/rules/{id}` — Включить/выключить правило; менять определение можно только у поддерживаемых пользовательских правил

**Группы:** [B27](#group-b27), [D03](#group-d03), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Включить/выключить правило; менять определение можно только у поддерживаемых пользовательских правил.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: [RulePatch](#dto-public-api-rulepatch).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Rule](#dto-public-api-rule) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-deleterule"></a>
### DELETE `/admin/dlp/rules/{id}` — Удалить пользовательское правило, если движок допускает

**Группы:** [B27](#group-b27), [D03](#group-d03), [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Удалить пользовательское правило, если движок допускает. Встроенные правила не удаляются.

Доступ: Администратор; защита административных записей.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 204 | Успешное выполнение |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listnotifications"></a>
### GET `/notifications` — Личные уведомления

**Группы:** [B19](#group-b19). **Потребитель / доступ:** Авторизованный сотрудник.

Личные уведомления. Обычным пользователям доступны предупреждения о квоте, но не инциденты DLP.

Доступ: Авторизованный сотрудник.

**Параметры:** `unread_only` (query, необяз., boolean); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Notification](#dto-public-api-notification)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-marknotificationread"></a>
### PATCH `/notifications/{id}` — Отметить своё уведомление прочитанным; журнал инцидентов не удаляется

**Группы:** [B19](#group-b19). **Потребитель / доступ:** Владелец объекта.

Отметить своё уведомление прочитанным; журнал инцидентов не удаляется.

Доступ: Владелец объекта.

**Параметры:** `id` (path, обяз., string (minLength=1)); `X-CSRF-Token` (header, обяз., string (minLength=1)).

**Тело** (обязательное): `application/json`: object { **read**: True }.

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [Notification](#dto-public-api-notification) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listincidents"></a>
### GET `/security/incidents` — Журнал срабатываний и технических ошибок; фильтры по периоду, пользователю, модели, правилу

**Группы:** [B19](#group-b19). **Потребитель / доступ:** Администратор или модератор.

Журнал срабатываний и технических ошибок; фильтры по периоду, пользователю, модели, правилу.

Доступ: Администратор или модератор.

**Параметры:** `from` (query, необяз., string / date-time); `to` (query, необяз., string / date-time); `user_id` (query, необяз., string (minLength=1)); `model_id` (query, необяз., string (minLength=1)); `rule_id` (query, необяз., string (minLength=1)); `kind` (query, необяз., string (masking, technical_error)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[IncidentSummary](#dto-public-api-incidentsummary)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getincident"></a>
### GET `/security/incidents/{id}` — Карточка инцидента и оригинальное сообщение при наличии

**Группы:** [B19](#group-b19), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Карточка инцидента и оригинальное сообщение при наличии. Если содержимое очищено, доступны только неистёкшие безопасные метаданные.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [IncidentDetail](#dto-public-api-incidentdetail) |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getincidentchat"></a>
### GET `/security/incidents/{id}/chat` — Карточка связанного чата, включая soft delete до очистки

**Группы:** [B19](#group-b19), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Карточка связанного чата, включая soft delete до очистки. После очистки 410; нет права записи.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ServiceChat](#dto-public-api-servicechat) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getincidentmessages"></a>
### GET `/security/incidents/{id}/messages` — Полная оригинальная история связанного чата с пагинацией, включая скрытый чат до очистки

**Группы:** [B19](#group-b19), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Полная оригинальная история связанного чата с пагинацией, включая скрытый чат до очистки.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Message](#dto-public-api-message)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getincidentcontext"></a>
### GET `/security/incidents/{id}/context` — Обработанный контекст проверки

**Группы:** [B19](#group-b19), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Обработанный контекст проверки. delivery различает подготовленный, попытку с неизвестным результатом и подтверждённый вызов. Словарь замен отсутствует. По истечении срока 410.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[InvestigationContext](#dto-public-api-investigationcontext)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getincidentfiles"></a>
### GET `/security/incidents/{id}/files` — Список файлов, связанных с чатом данного инцидента, включая скрытые до физической очистки

**Группы:** [B19](#group-b19), [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Список файлов, связанных с чатом данного инцидента, включая скрытые до физической очистки.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[FileInfo](#dto-public-api-fileinfo)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-downloadincidentfile"></a>
### GET `/security/incidents/{id}/files/{file_id}/download` — Скачать только файл, связанный с чатом данного инцидента

**Группы:** [B19](#group-b19), [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Скачать только файл, связанный с чатом данного инцидента. Backend проверяет связь и передаёт внутренний incident_id.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `file_id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/octet-stream`: string / binary |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-previewincidentfile"></a>
### GET `/security/incidents/{id}/files/{file_id}/preview` — Просмотр TXT/MD из связанного чата по инциденту

**Группы:** [B19](#group-b19), [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор или модератор; только связанный инцидент, чтение с аудитом.

Просмотр TXT/MD из связанного чата по инциденту.

Доступ: Администратор или модератор; только связанный инцидент, чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `file_id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `text/plain`: string |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-listadminchats"></a>
### GET `/admin/chats` — Служебный список чужих и удалённых чатов

**Группы:** [B06](#group-b06), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебный список чужих и удалённых чатов. Пагинация; deleted фильтрует скрытые записи. Не предоставляет права отправки.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `user_id` (query, необяз., string (minLength=1)); `project_id` (query, необяз., string (minLength=1)); `deleted` (query, необяз., boolean); `q` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[ServiceChat](#dto-public-api-servicechat)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminchat"></a>
### GET `/admin/chats/{id}` — Служебная карточка чата, включая скрытый до очистки

**Группы:** [B06](#group-b06), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебная карточка чата, включая скрытый до очистки.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: [ServiceChat](#dto-public-api-servicechat) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminmessages"></a>
### GET `/admin/chats/{id}/messages` — Служебное чтение полной истории чата

**Группы:** [B06](#group-b06), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебное чтение полной истории чата.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[Message](#dto-public-api-message)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminchatfiles"></a>
### GET `/admin/chats/{id}/files` — Служебное чтение списка связанных файлов чата до очистки

**Группы:** [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебное чтение списка связанных файлов чата до очистки.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[FileInfo](#dto-public-api-fileinfo)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminuserfiles"></a>
### GET `/admin/users/{id}/files` — Служебный список личных файлов сотрудника вне проектов

**Группы:** [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебный список личных файлов сотрудника вне проектов.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[FileInfo](#dto-public-api-fileinfo)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-downloadadminfile"></a>
### GET `/admin/files/{id}/download` — Служебное скачивание файла, в том числе скрытого до очистки

**Группы:** [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебное скачивание файла, в том числе скрытого до очистки. Без права прикреплять его к своему чату.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/octet-stream`: string / binary |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-previewadminfile"></a>
### GET `/admin/files/{id}/preview` — Служебный просмотр TXT/MD до очистки

**Группы:** [B28](#group-b28), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебный просмотр TXT/MD до очистки.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `text/plain`: string |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getadminrequestcontext"></a>
### GET `/admin/requests/{id}/context` — Служебный просмотр фактически отправленного/подготовленного контекста запроса независимо от наличия инцидента

**Группы:** [B19](#group-b19), [B20](#group-b20). **Потребитель / доступ:** Администратор; служебное чтение с аудитом.

Служебный просмотр фактически отправленного/подготовленного контекста запроса независимо от наличия инцидента. Аудит просмотра, delivery и сроки хранения обязательны.

Доступ: Администратор; служебное чтение с аудитом.

**Параметры:** `id` (path, обяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[InvestigationContext](#dto-public-api-investigationcontext)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 410 | Ссылка или ранее доступные служебные данные истекли `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

<a id="op-public-api-getaudit"></a>
### GET `/admin/audit` — Журнал действий и служебных просмотров без исходного содержимого и секретов

**Группы:** [B20](#group-b20). **Потребитель / доступ:** Администратор; защита административных записей.

Журнал действий и служебных просмотров без исходного содержимого и секретов.

Доступ: Администратор; защита административных записей.

**Параметры:** `from` (query, необяз., string / date-time); `to` (query, необяз., string / date-time); `actor_id` (query, необяз., string (minLength=1)); `action` (query, необяз., string (minLength=1)); `target_kind` (query, необяз., string (minLength=1)); `target_id` (query, необяз., string (minLength=1)); `cursor` (query, необяз., string (minLength=1)); `limit` (query, необяз., integer (minimum=1) (maximum=100)).

| HTTP | Ответ |
|---|---|
| 200 | Успешное выполнение `application/json`: object { **items**: array [[AuditRecord](#dto-public-api-auditrecord)], next_cursor?: string (minLength=1) } |
| 400 | Некорректный запрос `application/json`: [Error](#dto-public-api-error) |
| 401 | Нет действующей сессии `application/json`: [Error](#dto-public-api-error) |
| 403 | Недостаточно прав / требуется смена пароля / CSRF `application/json`: [Error](#dto-public-api-error) |
| 404 | Объект не найден или недоступен `application/json`: [Error](#dto-public-api-error) |
| 409 | Конфликт состояния `application/json`: [Error](#dto-public-api-error) |
| 422 | Недопустимые параметры / файл `application/json`: [Error](#dto-public-api-error) |
| 503 | Сервис недоступен `application/json`: [Error](#dto-public-api-error) |
| 500 | Внутренняя ошибка `application/json`: [Error](#dto-public-api-error) |
| 504 | Истекло время ожидания `application/json`: [Error](#dto-public-api-error) |

### DTO — public-api

Имена из `components.schemas`, жирное поле — обязательное; `?` — необязательное. Семантические инварианты не заменяются JSON Schema.

### DTO — public-api

Имена из `components.schemas`, жирное поле — обязательное; `?` — необязательное. Семантические инварианты не заменяются JSON Schema.

<a id="dto-public-api-scope"></a>
**`Scope`** — object { **kind**: string (personal, project, knowledge), chat_id?: string (minLength=1), project_id?: string (minLength=1) }

<a id="dto-public-api-locator"></a>
**`Locator`** — object { page?: integer (minimum=1), sheet?: string (minLength=1), section?: string (minLength=1), start_char?: integer (minimum=0), end_char?: integer (minimum=0) }

<a id="dto-public-api-sourceref"></a>
**`SourceRef`** — object { **kind**: string (message, file), **source_id**: string (minLength=1), **version**: string (minLength=1), chat_id?: string (minLength=1), project_id?: string (minLength=1), locator?: [Locator](#dto-public-api-locator) }

<a id="dto-public-api-fileinfo"></a>
**`FileInfo`** — object { **file_id**: string (minLength=1), **filename**: string (minLength=1), **size_bytes**: integer (minimum=0), **media_type**: string (minLength=1), **scope**: [Scope](#dto-public-api-scope), **text_status**: string (uploaded, queued, processing, ready, failed), **index_status**: string (not_started, queued, processing, indexed, failed), version?: string (minLength=1), error_code?: string (minLength=1), text_stage?: string (extracting, ocr), error_message?: string }

<a id="dto-public-api-skill"></a>
**`Skill`** — object { **skill_id**: string (minLength=1), **name**: string (minLength=1), **text**: string, description?: string }

<a id="dto-public-api-skillinput"></a>
**`SkillInput`** — object { **name**: string (minLength=1), **text**: string, description?: string }

<a id="dto-public-api-usage"></a>
**`Usage`** — object { **input_tokens**: integer (minimum=0) / null, **output_tokens**: integer (minimum=0) / null, **kind**: string (actual, estimated, unknown) }

<a id="dto-public-api-quotaperiod"></a>
**`QuotaPeriod`** — object { **period**: string (hour, day, week), **period_id**: string (minLength=1), **starts_at**: string / date-time, **ends_at**: string / date-time, **limit**: integer (minimum=0), **used**: integer (minimum=0), **reserved**: integer (minimum=0), **remaining**: integer (minimum=0) }

<a id="dto-public-api-warning"></a>
**`Warning`** — object { **code**: string (minLength=1), **message**: string (minLength=1) }

<a id="dto-public-api-compressionconfig"></a>
**`CompressionConfig`** — object { **enabled**: boolean, **mode**: string (gentle, medium, strong), parameters?: object }

<a id="dto-public-api-rule"></a>
**`Rule`** — object { **rule_id**: string (minLength=1), **source**: string (minLength=1), **enabled**: boolean, **definition**: object }

<a id="dto-public-api-publicsource"></a>
**`PublicSource`** — object { **kind**: string (message, file), **source_id**: string (minLength=1), **version**: string (minLength=1), chat_id?: string (minLength=1), project_id?: string (minLength=1), locator?: [Locator](#dto-public-api-locator), **label**: string (minLength=1) (maxLength=256), **href**: string (pattern=^/(?!/)) }

<a id="dto-public-api-error"></a>
**`Error`** — object { **code**: string (minLength=1), **message**: string (minLength=1), **trace_id**: string (minLength=1), request_id?: string (minLength=1) }

<a id="dto-public-api-publicfailure"></a>
**`PublicFailure`** — object { **code**: string (minLength=1), **message**: string }

<a id="dto-public-api-account"></a>
**`Account`** — object { **user_id**: string (minLength=1), **login**: string (minLength=1) (maxLength=256), **display_name**: string (minLength=1) (maxLength=256), **role**: string (administrator, moderator, user), **is_primary_admin**: boolean, **status**: string (active, blocked, deleted), **must_change_password**: boolean, **created_at**: string / date-time, **blocked_at**: string / date-time / null }

<a id="dto-public-api-author"></a>
**`Author`** — object { **user_id**: string (minLength=1), **display_name**: string, **deleted**: boolean }

<a id="dto-public-api-session"></a>
**`Session`** — object { **account**: [Account](#dto-public-api-account), **csrf_token**: string (minLength=1), **expires_at**: string / date-time }

<a id="dto-public-api-login"></a>
**`Login`** — object { **login**: string (minLength=1) (maxLength=256), **password**: string (minLength=1) }

<a id="dto-public-api-passwordchange"></a>
**`PasswordChange`** — object { **current_password**: string (minLength=1), **new_password**: string (minLength=12) }

<a id="dto-public-api-accountcreate"></a>
**`AccountCreate`** — object { **login**: string (minLength=1) (maxLength=256), **display_name**: string (minLength=1) (maxLength=256), **role**: string (administrator, moderator, user) }

<a id="dto-public-api-accountpatch"></a>
**`AccountPatch`** — object { login?: string (minLength=1) (maxLength=256), display_name?: string (minLength=1) (maxLength=256), role?: string (administrator, moderator, user) }

<a id="dto-public-api-createdaccount"></a>
**`CreatedAccount`** — object { **account**: [Account](#dto-public-api-account), **initial_password**: string (minLength=1) }

<a id="dto-public-api-resetpassword"></a>
**`ResetPassword`** — object { **initial_password**: string (minLength=1) }

<a id="dto-public-api-blockinput"></a>
**`BlockInput`** — object {  }

<a id="dto-public-api-chat"></a>
**`Chat`** — object { **chat_id**: string (minLength=1), **title**: string (minLength=1) (maxLength=256), **project_id**: string (minLength=1) / null, **created_at**: string / date-time, **updated_at**: string / date-time, **active_request_id**: string (minLength=1) / null, **can_write**: boolean }

<a id="dto-public-api-chatcreate"></a>
**`ChatCreate`** — object { **title**: string (minLength=1) (maxLength=256), project_id?: string (minLength=1) }

<a id="dto-public-api-rename"></a>
**`Rename`** — object { **title**: string (minLength=1) (maxLength=256) }

<a id="dto-public-api-project"></a>
**`Project`** — object { **project_id**: string (minLength=1), **title**: string (minLength=1) (maxLength=256), **my_role**: string (owner, editor, viewer), **owner_id**: string (minLength=1), **created_at**: string / date-time }

<a id="dto-public-api-member"></a>
**`Member`** — object { **user_id**: string (minLength=1), **display_name**: string (minLength=1) (maxLength=256), **role**: string (owner, editor, viewer) }

<a id="dto-public-api-invitation"></a>
**`Invitation`** — object { **invite_id**: string (minLength=1), **project_id**: string (minLength=1), **role**: string (editor, viewer), **expires_at**: string / date-time, **revoked_at**: string / date-time / null }

<a id="dto-public-api-invitationcreated"></a>
**`InvitationCreated`** — object { **invitation**: [Invitation](#dto-public-api-invitation), **invite_url**: string / uri }

<a id="dto-public-api-inviteinput"></a>
**`InviteInput`** — object { **role**: string (editor, viewer), **ttl_seconds**: integer (3600, 86400, 604800) }

<a id="dto-public-api-membershipresult"></a>
**`MembershipResult`** — object { **project**: [Project](#dto-public-api-project), **already_member**: boolean }

<a id="dto-public-api-modelchoice"></a>
**`ModelChoice`** — object { **mode**: auto } / object { **mode**: manual, **model_id**: string (minLength=1) }

<a id="dto-public-api-messagesend"></a>
**`MessageSend`** — object { **text**: string (minLength=1), **model**: [ModelChoice](#dto-public-api-modelchoice), **file_ids**: array [string (minLength=1)], **skill_ids**: array [string (minLength=1)] }

<a id="dto-public-api-accepted"></a>
**`Accepted`** — object { **request_id**: string (minLength=1), **message_id**: string (minLength=1), **chat_id**: string (minLength=1), **status**: string (queued, preparing, extracting, retrieving, compressing, masking, checking_quota, generating, restoring, completed, failed), **accepted_at**: string / date-time }

<a id="dto-public-api-message"></a>
**`Message`** — object { **message_id**: string (minLength=1), **chat_id**: string (minLength=1), **request_id**: string (minLength=1), **role**: string (user, assistant), **text**: string, **author**: [Author](#dto-public-api-author) / null, **model_id**: string (minLength=1) / null, **created_at**: string / date-time, **file_ids**: array [string (minLength=1)], **sources**: array [[PublicSource](#dto-public-api-publicsource)], **warnings**: array [[Warning](#dto-public-api-warning)] }

<a id="dto-public-api-requeststate"></a>
**`RequestState`** — object { **request_id**: string (minLength=1), **chat_id**: string (minLength=1), **message_id**: string (minLength=1), **status**: string (queued, preparing, extracting, retrieving, compressing, masking, checking_quota, generating, restoring, completed, failed), **accepted_at**: string / date-time, **updated_at**: string / date-time, **model_id**: string (minLength=1) / null, answer?: [Message](#dto-public-api-message), usage?: [Usage](#dto-public-api-usage), error?: [PublicFailure](#dto-public-api-publicfailure), **warnings**: array [[Warning](#dto-public-api-warning)] }

<a id="dto-public-api-chatsearchhit"></a>
**`ChatSearchHit`** — object { **chat_id**: string (minLength=1), **project_id**: string (minLength=1) / null, **title**: string (minLength=1) (maxLength=256), **message_id**: string (minLength=1) / null, **snippet**: string }

<a id="dto-public-api-publicmodel"></a>
**`PublicModel`** — object { **model_id**: string (minLength=1), **provider**: string (minLength=1) (maxLength=128), **deployment_type**: string (external, local), **display_name**: string (minLength=1) (maxLength=256), **available**: boolean, **context_window**: integer (minimum=1), **max_input_tokens**: integer (minimum=1), **price_rub_per_token**: number (minimum=0) (maximum=1000000) }

<a id="dto-public-api-modeladmin"></a>
**`ModelAdmin`** — object { **model_id**: string (minLength=1), **provider**: string (minLength=1) (maxLength=128), **deployment_type**: string (external, local), **provider_model_id**: string (minLength=1), **display_name**: string (minLength=1) (maxLength=256), **base_url**: string / uri, **has_api_key**: boolean, **enabled**: boolean, **available**: boolean, **context_window**: integer (minimum=1), **max_input_tokens**: integer (minimum=1), **max_output_tokens**: integer (minimum=1), **tokenizer_profile**: string (minLength=1) (maxLength=128), **generation_parameters**: [GenerationParameters](#llm-provider-profile), **price_rub_per_token**: number (minimum=0) (maximum=1000000) }

<a id="dto-public-api-modelcreate"></a>
**`ModelCreate`** — object { **provider**: string (minLength=1) (maxLength=128), **deployment_type**: string (external, local), **provider_model_id**: string (minLength=1), **display_name**: string (minLength=1) (maxLength=256), **base_url**: string / uri, **enabled**: boolean, **context_window**: integer (minimum=1), **max_input_tokens**: integer (minimum=1), **max_output_tokens**: integer (minimum=1), **tokenizer_profile**: string (minLength=1) (maxLength=128), **generation_parameters**: [GenerationParameters](#llm-provider-profile), api_key?: string (minLength=1), **price_rub_per_token**: number (minimum=0) (maximum=1000000) }

<a id="dto-public-api-modelpatch"></a>
**`ModelPatch`** — object { provider_model_id?: string (minLength=1), display_name?: string (minLength=1) (maxLength=256), base_url?: string / uri, enabled?: boolean, context_window?: integer (minimum=1), max_input_tokens?: integer (minimum=1), max_output_tokens?: integer (minimum=1), tokenizer_profile?: string (minLength=1) (maxLength=128), generation_parameters?: [GenerationParameters](#llm-provider-profile), api_key?: string (minLength=1), price_rub_per_token?: number (minimum=0) (maximum=1000000) }

<a id="dto-public-api-quotalimits"></a>
**`QuotaLimits`** — object { **hour**: integer (minimum=0), **day**: integer (minimum=0), **week**: integer (minimum=0) }

<a id="dto-public-api-modelquota"></a>
**`ModelQuota`** — object { **model_id**: string (minLength=1), **periods**: array [[QuotaPeriod](#dto-public-api-quotaperiod)] }

<a id="dto-public-api-quotareset"></a>
**`QuotaReset`** — object { **model_id**: string (minLength=1), **periods**: array [string (hour, day, week)] (minItems=1) }

<a id="dto-public-api-usagebucket"></a>
**`UsageBucket`** — object { **model_id**: string (minLength=1) / null, user_id?: string (minLength=1), **starts_at**: string / date-time, **ends_at**: string / date-time, **actual_input_tokens**: integer (minimum=0), **actual_output_tokens**: integer (minimum=0), **estimated_input_tokens**: integer (minimum=0), **estimated_output_tokens**: integer (minimum=0), **unknown_usage_requests**: integer (minimum=0), **completed_requests**: integer (minimum=0), **failed_requests**: integer (minimum=0), **accepted_requests**: integer (minimum=0) }

<a id="dto-public-api-usagereport"></a>
**`UsageReport`** — object { **from**: string / date-time, **to**: string / date-time, **group_by**: string (hour, day, week), **items**: array [[UsageBucket](#dto-public-api-usagebucket)], next_cursor?: string (minLength=1) }

<a id="dto-public-api-filelimits"></a>
**`FileLimits`** — object { **max_user_bytes**: integer (minimum=1), **max_file_bytes**: integer (minimum=1), **max_attachments**: integer (minimum=1) }

<a id="dto-public-api-retention"></a>
**`Retention`** — object { **chat_retention_seconds**: integer (minimum=1), **incident_retention_seconds**: integer (minimum=1), **audit_retention_seconds**: integer (minimum=1), **sent_context_retention_seconds**: integer (minimum=1) }

<a id="dto-public-api-adminsettings"></a>
**`AdminSettings`** — object { **file_limits**: [FileLimits](#dto-public-api-filelimits), **compression**: [CompressionConfig](#dto-public-api-compressionconfig), **system_prompt**: string, **retention**: [Retention](#dto-public-api-retention), **quota_warning_percentages**: array [integer (minimum=1) (maximum=100)], **caveman_mode**: string (off, lite, medium, strong) }

<a id="dto-public-api-adminsettingspatch"></a>
**`AdminSettingsPatch`** — object { file_limits?: [FileLimits](#dto-public-api-filelimits), compression?: [CompressionConfig](#dto-public-api-compressionconfig), system_prompt?: string, retention?: [Retention](#dto-public-api-retention), quota_warning_percentages?: array [integer (minimum=1) (maximum=100)], caveman_mode?: string (off, lite, medium, strong) }

<a id="dto-public-api-clientsettings"></a>
**`ClientSettings`** — object { **file_limits**: [FileLimits](#dto-public-api-filelimits), **supported_extensions**: array [string (txt, md, csv, docx, xlsx, pdf, png, jpg, jpeg)] }

<a id="dto-public-api-rulecreate"></a>
**`RuleCreate`** — object { **definition**: object }

<a id="dto-public-api-rulepatch"></a>
**`RulePatch`** — object { enabled?: boolean, definition?: object }

<a id="dto-public-api-incidentsummary"></a>
**`IncidentSummary`** — object { **incident_id**: string (minLength=1), **request_id**: string (minLength=1), **chat_id**: string (minLength=1), **user_id**: string (minLength=1), **model_id**: string (minLength=1) / null, **created_at**: string / date-time, **kind**: string (masking, technical_error), **replacement_count**: integer (minimum=0), **rule_ids**: array [string (minLength=1)], **error_code**: string (minLength=1) / null, **delivery**: string (not_sent, attempted_unknown, provider_responded) }

<a id="dto-public-api-incidentdetail"></a>
**`IncidentDetail`** — object { **incident**: [IncidentSummary](#dto-public-api-incidentsummary), **original_message**: [Message](#dto-public-api-message) / null, **chat_available**: boolean, **context_available**: boolean }

<a id="dto-public-api-contextfragment"></a>
**`ContextFragment`** — object { **id**: string (minLength=1), **text**: string }

<a id="dto-public-api-investigationcontext"></a>
**`InvestigationContext`** — object { **request_id**: string (minLength=1), **model_id**: string (minLength=1) / null, **delivery**: string (not_sent, attempted_unknown, provider_responded), **fragments**: array [[ContextFragment](#dto-public-api-contextfragment)], **check_id**: string (minLength=1), **created_at**: string / date-time }

<a id="dto-public-api-servicechat"></a>
**`ServiceChat`** — object { **chat_id**: string (minLength=1), **title**: string (minLength=1) (maxLength=256), **project_id**: string (minLength=1) / null, **deleted_at**: string / date-time / null, **deleted_by**: string (minLength=1) / null, **purge_after**: string / date-time / null, **owner_id**: string (minLength=1) }

<a id="dto-public-api-notification"></a>
**`Notification`** — object { **notification_id**: string (minLength=1), **kind**: string (dlp_masking, dlp_error, quota_warning), **created_at**: string / date-time, **read_at**: string / date-time / null, **message**: string, incident_id?: string (minLength=1), model_id?: string (minLength=1), period_id?: string (minLength=1), threshold_percent?: integer (minimum=1) (maximum=100) }

<a id="dto-public-api-auditrecord"></a>
**`AuditRecord`** — object { **audit_id**: string (minLength=1), **actor_id**: string (minLength=1) / null, **actor_label**: string, **action**: string (minLength=1), **target_kind**: string (minLength=1), **target_id**: string (minLength=1), **created_at**: string / date-time, **outcome**: string (success, failure), **summary**: string }

<a id="dto-public-api-deleted"></a>
**`Deleted`** — object { **id**: string (minLength=1), **deleted_at**: string / date-time, **purge_after**: string / date-time / null }


<a id="llm-provider-profile"></a>
### Профиль подключения OpenAI-compatible LLM (X01 / L01)

**Единственный протокол MVP:** текстовый OpenAI Chat Completions-compatible API, включая llama.cpp. Routing содержит один `LLM Provider Adapter` на HTTPX за внутренним интерфейсом генерации; `provider` — отображаемое название компании/сервиса, а не ключ выбора реализации. `deployment_type` (`external` / `local`) определяет правила сети и наличие ключа. Отдельных адаптеров по компаниям, Responses API, нативных Messages API, tool calling, мультимодальных payload, streaming и автоматического fallback после вызова нет. Добавление совместимого подключения не требует изменения кода или перезапуска Routing при наличии разрешённого адреса и установленного профиля токенизации.

| Поле | Семантика |
|---|---|
| `provider` | Непустое название до 128 символов, без перечисления компаний; неизменяемое для записи модели |
| `deployment_type` | `external` или `local`, неизменяемое для записи модели |
| `base_url` | HTTPS API root, включая нужный префикс, например `https://api.example.test/v1` (не полный endpoint); локальный — только утверждённый TLS endpoint C-09:8080 |
| `provider_model_id` | Точный model ID провайдера; произвольная непустая строка |
| `api_key` | Обязателен для external, для local необязателен; Bearer, только заголовок; ключ хранится зашифрованным Backend |
| `tokenizer_profile` | Идентификатор установленного локального профиля Token Estimator; не имя скачиваемой модели/URL, не передаётся наружу |
| `generation_parameters` | Объект `GenerationParameters` из OpenAPI; допускает только согласованные ниже поля |

**GenerationParameters:** `output_limit_field` = `max_tokens` (по умолчанию) или `max_completion_tokens`, `temperature` (0..2) и `top_p` (0..1), все необязательны. Выбранное имя лимита — внутренний параметр профиля, не отправляется как отдельное поле. Значение лимита всегда из `max_output_tokens`. Не отправлять неуказанные параметры. Допустимость конкретных параметров проверяется по профилю модели до её допуска; ошибочный или игнорируемый лимит, неподдерживаемые роли/параметры, модели с обязательным reasoning replay или специальной авторизацией вне профиля MVP — модель недоступна. Не разрешать пользовательский произвольный JSON, tools, URLs, подмену model/messages/stream/n, произвольные headers или добавление текста после DLP. Доверенный эксплуатационный профиль связывает API root, model ID, tokenizer_profile, допустимое поле лимита и разрешённые параметры; после безопасного синтетического smoke владелец Routing разрешает профиль. Smoke на стенде подтверждает поддержку лимита и ролей; smoke не заменяет проверку реального контекста и не выполняется через незащищённый runtime-обход.

**Запрос:** `POST {base_url}/chat/completions` (соединить после удаления конечного `/`, не добавлять `/v1` автоматически), `Content-Type: application/json`, для внешних `Authorization: Bearer <key>`. Ровно один запрос после B13, `model=provider_model_id`, `messages=[{role: system|user|assistant, content: string}, ...]`, `stream=false`, один ответ (`n` не передавать, ожидается одна choice), ровно одно поле ограничения выхода. Текст всех message.content проверяется DLP; после Mask сформировать финальные UTF-8 bytes, посчитать SHA-256 и отправить тот же буфер, без новой сериализации. Отдельный HTTP-клиент без retry, redirect и ambient proxy (`trust_env=false`), обязательная проверка TLS. Не использовать SDK, изменяющий payload после gate.

Пример тела (синтетическое):

```json
{"model":"example-model","messages":[{"role":"system","content":"Отвечай кратко"},{"role":"user","content":"Привет"}],"stream":false,"max_tokens":512}
```

**Ответ:** HTTP 2xx, JSON, одна `choices[0].message.content` непустая строка и `finish_reason=stop` или `length` (готовый текст в установленном пределе); `length` означает достижение лимита, не повторять вызов. Другие причины завершения, tool calls, пустой/невалидный ответ или протокольная ошибка — failed по принятому профилю ошибок. Не возвращать reasoning_content, сырые ошибки и заголовки. `usage.prompt_tokens` → input_tokens, `usage.completion_tokens` → output_tokens; только целые неотрицательные значения, отсутствующую/некорректную компоненту оценить локально до Restore с kind=estimated по существующим правилам. Признак игнорирования лимита в smoke исключает профиль из допуска. Фактический перерасход при успешном ответе учитывается по FR-QUOTA-006; не отменять уже завершённый успешный ответ только из-за фактического usage сверх резерва. Ответ проходит Restore по штатному сценарию; после timeout/ошибки/неопределённого исхода нет retry или смены модели.

**Токенизация:** локальный профиль содержит ID, закреплённый артефакт/версию токенизатора, шаблон ролей и проверенный запас служебных токенов. Устанавливается Роутинг/ML через доверенный deployment, не скачивается по произвольному model ID. Администратор указывает известный ID; неизвестный/несовместимый профиль не допускается к генерации. До DLP предварительная оценка, после Mask — оценка полного фактически отправляемого контекста с шаблоном, `estimated_input <= max_input_tokens`, `estimated_input + max_output_tokens <= context_window`. Оценка не выдаётся за точные данные провайдера; при неизвестном окне или невозможности обоснованной оценки модель исключить. Ни текст, ни токенизационные запросы не направлять сторонним сервисам. Профиль токенизации, адрес, модель, параметры и ключ входят в `config_version`. При смене артефакта или шаблона назначить новый ID tokenizer_profile, затем изменить конфигурацию модели через Backend; не менять активный профиль под прежним ID.

**Допуск и наблюдение:** Backend при create/patch конфигурации сбрасывает available=false и повышает версию, не меняет права/квоты других моделей. Routing каждые 60 с получает перечень включённых моделей из B18 Settings и проверяет допустимый профиль и разрешённые негенеративные endpoints (`GET {base_url}/models` с проверкой model ID, для local `GET https://<C-09>:8080/health` через разрешённый wrapper (на уровне origin, без API-префикса); иной фиксированный GET только из доверенного эксплуатационного профиля). Если провайдер не предоставляет проверяемый негенеративный endpoint, профиль не допускается в MVP. Нет генерации для периодического health; проверка подключения в UI — сохранение настройки и отображение `available`, не новая публичная ручка. В B18 connection заголовки request/execution обязательны парой для пользовательской генерации; без обоих разрешён только технический probe доверенному Routing, без генерации, с актуальной версией. Не выдавать ключ выключенной модели. Backend принимает наблюдение только текущей версии; 401/403 провайдера, недоступность, несовместимость или сетевые ошибки исключают модель, ошибки конкретного пользовательского контекста не делают её недоступной. Устаревший результат не включает модель. Изменение Base URL внешней модели требует нового ключа в том же PATCH, чтобы не отправить прежний секрет другому origin. До B13 снова проверить адрес, ключ, версию и допуск; после gate не подменять соединение.

**Сеть:** адрес провайдера разрешён только при совпадении с независимо управляемым allowlist HTTPS origin и API root (эксплуатационная настройка, не поле модели). Запрет userinfo, query, fragment, неоднозначных encoded/dot segments и перенаправлений; проверять нормализованный URL, разрешённые DNS/IP, исключить loopback/private/link-local/metadata для external, закрепить проверенный адрес на соединении или использовать контролируемый egress с повторной проверкой DNS (защита от DNS rebinding). Local допускается только C-09 по внутренней сети. URL нельзя подставить из пользовательского сообщения; ключ отправлять только утверждённому origin. Изменение перечня разрешённых адресов — операция инфраструктуры, не право формы модели. Backend и Routing используют согласованный эксплуатационный policy-файл, защищённый от записи приложением; безопасная перезагрузка конфигурации без сборки, при ошибке конфигурации — deny. Пример структуры: [llm-provider-policy.example.json](appendices/llm-provider-policy.example.json). Остальные VM не имеют внешнего LLM egress. См. [сеть](11_Сеть_и_окружение.md).

