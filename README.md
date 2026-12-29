# web-application
Веб-интерфейс и серверная часть AI-шлюза. Управление пользователями, чатами, проектами, правами доступа и квотами

**[Памятка команды ЛК](docs/team-guide.md)** — у кого какая ветка, как взять задачу в [OpenProject](https://op.moais-lab.ru/projects/lichnyi-kabiniet/boards/134), обновить код из `main` и отправить PR на ревью. В разделе [«Где искать документацию по задаче»](docs/team-guide.md#где-искать-документацию-по-задаче) есть оба архива ТЗ и пример разбора карточки.

## Локальный запуск API

Понадобятся .NET 10 SDK, Docker с Compose и PowerShell 7.4+. Из корня репозитория запусти

```powershell
pwsh -File ./Start-Local.ps1
```

Скрипт копирует `.env.example` в `.env`, если файла ещё нет. Затем запускает PostgreSQL 16 и Redis 7.4, применяет миграции EF Core, создаёт стартовые настройки и проверяет готовность API. Повторный запуск сохраняет данные и настройки администратора. Пароли в примере подходят только для локальной разработки. Порты можно изменить в `.env` до запуска.

Для проверки чата без Routing доступна [локальная заглушка Q1](docs/generation.md#локальная-заглушка-q1) с режимами `success`, `error` и `timeout`. По умолчанию она выключена.

| Адрес по умолчанию | Что проверяет |
|---|---|
| [Swagger UI](http://127.0.0.1:8082/swagger) | Документация доступных методов в Development |
| [GET /health/live](http://127.0.0.1:8082/health/live) | Процесс API отвечает |
| [GET /health/ready](http://127.0.0.1:8082/health/ready) | Проверяет настройки в PostgreSQL, подключения Redis и группы Q1 и Q3. Возвращает 503 при сбое любой из проверок. |

[Проверка сборки и метрик](docs/qa/LK-36/README.md) · [Покрытие API и недостающие операции](docs/qa/LK-36/api-coverage.md)

Остановка с сохранением данных — `docker compose down`. При первом создании базы EF может показать неудачный запрос к `__EFMigrationsHistory` до создания таблицы. Успешный запуск завершается ответом `Healthy` и ссылкой на Swagger.

## Обновление существующей локальной базы

В выделенной БД `gateway` приложению доступна схема `backend`. На новом томе bootstrap сразу закрывает общий доступ к схеме `public`. Если локальный том создан до этой правки, один раз выполни в каталоге проекта при запущенной PostgreSQL

```powershell
docker compose exec -T postgres psql -U postgres -d gateway -v ON_ERROR_STOP=1 -c "REVOKE ALL ON SCHEMA public FROM PUBLIC"
```

Команда сохраняет данные. Она предназначена только для локального контейнера этого проекта.

## Структура и миграции

- [Gateway.DataAccess](backend/src/Gateway.DataAccess) содержит сущности, конфигурации EF Core, контекст и миграции. В первой миграции есть `users`, `settings` и `access_gate`. Удалённая учётная запись освобождает логин. Главного администратора нельзя заблокировать или понизить в роли.
- [Gateway.Api](backend/src/Gateway.Api) регистрирует сервисы, обслуживает HTTP и выполняет отдельную команду `--seed-settings`. Настройки подключения задаются секцией [Database](backend/src/Gateway.Api/appsettings.example.json) или переменными `Database__*`.
- [Скрипт PostgreSQL](database/00_backend_bootstrap.sql) создаёт роли, пустую схему и права при первом запуске тома. Таблицы создаёт EF от имени `gateway_backend_owner`. API подключается как `gateway_backend`. Реквизиты миграции передаются отдельно через `GATEWAY_MIGRATION_USER` и `GATEWAY_MIGRATION_PASSWORD`.
- [Gateway.Tests](backend/tests/Gateway.Tests) запускает изолированные PostgreSQL и Redis в Docker. Тесты не меняют базу разработки.

```powershell
dotnet build backend/Gateway.slnx
dotnet test backend/Gateway.slnx
$ef = @('--project','backend/src/Gateway.DataAccess','--startup-project','backend/src/Gateway.Api')
dotnet ef migrations has-pending-model-changes @ef
dotnet ef migrations script @ef
```

После изменения сущностей добавь миграцию командой `dotnet ef migrations add ИмяИзменения @ef`, проверь SQL и повтори запуск. Для отдельной инициализации настроек используй `docker compose run --rm backend --seed-settings`.

## Вход и тестовые данные

Для создания первого администратора запусти `pwsh -File ./Start-Local.ps1 -InitPrimaryAdmin` в отдельном доверенном терминале без перенаправления вывода. Команда один раз покажет временный пароль для `admin`. При первом входе его нужно сменить. Повторный запуск сохраняет существующую учётную запись.

Для проверки API на синтетических данных запусти `pwsh -File ./Seed-Qa.ps1`. Скрипт создаёт отдельную БД `gateway_lk14` на `127.0.0.1:55414`. Повторный запуск сохраняет данные. Параметр `-Reset` удаляет том этой тестовой БД и загружает исходный набор заново.

В [инструкции для React и API](docs/sprint-1.md) описаны запуск с HTTPS, вход, чаты, проекты и приглашения. Отдельно описаны [генерация и квоты](docs/generation.md).
